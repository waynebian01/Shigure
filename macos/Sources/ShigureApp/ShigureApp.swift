import AppKit
import SwiftUI
import ShigureCore

@main
struct ShigureApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    @State private var model: AppModel

    init() {
        let model = AppModel()
        _model = State(initialValue: model)
        AppDelegate.sharedModel = model
    }

    var body: some Scene {
        Window("Shigure", id: "main") {
            MainWindow()
                .environment(model)
                .frame(minWidth: Layout.windowMin, minHeight: Layout.windowMinHeight)
                .onAppear {
                    AppDelegate.showInDock()
                }
        }
        .defaultSize(width: 1320, height: 840)
        .commands {
            CommandGroup(replacing: .newItem) {}
            SidebarCommands()
            PageCommands(model: model)
            RuntimeCommands(model: model)
        }

        MenuBarExtra {
            StatusMenu().environment(model)
        } label: {
            MenuBarLabel(model: model)
        }
        .menuBarExtraStyle(.menu)
    }
}

/// 「显示」菜单里的分页跳转：⌘1–⌘9、⌘0，顺序与侧栏一致。
struct PageCommands: Commands {
    let model: AppModel

    var body: some Commands {
        CommandGroup(after: .sidebar) {
            Divider()
            ForEach(Array(AppPage.allCases.enumerated()), id: \.element) { index, page in
                let action = { model.selectedPage = page }
                if let key = Self.shortcut(for: index) {
                    Button(action: action) { Text(page.title) }.keyboardShortcut(key, modifiers: [.command])
                } else {
                    Button(action: action) { Text(page.title) }
                }
            }
        }
    }

    /// 前十页拿 ⌘1…⌘9、⌘0；再往后不再占用数字键。
    private static func shortcut(for index: Int) -> KeyEquivalent? {
        switch index {
        case 0..<9: return KeyEquivalent(Character("\(index + 1)"))
        case 9: return "0"
        default: return nil
        }
    }
}

struct RuntimeCommands: Commands {
    let model: AppModel

    var body: some Commands {
        CommandMenu("运行") {
            Button(model.snapshot.enabled ? "关闭逻辑" : "开启逻辑") { model.toggleEnabled() }
                .keyboardShortcut("e", modifiers: [.command, .shift])
                .disabled(!model.isRunning)
            Divider()
            Button("启动运行") { model.startRuntime() }.disabled(model.isRunning)
            Button("重启运行") { model.restartRuntime(reason: String(localized: "手动重启")) }
            Button("停止运行") { model.stopRuntime() }.disabled(!model.isRunning)
            Divider()
            Button("更新配置") { model.updateConfigFromProject(showFeedback: true) }
                .keyboardShortcut("u", modifiers: [.command, .shift])
            Button("刷新模块") { model.reloadModules() }
                .keyboardShortcut("r", modifiers: [.command])
        }
    }
}

struct MenuBarLabel: View {
    let model: AppModel

    var body: some View {
        let isOn = model.isRunning && model.snapshot.enabled
        Image(systemName: isOn ? "bolt.fill" : "bolt")
            .symbolRenderingMode(.monochrome)
            .accessibilityLabel(isOn ? "Shigure - 已开启" : "Shigure - 已关闭")
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    @MainActor static var sharedModel: AppModel?
    private var closeObserver: NSObjectProtocol?

    func applicationDidFinishLaunching(_ notification: Notification) {
        closeObserver = NotificationCenter.default.addObserver(
            forName: NSWindow.willCloseNotification,
            object: nil,
            queue: .main
        ) { notification in
            let closing = notification.object as? NSWindow
            MainActor.assumeIsolated {
                guard let closing, closing.canBecomeMain else { return }
                let hasOtherMainWindow = NSApp.windows.contains { win in
                    win !== closing && win.canBecomeMain && !(win is NSPanel) && win.isVisible
                }
                if !hasOtherMainWindow {
                    NSApp.setActivationPolicy(.accessory)
                }
            }
        }
        Task { @MainActor in
            AppDelegate.sharedModel?.performStartupSequence()
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        Task { @MainActor in
            await AppDelegate.sharedModel?.shutdown()
            sender.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        if !flag {
            Self.showInDock()
            for window in sender.windows where window.canBecomeMain && !(window is NSPanel) {
                window.makeKeyAndOrderFront(nil)
            }
        }
        return true
    }

    @MainActor static func showInDock() {
        if NSApp.activationPolicy() != .regular {
            NSApp.setActivationPolicy(.regular)
        }
        NSApp.activate(ignoringOtherApps: true)
    }

    deinit {
        if let closeObserver {
            NotificationCenter.default.removeObserver(closeObserver)
        }
    }
}
