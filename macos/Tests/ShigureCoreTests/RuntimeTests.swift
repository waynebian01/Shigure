import Foundation
import Testing
@testable import ShigureCore

@Suite("状态构建、双行 1530 像素解码与姓名板 TTD")
struct StateAndPixelTests {
    static func topRowPixel(step: Int, value: UInt8) -> (UInt8, UInt8, UInt8) {
        let tier = (step - 1) / 255
        let g = (step - 1) % 255 + 1
        return (UInt8(tier), UInt8(g), value)
    }

    @Test("像素解码：6 段 1530 格 Row 0、双格 RGB24 与 Row 1 合并队伍行（1x 与 2x）")
    func dualRow1530PixelDecoder() {
        for scale in [1, 2] {
            // Row 1 合并队伍行 = 1(起始标记) + 160(40×4 RGB24生命格) + 255(最低档位) + 1(结束标记) = 417 格
            let totalCols = 425
            let width = totalCols * scale
            func rep(_ px: (UInt8, UInt8, UInt8), _ n: Int = 1) -> [(UInt8, UInt8, UInt8)] { Array(repeating: px, count: n * scale) }

            // Row 0: 锚点 + step 2/3 + 高段 step 600 + step 1530 + 红色终止
            var row0: [(UInt8, UInt8, UInt8)] = []
            row0 += rep((0, 0, 0), 2)
            row0 += rep(Self.topRowPixel(step: 1, value: 1))
            row0 += rep(Self.topRowPixel(step: 2, value: 5))
            row0 += rep(Self.topRowPixel(step: 3, value: 1))
            row0 += rep(Self.topRowPixel(step: 600, value: 42))
            row0 += rep(Self.topRowPixel(step: 1530, value: 88))
            row0 += rep((255, 0, 0))
            row0 += rep(Self.topRowPixel(step: 4, value: 99))
            row0 += rep((0, 0, 0), max(0, totalCols - 9))

            // Row 1: 合并队伍行（(0,2,161) + 160 RGB24 生命格 + 255 格队伍数据 + (255,0,0)）
            var row1: [(UInt8, UInt8, UInt8)] = []
            row1 += rep((0, 0, 0), 2)
            row1 += rep((0, 2, 161)) // Row 1 锚点
            // 成员 1 的 4 个 RGB24 格：health=100, healthMax=200, incoming=10, absorb=20
            row1 += rep((0, 0, 100))
            row1 += rep((0, 0, 200))
            row1 += rep((0, 0, 10))
            row1 += rep((0, 0, 20))
            row1 += rep((0, 0, 0), 156) // 其余 39 名成员
            // 255 格队伍状态数据（step 1..255）
            row1 += rep((0, 1, 75))
            row1 += rep((0, 2, 2))
            for step in 3...255 {
                row1 += rep(Self.topRowPixel(step: step, value: 0))
            }
            row1 += rep((255, 0, 0)) // 结束标记
            row1 += rep((0, 0, 0), max(0, totalCols - 419))

            var rows: [[(UInt8, UInt8, UInt8)]] = []
            for _ in 0..<(4 * scale) { rows.append(Array(repeating: (0, 0, 0), count: width)) }
            for _ in 0..<scale { rows.append(Array(row0.prefix(width))) }
            for _ in 0..<scale { rows.append(Array(row1.prefix(width))) }
            rows.append(Array(repeating: (0, 0, 0), count: width))

            let decoded = PixelDecoder.decode(PixelBuffer.make(rows: rows))
            #expect(decoded.failureReason == nil, "scale \(scale): \(decoded.failureReason ?? "")")
            #expect(decoded.rowData[1] == 1)
            #expect(decoded.rowData[2] == 5)
            #expect(decoded.rowData[3] == 1)
            #expect(decoded.rowData[600] == 42)
            #expect(decoded.rowData[1530] == 88)
            #expect(decoded.rowData[4] == nil)
            #expect(decoded.groupHealthData[1] == GroupMemberHealthRaw(health: 100, healthMax: 200, incomingHeals: 10, healAbsorbs: 20))
            #expect(decoded.groupRowData[1] == 75)
            #expect(decoded.groupRowData[2] == 2)
        }
    }

