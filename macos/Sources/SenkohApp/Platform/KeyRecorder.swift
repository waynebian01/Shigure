import AppKit
import ShigureCore

/// 触发键 / 动作热键录制：本地事件监视器捕获下一次键盘按键（可选修饰键）或鼠标按键。
@MainActor
final class KeyRecorder {
    enum Outcome: Sendable {
        case captured(String)
        case cancelled
        case unsupported(String)
    }

    private var monitor: Any?

    /// 录制单个触发键（不含修饰键，支持键盘主键与鼠标侧键）。
    func begin(_ completion: @escaping @MainActor (Outcome) -> Void) {
        end()
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .otherMouseDown]) { [weak self] event in
            guard let self else { return event }
            let outcome = Self.interpretTriggerKey(event)
            self.end()
            completion(outcome)
            return nil
        }
    }

    /// 录制「按键」动作热键（支持 CTRL/ALT/SHIFT/CMD 组合键及左/右/中/侧鼠标键）。
    func beginHotkey(_ completion: @escaping @MainActor (Outcome) -> Void) {
        end()
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .leftMouseDown, .rightMouseDown, .otherMouseDown]) { [weak self] event in
            guard let self else { return event }
            let outcome = Self.interpretHotkey(event)
            self.end()
            completion(outcome)
            return nil
        }
    }

    func end() {
        if let monitor {
            NSEvent.removeMonitor(monitor)
            self.monitor = nil
        }
    }

    var isRecording: Bool { monitor != nil }

    static func interpretTriggerKey(_ event: NSEvent) -> Outcome {
        switch event.type {
        case .otherMouseDown:
            if let name = MacKeyCodes.mouseButtonName(event.buttonNumber) { return .captured(name) }
            return .unsupported(String(localized: "该鼠标按键暂不支持, 请重试"))
        case .keyDown:
            if event.keyCode == 0x35 { return .cancelled } // Escape
            if MacKeyCodes.modifierKeyCodes.contains(event.keyCode) { return .unsupported(String(localized: "触发键不支持单独的修饰键, 请重试")) }
            if event.modifierFlags.contains(.option) { return .unsupported(String(localized: "触发键不支持 Option(ALT), 请重试")) }
            if event.modifierFlags.contains(.command) { return .unsupported(String(localized: "触发键不支持 Command 组合, 请重试")) }
            if let name = MacKeyCodes.name(for: event.keyCode) { return .captured(name) }
            return .unsupported(String(localized: "该按键暂不支持, 请重试"))
        default:
            return .unsupported(String(localized: "该按键暂不支持, 请重试"))
        }
    }

    static func interpretHotkey(_ event: NSEvent) -> Outcome {
        var mods: [String] = []
        let flags = event.modifierFlags
        if flags.contains(.option) { mods.append("ALT") }
        if flags.contains(.control) { mods.append("CTRL") }
        if flags.contains(.shift) { mods.append("SHIFT") }
        if flags.contains(.command) { mods.append("CMD") }

        switch event.type {
        case .leftMouseDown:
            return .captured((mods + ["LBUTTON"]).joined(separator: "-"))
        case .rightMouseDown:
            return .captured((mods + ["RBUTTON"]).joined(separator: "-"))
        case .otherMouseDown:
            if let name = MacKeyCodes.mouseButtonName(event.buttonNumber) {
                return .captured((mods + [name]).joined(separator: "-"))
            }
            return .unsupported(String(localized: "该鼠标按键暂不支持, 请重试"))
        case .keyDown:
            if event.keyCode == 0x35 && mods.isEmpty { return .cancelled }
            if MacKeyCodes.modifierKeyCodes.contains(event.keyCode) {
                return .unsupported(String(localized: "请同时按下主键，不能仅按修饰键"))
            }
            if let name = MacKeyCodes.name(for: event.keyCode) {
                return .captured((mods + [name]).joined(separator: "-"))
            }
            return .unsupported(String(localized: "该按键暂不支持, 请重试"))
        default:
            return .unsupported(String(localized: "该按键暂不支持, 请重试"))
        }
    }
}
