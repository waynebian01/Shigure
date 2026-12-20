import AudioToolbox
import CoreAudio
import Foundation
import ShigureCore

/// 基于 macOS 14.2+ Core Audio Process Tap 的单进程音量峰值采集器（对应 Windows WasapiProcessVolumeInput）。
/// - 仅采集目标魔兽世界进程的输出音频，不混入其他应用声音；
/// - 将每个采样窗口内的 PCM 绝对值峰值映射到 0..100；
/// - 按需建立、闲置或停止时自动释放 Tap 与私有聚合设备，平时零开销。
final class CoreAudioProcessVolumeInput: VolumeInput, @unchecked Sendable {
    private let locator: WorkspaceGameLocator
    private let lock = NSLock()
    private let ioQueue = DispatchQueue(label: "club.Shigure.process-volume-tap", qos: .userInteractive)
    private let accumulator = PeakAccumulator()

    private var activePID: pid_t = 0
    private var activeProcessObjectID: AudioObjectID = kAudioObjectUnknown
    private var tapID: AudioObjectID = kAudioObjectUnknown
    private var aggregateDeviceID: AudioObjectID = kAudioObjectUnknown
    private var ioProcID: AudioDeviceIOProcID?
    private var lastDiscoveryAt: ContinuousClock.Instant?
    private var lastFailureReason: String?

    init(locator: WorkspaceGameLocator) {
        self.locator = locator
    }

    deinit {
        release()
    }

    func readPeak(expectedTarget: GameTarget?) -> VolumePeakSample {
        guard let expectedTarget else {
            release()
            return VolumePeakSample(peakPercent: nil, failureReason: String(localized: "等待重新扫描目标游戏窗口"))
        }
        guard let current = locator.currentTarget(), current.windowID == expectedTarget.windowID else {
            return VolumePeakSample(peakPercent: nil, failureReason: String(localized: "等待重新扫描目标游戏窗口"))
        }
        let pid = expectedTarget.pid
        guard pid > 0 else {
            return VolumePeakSample(peakPercent: nil, failureReason: String(localized: "目标进程无效"))
        }

        return lock.withLock {
            ensureTapLocked(for: pid)
            if let failure = lastFailureReason, ioProcID == nil {
                return VolumePeakSample(peakPercent: nil, failureReason: failure)
            }
            if ioProcID == nil {
                // 游戏进程尚未建立音频会话（如静音或刚启动），按 0 返回并定时重试。
                return VolumePeakSample(peakPercent: 0, failureReason: nil)
            }
            return VolumePeakSample(peakPercent: accumulator.consumePercent(), failureReason: nil)
        }
    }

    func release() {
        lock.withLock {
            teardownLocked()
            lastDiscoveryAt = nil
            lastFailureReason = nil
        }
    }

    // MARK: - Core Audio Tap 生命周期（均在 lock 内执行）

    private func ensureTapLocked(for pid: pid_t) {
        let now = ContinuousClock.now
        let shouldRefresh = activePID != pid
            || lastDiscoveryAt == nil
            || (lastDiscoveryAt.map { now - $0 >= .seconds(1) } ?? true)
        guard shouldRefresh else { return }
        lastDiscoveryAt = now

        let translated = Self.translatePIDToProcessObject(pid)
        guard translated.status == noErr, translated.objectID != kAudioObjectUnknown else {
            teardownLocked()
            activePID = pid
            // kAudioHardwareBadObjectError 表示目标进程当前没有活跃 Core Audio 客户端对象，不算错误。
            if translated.status == noErr || translated.status == kAudioHardwareBadObjectError {
                lastFailureReason = nil
            } else {
                lastFailureReason = Self.formatFailure(String(localized: "无法查询目标进程音频对象（错误码 \(translated.status)）"))
            }
            return
        }

        if activePID == pid, activeProcessObjectID == translated.objectID, ioProcID != nil {
            return
        }

        teardownLocked()
        activePID = pid
        activeProcessObjectID = translated.objectID
        startTapLocked(processObjectID: translated.objectID)
    }

    private func startTapLocked(processObjectID: AudioObjectID) {
        let tapDesc = CATapDescription(monoMixdownOfProcesses: [processObjectID])
        tapDesc.name = "Shigure Process Volume Tap"
        tapDesc.muteBehavior = .unmuted
        tapDesc.isPrivate = true

        var createdTapID: AudioObjectID = kAudioObjectUnknown
        let tapStatus = AudioHardwareCreateProcessTap(tapDesc, &createdTapID)
        guard tapStatus == noErr, createdTapID != kAudioObjectUnknown else {
            lastFailureReason = Self.formatPermissionOrError(status: tapStatus, action: String(localized: "创建进程音频采集"))
            return
        }
        tapID = createdTapID

        guard let tapUID = Self.readTapUID(createdTapID) else {
            teardownLocked()
            lastFailureReason = Self.formatFailure(String(localized: "无法读取进程音频采集标识"))
            return
        }
        let tapFormat = Self.readTapFormat(createdTapID)

        // 先尝试纯 Tap 私有聚合设备（不绑定硬件输出，切耳机/扬声器不断流）；
        // 若当前系统要求主子设备时钟，则回退挂载默认输出设备 UID。
        var aggStatus = createAndStartAggregateLocked(tapUID: tapUID, tapFormat: tapFormat, outputDeviceUID: nil)
        if aggStatus != noErr, let defaultOutUID = Self.defaultOutputDeviceUID() {
            stopAndDestroyAggregateLocked()
            aggStatus = createAndStartAggregateLocked(tapUID: tapUID, tapFormat: tapFormat, outputDeviceUID: defaultOutUID)
        }

        if aggStatus != noErr {
            teardownLocked()
            lastFailureReason = Self.formatPermissionOrError(status: aggStatus, action: String(localized: "启动进程音频监听"))
            return
        }

        lastFailureReason = nil
    }