    @Test("无 CountBars 时不报错失败（支持 Yonaguni 纯双行布局）")
    func noCountBarsSucceeds() {
        let top: [(UInt8, UInt8, UInt8)] = [
            Self.topRowPixel(step: 1, value: 1),
            Self.topRowPixel(step: 2, value: 5),
            (255, 0, 0)
        ]
        let empty = Array(repeating: (0, 0, 0) as (UInt8, UInt8, UInt8), count: 3)
        let d = PixelDecoder.decode(PixelBuffer.make(rows: [top, empty]))
        #expect(d.failureReason == nil)
        #expect(d.rowData[2] == 5)
    }

    @Test("像素解码失败路径：缺少起始锚点")
    func pixelMissingAnchor() {
        let empty = PixelBuffer.make(rows: [Array(repeating: (0, 0, 0), count: 10), Array(repeating: (0, 0, 0), count: 10)])
        #expect(PixelDecoder.decode(empty).failureReason == "未找到有效的状态像素起始标记")
    }

    @Test("像素解码：MacBook 顶部下移场景下沿左上角向上引导竖线精确定位（含 3D 暗色干扰与 1px 过渡缝）")
    func topGuideVerticalLineLocatesOffsetMainRow() {
        let guidePx: (UInt8, UInt8, UInt8) = (
            MainPixelLayout.topGuideRed,
            MainPixelLayout.topGuideGreen,
            MainPixelLayout.topGuideBlue
        )
        for scale in [1, 2] {
            let width = 32 * scale
            let anchorX = 2 * scale
            var rows: [[(UInt8, UInt8, UInt8)]] = []

            // 模拟窗口标题栏（无引导线、含随机暗色像素）
            for _ in 0..<(3 * scale) {
                var titleRow = Array(repeating: (32 as UInt8, 32 as UInt8, 36 as UInt8), count: width)
                titleRow[10 * scale] = (0, 1, 14) // 伪造 step==1 暗色像素
                rows.append(titleRow)
            }

            // 模拟 UIParent 上方的 3D 暗色森林场景 + 左上角向上延伸的纯洋红竖线
            for rowIdx in 0..<(12 * scale) {
                var sceneRow = Array(repeating: (4 as UInt8, 18 as UInt8, 10 as UInt8), count: width)
                // 在 3D 场景中植入多个与 step==1 相同的暗色像素 (0, 1, B)
                sceneRow[(6 + (rowIdx % 5)) * scale] = (0, 1, 23)
                for dx in 0..<scale {
                    sceneRow[anchorX + dx] = guidePx
                }
                rows.append(sceneRow)
            }

            // 模拟 Retina / 缩放边界的 1 物理像素过渡行
            rows.append(Array(repeating: (12, 8, 14), count: width))

            let expectedMainY = rows.count
            var mainRow = Array(repeating: (0 as UInt8, 0 as UInt8, 0 as UInt8), count: width)
            func writeCell(_ cell: Int, _ px: (UInt8, UInt8, UInt8), into row: inout [(UInt8, UInt8, UInt8)]) {
                for dx in 0..<scale {
                    row[anchorX + cell * scale + dx] = px
                }
            }
            writeCell(0, Self.topRowPixel(step: 1, value: 1), into: &mainRow)
            writeCell(1, Self.topRowPixel(step: 2, value: 11), into: &mainRow)
            writeCell(2, Self.topRowPixel(step: 3, value: 2), into: &mainRow)
            writeCell(3, (255, 0, 0), into: &mainRow)
            for _ in 0..<scale { rows.append(mainRow) }
            rows.append(Array(repeating: (0, 0, 0), count: width))

            let decoded = PixelDecoder.decode(PixelBuffer.make(rows: rows))
            #expect(decoded.failureReason == nil, "scale \(scale): \(decoded.failureReason ?? "")")
            #expect(decoded.anchorRow == expectedMainY)
            #expect(decoded.rowData[1] == 1)
            #expect(decoded.rowData[2] == 11)
            #expect(decoded.rowData[3] == 2)
        }
    }

    @Test("像素解码：无引导竖线时跳过上方 3D 暗色伪锚点并准确命中主行")
    func fallbackScanSkipsDarkSceneFalsePositives() {
        let width = 20
        var rows: [[(UInt8, UInt8, UInt8)]] = []
        // 上方 3D 场景中的伪 (0, 1, B) 像素（无纯红终止格）
        for i in 0..<6 {
            var noise = Array(repeating: (3 as UInt8, 12 as UInt8, 8 as UInt8), count: width)
            noise[i + 1] = (0, 1, 99)
            rows.append(noise)
        }
        let expectedMainY = rows.count
        var mainRow = Array(repeating: (0 as UInt8, 0 as UInt8, 0 as UInt8), count: width)
        mainRow[0] = Self.topRowPixel(step: 1, value: 1)
        mainRow[1] = Self.topRowPixel(step: 2, value: 7)
        mainRow[2] = Self.topRowPixel(step: 3, value: 3)
        mainRow[3] = (255, 0, 0)
        rows.append(mainRow)
        rows.append(Array(repeating: (0, 0, 0), count: width))

        let decoded = PixelDecoder.decode(PixelBuffer.make(rows: rows))
        #expect(decoded.failureReason == nil)
        #expect(decoded.anchorRow == expectedMainY)
        #expect(decoded.rowData[2] == 7)
        #expect(decoded.rowData[3] == 3)
    }

    @Test("StateBuilder 使用真实 Yonaguni 正式服配置解码基础字段与 40 人队伍")
    func stateBuilderYonaguniRetail() throws {
        try Fixtures.withTempDirectory { dir in
            let paths = try Fixtures.makePaths(dir)
            let config = try ConfigService.load(configDirectory: paths.configDirectory(for: .retail), version: .retail)
            let builder = StateBuilder(config: config)
            let state = builder.build(
                rowData: [1: 1, 2: 5, 3: 1, 6: 1],
                barData: [:],
                healAbsorbData: [:],
                groupRowData: [:],
                groupHealthData: [1: GroupMemberHealthRaw(health: 65000, healthMax: 100000, incomingHeals: 5000, healAbsorbs: 10000)]
            )
            #expect(state.getInt("职业") == 5)
            #expect(state.getInt("专精") == 1)
            #expect(state.getBool("锚点") == true)
            #expect(state.group.count == 40)
            // 正式服 health256ToK 换算：raw * 256 / 1000；生命值 = (65000 + 5000 - 10000) / 100000 = 60%
            #expect(state.group["1"]?["当前生命值"] == .int(16640))
            #expect(state.group["1"]?["最大生命值"] == .int(25600))
            #expect(state.group["1"]?["生命值"] == .int(60))
        }
    }

    @Test("NameplateTtdTracker 回归估算、平滑与脱离重置")
    func nameplateTtdTracker() {
        let tracker = NameplateTtdTracker()
        let base = Date(timeIntervalSinceReferenceDate: 1000)
        // 模拟目标 1 在 5 秒内从 100% 线性降到 50%（每秒 10% -> 预计剩余 5 秒）
        for i in 0...10 {
            let t = base.addingTimeInterval(Double(i) * 0.5)
            let hp = 100 - i * 5
            var state = GameState()
            state.setValue("目标生命值", .int(hp))
            state.nameplates["1"] = ["存在": .bool(true), "生命值": .int(hp), "距离": .int(10), "战斗": .bool(true)]
            tracker.apply(to: &state, now: t)
            if i == 10 {
                let ttd = (state.nameplates["1"]?["TTD"] ?? nil)?.intValue ?? -1
                #expect(ttd >= 3 && ttd <= 8, "TTD 应在合理范围内，实得 \(ttd)")
            }
        }
        tracker.clear()
        var fresh = GameState()
        fresh.nameplates["1"] = ["存在": .bool(true), "生命值": .int(100), "距离": .int(10), "战斗": .bool(true)]
        tracker.apply(to: &fresh, now: base.addingTimeInterval(100))
        #expect(fresh.nameplates["1"]?["TTD"] == nil)
    }
}