    private func createAndStartAggregateLocked(
        tapUID: String,
        tapFormat: AudioStreamBasicDescription?,
        outputDeviceUID: String?
    ) -> OSStatus {
        var desc: [String: Any] = [
            kAudioAggregateDeviceNameKey: "Shigure Process Volume Tap",
            kAudioAggregateDeviceUIDKey: "club.Shigure.process-tap.\(UUID().uuidString)",
            kAudioAggregateDeviceIsPrivateKey: true,
            kAudioAggregateDeviceIsStackedKey: false,
            kAudioAggregateDeviceTapAutoStartKey: true,
            kAudioAggregateDeviceTapListKey: [
                [
                    kAudioSubTapUIDKey: tapUID,
                    kAudioSubTapDriftCompensationKey: true
                ]
            ]
        ]
        if let outputDeviceUID {
            desc[kAudioAggregateDeviceMainSubDeviceKey] = outputDeviceUID
            desc[kAudioAggregateDeviceSubDeviceListKey] = [
                [kAudioSubDeviceUIDKey: outputDeviceUID]
            ]
        }

        var createdAggID: AudioObjectID = kAudioObjectUnknown
        let createStatus = AudioHardwareCreateAggregateDevice(desc as CFDictionary, &createdAggID)
        guard createStatus == noErr, createdAggID != kAudioObjectUnknown else {
            return createStatus == noErr ? kAudioHardwareUnspecifiedError : createStatus
        }
        aggregateDeviceID = createdAggID

        let acc = accumulator
        var createdProcID: AudioDeviceIOProcID?
        let procStatus = AudioDeviceCreateIOProcIDWithBlock(&createdProcID, createdAggID, ioQueue) { _, inInputData, _, _, _ in
            let peak = Self.measurePeak(inInputData, format: tapFormat)
            acc.record(peak: peak)
        }
        guard procStatus == noErr, let procID = createdProcID else {
            return procStatus == noErr ? kAudioHardwareUnspecifiedError : procStatus
        }
        ioProcID = procID

        let startStatus = AudioDeviceStart(createdAggID, procID)
        if startStatus != noErr {
            return startStatus
        }
        return noErr
    }

    private func stopAndDestroyAggregateLocked() {
        if let procID = ioProcID, aggregateDeviceID != kAudioObjectUnknown {
            _ = AudioDeviceStop(aggregateDeviceID, procID)
            _ = AudioDeviceDestroyIOProcID(aggregateDeviceID, procID)
        }
        ioProcID = nil
        if aggregateDeviceID != kAudioObjectUnknown {
            _ = AudioHardwareDestroyAggregateDevice(aggregateDeviceID)
            aggregateDeviceID = kAudioObjectUnknown
        }
    }

    private func teardownLocked() {
        stopAndDestroyAggregateLocked()
        if tapID != kAudioObjectUnknown {
            _ = AudioHardwareDestroyProcessTap(tapID)
            tapID = kAudioObjectUnknown
        }
        activePID = 0
        activeProcessObjectID = kAudioObjectUnknown
        accumulator.reset()
    }

    // MARK: - Core Audio 属性与 PCM 峰值测量