// MARK: - 运行时循环（虚拟时钟）

final class ManualClock: RuntimeClock, @unchecked Sendable {
    private let lock = NSLock()
    private var current: Duration = .zero
    var stopAfter: Duration = .seconds(10)
    var onTick: (@Sendable (Duration) -> Void)?

    func now() -> Duration { lock.withLock { current } }

    func sleep(for duration: Duration) async throws {
        let next: Duration = lock.withLock {
            current += duration
            return current
        }
        onTick?(next)
        if next >= stopAfter { throw CancellationError() }
        await Task.yield()
    }
}

final class FakeTrigger: TriggerKeyState, @unchecked Sendable {
    private let lock = NSLock()
    private var down = false
    private var pressedLatch = false
    func resolve(keyName: String) -> TriggerKeyCode? {
        keyName == "BAD" ? nil : TriggerKeyCode(kind: .mouseButton(4), name: keyName)
    }
    func read(_ key: TriggerKeyCode) -> TriggerKeySample {
        lock.withLock {
            let sample = TriggerKeySample(isDown: down, wasPressed: pressedLatch)
            pressedLatch = false
            return sample
        }
    }
    func set(down value: Bool) { lock.withLock { down = value } }
    func click() { lock.withLock { pressedLatch = true } }
}

final class FakeScanner: ScreenScanner, @unchecked Sendable {
    var rowData: [Int: Int]? = [1: 1, 2: 5, 3: 1]
    func scan() async -> ScreenScanResult {
        ScreenScanResult(rowData: rowData, target: GameTarget(pid: 1, windowID: 1, bounds: .zero, bundleURL: nil))
    }
}

final class FakeKeyOutput: KeyOutput, @unchecked Sendable {
    private let lock = NSLock()
    private(set) var sent: [String] = []
    var failNext = false
    func send(hotkey: String, expectedTarget: GameTarget?) -> KeySendResult {
        lock.withLock {
            if failNext { failNext = false; return .failure("模拟失败") }
            sent.append(hotkey)
            return .success
        }
    }
    var count: Int { lock.withLock { sent.count } }
}

struct FakeLogic: RuntimeLogic {
    var decisions: [LogicDecision]
    func evaluate(classId: Int?, specId: Int?, specName: String?, state: inout GameState, runLogic: Bool) -> LogicEvaluation {
        LogicEvaluation(moduleName: "测试模块", decisions: runLogic ? decisions : [])
    }
}

@Suite("运行时循环")
struct RuntimeLoopTests {
    static func makeConfig() throws -> ConfigService {
        var root = JSONObject()
        root["锚点"] = .object(JSONObject([("step", .int(1)), ("type", .string("bool"))]))
        root["职业"] = .object(JSONObject([("step", .int(2)), ("type", .string("int"))]))
        root["专精"] = .object(JSONObject([("step", .int(3)), ("type", .string("int"))]))
        var cls = JSONObject()
        cls["1"] = .object(JSONObject())
        root["5"] = .object(cls)
        return ConfigService(root: root)
    }

    struct Harness {
        let clock = ManualClock()
        let trigger = FakeTrigger()
        let scanner = FakeScanner()
        let keys = FakeKeyOutput()
        let snapshots = SnapshotSink()

        func runtime(mode: SendMode, decisions: [LogicDecision], toggleKey: String = "XBUTTON2") throws -> ShigureRuntime {
            let sink = snapshots
            return ShigureRuntime(options: AppOptions(toggleKey: toggleKey, mode: mode), sessionId: 7, scanner: scanner,
                                 stateBuilder: StateBuilder(config: try Self.config()), keyOutput: keys, trigger: trigger,
                                 logic: FakeLogic(decisions: decisions), clock: clock) { sink.append($0) }
        }
        static func config() throws -> ConfigService { try RuntimeLoopTests.makeConfig() }
    }

    final class SnapshotSink: @unchecked Sendable {
        private let lock = NSLock()
        private var items: [RenderSnapshot] = []
        func append(_ s: RenderSnapshot) { lock.withLock { items.append(s) } }
        var all: [RenderSnapshot] { lock.withLock { items } }
    }

    static let cast = LogicDecision(hotkey: "CTRL-F1", step: "测试模块: 施放 X", unitInfo: [:], moduleName: "测试模块")

    @Test("switch 模式：上升沿切换，禁用时不发送")
    func switchMode() async throws {
        let h = Harness()
        let runtime = try h.runtime(mode: .switch, decisions: [Self.cast])
        h.clock.stopAfter = .milliseconds(1000)
        h.clock.onTick = { now in
            h.trigger.set(down: now >= .milliseconds(200) && now < .milliseconds(250))
        }
        await runtime.run()
        let snaps = h.snapshots.all
        #expect(snaps.first?.currentStep == "已启动")
        #expect(snaps.last?.currentStep == "已停止")
        #expect(snaps.contains { $0.enabled })
        #expect(h.keys.count > 0)
        #expect(snaps.allSatisfy { $0.sessionId == 7 })
    }

    @Test("click 模式：每次点击只发送一轮")
    func clickMode() async throws {
        let h = Harness()
        let runtime = try h.runtime(mode: .click, decisions: [Self.cast])
        h.clock.stopAfter = .milliseconds(1000)
        h.clock.onTick = { now in
            if now == .milliseconds(200) || now == .milliseconds(600) { h.trigger.click() }
        }
        await runtime.run()
        #expect(h.keys.count == 2)
        #expect(h.snapshots.all.allSatisfy { !$0.enabled })
    }

    @Test("hold 模式：按住期间启用，松开停止")
    func holdMode() async throws {
        let h = Harness()
        let runtime = try h.runtime(mode: .hold, decisions: [Self.cast])
        h.clock.stopAfter = .milliseconds(1000)
        h.clock.onTick = { now in
            h.trigger.set(down: now >= .milliseconds(200) && now < .milliseconds(500))
        }
        await runtime.run()
        #expect(h.keys.count >= 2 && h.keys.count <= 4)
        #expect(h.snapshots.all.contains { $0.currentStep == "按住结束" })
    }

    @Test("DelayMs 限流与 LogicDelayMs 暂停")
    func delays() async throws {
        let h = Harness()
        let limited = LogicDecision(hotkey: "A", step: "s", unitInfo: [:], moduleName: "m", delayMs: 300, rateLimitKey: "m:0")
        let pausing = LogicDecision(hotkey: "B", step: "s", unitInfo: [:], moduleName: "m", logicDelayMs: 400)
        let runtime = try h.runtime(mode: .switch, decisions: [limited, pausing])
        h.clock.stopAfter = .milliseconds(1100)
        h.clock.onTick = { now in h.trigger.set(down: now >= .milliseconds(50) && now < .milliseconds(100)) }
        await runtime.run()
        let sent = h.keys.sent
        #expect(sent.filter { $0 == "B" }.count >= 2 && sent.filter { $0 == "B" }.count <= 3)
        #expect(sent.filter { $0 == "A" }.count <= sent.filter { $0 == "B" }.count)
    }

    @Test("协调器：重启 latest-wins，快照带会话 id，停止后发出 stopped")
    func coordinator() async throws {
        let sink = SnapshotSink()
        let clock = ManualClock()
        clock.stopAfter = .seconds(3600)
        let coordinator = RuntimeCoordinator { options, id, publish in
            ShigureRuntime(options: options, sessionId: id, scanner: FakeScanner(), stateBuilder: StateBuilder(config: try! RuntimeLoopTests.makeConfig()),
                          keyOutput: FakeKeyOutput(), trigger: FakeTrigger(), logic: FakeLogic(decisions: []), clock: clock, onSnapshot: publish)
        }
        let events = await coordinator.events()
        let collector = Task<[UInt64], Never> {
            var stopped: [UInt64] = []
            for await event in events {
                switch event {
                case .snapshot(let s): sink.append(s)
                case .stopped(let id): stopped.append(id); if stopped.count == 2 { return stopped }
                case .failed: break
                }
            }
            return stopped
        }
        await coordinator.start(AppOptions())
        #expect(await coordinator.isRunning)
        #expect(await coordinator.currentSessionId == 1)
        await coordinator.restart(AppOptions(mode: .click))
        #expect(await coordinator.currentSessionId == 2)
        await coordinator.stop()
        #expect(await !coordinator.isRunning)
        let stopped = await collector.value
        #expect(stopped == [1, 2])
    }