    private static func translatePIDToProcessObject(_ pid: pid_t) -> (objectID: AudioObjectID, status: OSStatus) {
        var address = AudioObjectPropertyAddress(
            mSelector: kAudioHardwarePropertyTranslatePIDToProcessObject,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        var mutablePID = pid
        var processObjectID: AudioObjectID = kAudioObjectUnknown
        var size = UInt32(MemoryLayout<AudioObjectID>.size)
        let status = AudioObjectGetPropertyData(
            AudioObjectID(kAudioObjectSystemObject),
            &address,
            UInt32(MemoryLayout<pid_t>.size),
            &mutablePID,
            &size,
            &processObjectID
        )
        return (processObjectID, status)
    }

    private static func readTapUID(_ tapID: AudioObjectID) -> String? {
        var address = AudioObjectPropertyAddress(
            mSelector: kAudioTapPropertyUID,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        var uid: Unmanaged<CFString>?
        var size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
        let status = AudioObjectGetPropertyData(tapID, &address, 0, nil, &size, &uid)
        guard status == noErr, let cf = uid?.takeRetainedValue() else { return nil }
        return cf as String
    }

    private static func readTapFormat(_ tapID: AudioObjectID) -> AudioStreamBasicDescription? {
        var address = AudioObjectPropertyAddress(
            mSelector: kAudioTapPropertyFormat,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        var asbd = AudioStreamBasicDescription()
        var size = UInt32(MemoryLayout<AudioStreamBasicDescription>.size)
        let status = AudioObjectGetPropertyData(tapID, &address, 0, nil, &size, &asbd)
        return status == noErr ? asbd : nil
    }

    private static func defaultOutputDeviceUID() -> String? {
        var devAddr = AudioObjectPropertyAddress(
            mSelector: kAudioHardwarePropertyDefaultOutputDevice,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        var deviceID: AudioObjectID = kAudioObjectUnknown
        var devSize = UInt32(MemoryLayout<AudioObjectID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &devAddr, 0, nil, &devSize, &deviceID) == noErr,
              deviceID != kAudioObjectUnknown else {
            return nil
        }
        var uidAddr = AudioObjectPropertyAddress(
            mSelector: kAudioDevicePropertyDeviceUID,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        var uid: Unmanaged<CFString>?
        var uidSize = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
        guard AudioObjectGetPropertyData(deviceID, &uidAddr, 0, nil, &uidSize, &uid) == noErr,
              let cf = uid?.takeRetainedValue() else {
            return nil
        }
        return cf as String
    }

    private static func measurePeak(_ bufferListPtr: UnsafePointer<AudioBufferList>, format: AudioStreamBasicDescription?) -> Double {
        let buffers = UnsafeMutableAudioBufferListPointer(UnsafeMutablePointer(mutating: bufferListPtr))
        let isFloat = format.map { ($0.mFormatFlags & kAudioFormatFlagIsFloat) != 0 } ?? true
        let bits = format?.mBitsPerChannel ?? 32
        var peak: Double = 0

        for buffer in buffers {
            guard let data = buffer.mData, buffer.mDataByteSize > 0 else { continue }
            let byteCount = Int(buffer.mDataByteSize)
            if isFloat && bits == 32 {
                let count = byteCount / MemoryLayout<Float>.size
                let samples = data.bindMemory(to: Float.self, capacity: count)
                for i in 0..<count {
                    let s = samples[i]
                    if s.isFinite {
                        let a = Double(abs(s))
                        if a > peak { peak = a }
                    }
                }
            } else if isFloat && bits == 64 {
                let count = byteCount / MemoryLayout<Double>.size
                let samples = data.bindMemory(to: Double.self, capacity: count)
                for i in 0..<count {
                    let s = samples[i]
                    if s.isFinite {
                        let a = abs(s)
                        if a > peak { peak = a }
                    }
                }
            } else if !isFloat && bits == 16 {
                let count = byteCount / MemoryLayout<Int16>.size
                let samples = data.bindMemory(to: Int16.self, capacity: count)
                for i in 0..<count {
                    let a = abs(Double(samples[i])) / 32768.0
                    if a > peak { peak = a }
                }
            } else if !isFloat && bits == 32 {
                let count = byteCount / MemoryLayout<Int32>.size
                let samples = data.bindMemory(to: Int32.self, capacity: count)
                for i in 0..<count {
                    let a = abs(Double(samples[i])) / 2147483648.0
                    if a > peak { peak = a }
                }
            }
        }
        return min(max(peak, 0), 1)
    }

    private static func formatFailure(_ detail: String) -> String {
        String(localized: "音量识别不可用：\(detail)")
    }

    private static func formatPermissionOrError(status: OSStatus, action: String) -> String {
        String(localized: "音量识别不可用：\(action)失败（错误码 \(status)），请在「系统设置 → 隐私与安全性 → 仅系统音频录制」中允许 Shigure")
    }

    // MARK: - 峰值窗口累加器（跨音频回调保峰，防短促水花声漏检）

    private final class PeakAccumulator: @unchecked Sendable {
        private let lock = NSLock()
        private var windowPeak: Double = 0
        private var hasPendingSample = false
        private var lastReturnedPeak: Double = 0
        private var lastCallbackAt: ContinuousClock.Instant?

        func record(peak: Double) {
            let clamped = peak.isFinite ? min(max(peak, 0), 1) : 0
            let now = ContinuousClock.now
            lock.withLock {
                if !hasPendingSample || clamped > windowPeak {
                    windowPeak = clamped
                }
                hasPendingSample = true
                lastCallbackAt = now
            }
        }

        func consumePercent() -> Double {
            let now = ContinuousClock.now
            return lock.withLock {
                if hasPendingSample {
                    let value = windowPeak
                    windowPeak = 0
                    hasPendingSample = false
                    lastReturnedPeak = value
                    return value * 100.0
                }
                if let last = lastCallbackAt, now - last < .milliseconds(150) {
                    return lastReturnedPeak * 100.0
                }
                lastReturnedPeak = 0
                return 0
            }
        }

        func reset() {
            lock.withLock {
                windowPeak = 0
                hasPendingSample = false
                lastReturnedPeak = 0
                lastCallbackAt = nil
            }
        }
    }
}