    final class FakeVolumeInput: VolumeInput, @unchecked Sendable {
        private let lock = NSLock()
        var sample = VolumePeakSample(peakPercent: 32.5)
        private(set) var readCount = 0
        private(set) var releaseCount = 0

        func readPeak(expectedTarget: GameTarget?) -> VolumePeakSample {
            lock.withLock {
                readCount += 1
                return sample
            }
        }

        func release() {
            lock.withLock { releaseCount += 1 }
        }
    }

    struct VolumeAwareLogic: RuntimeLogic {
        var needsVolume: Bool
        func requiresVolume(classId: Int?, specId: Int?, state: GameState) -> Bool { needsVolume }
        func evaluate(classId: Int?, specId: Int?, specName: String?, state: inout GameState, runLogic: Bool) -> LogicEvaluation {
            let hit = (state.getValue(BuiltinConditionFields.volumeRecognition)?.doubleValue ?? 0) >= 20
            let decision = LogicDecision(hotkey: hit ? "F1" : nil, step: hit ? "钓鱼收杆" : "等待水花", unitInfo: [:], moduleName: "钓鱼模块")
            return LogicEvaluation(moduleName: "钓鱼模块", decisions: runLogic ? [decision] : [])
        }
    }

    @Test("音量识别：按需采集、条件命中与停止自动释放")
    func volumeRecognitionOnDemand() async throws {
        // 1. 模块依赖检测：仅启用规则/公式引用「音量识别」时返回 true
        var mod = ModuleDefinition()
        mod.name = "钓鱼测试"
        var rule = ModuleRule()
        rule.enabled = false
        rule.condition = "音量识别 >= 20"
        rule.spell = "钓鱼"
        mod.rules = [rule]
        #expect(!ModuleLogic.requiresVolume(mod))
        mod.rules[0].enabled = true
        #expect(ModuleLogic.requiresVolume(mod))

        // 2. 运行时按需读取音量峰值并在条件命中时触发发送，停止后释放
        let clock = ManualClock()
        clock.stopAfter = .milliseconds(400)
        let trigger = FakeTrigger()
        let keys = FakeKeyOutput()
        let volume = FakeVolumeInput()
        let sink = SnapshotSink()
        let runtime = ShigureRuntime(
            options: AppOptions(mode: .switch),
            sessionId: 9,
            scanner: FakeScanner(),
            stateBuilder: StateBuilder(config: try Self.makeConfig()),
            keyOutput: keys,
            trigger: trigger,
            logic: VolumeAwareLogic(needsVolume: true),
            volumeInput: volume,
            clock: clock
        ) { sink.append($0) }
        clock.onTick = { now in
            trigger.set(down: now >= .milliseconds(50) && now < .milliseconds(100))
        }
        await runtime.run()
        #expect(volume.readCount > 0)
        #expect(volume.releaseCount > 0)
        #expect(keys.count >= 1)
        #expect(sink.all.contains { $0.state?.getValue(BuiltinConditionFields.volumeRecognition)?.doubleValue == 32.5 })

        // 3. 模块未引用音量识别且未开启 observeVolume 时不调用采集
        let unusedVolume = FakeVolumeInput()
        let clock2 = ManualClock()
        clock2.stopAfter = .milliseconds(300)
        let runtime2 = ShigureRuntime(
            options: AppOptions(mode: .switch),
            sessionId: 10,
            scanner: FakeScanner(),
            stateBuilder: StateBuilder(config: try Self.makeConfig()),
            keyOutput: FakeKeyOutput(),
            trigger: FakeTrigger(),
            logic: VolumeAwareLogic(needsVolume: false),
            volumeInput: unusedVolume,
            clock: clock2
        ) { _ in }
        await runtime2.run()
        #expect(unusedVolume.readCount == 0)
        #expect(unusedVolume.releaseCount > 0)
    }
}
