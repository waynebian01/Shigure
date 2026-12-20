import SwiftUI

/// 主窗口的宽度预算，单一来源。
///
/// 为什么需要一份「预算」：`NavigationSplitView` 在 macOS 上不会为侧栏保底 —— 详情区报多大
/// 的最小宽度，它就把侧栏挤多窄，直到侧栏被完全推出窗口左边。详情区里的 `HSplitView` 也一样：
/// 装不下就整体左移而不是压缩。
///
/// 因此每页都基于实际内容声明真实的最小宽度，并通过 `windowMin` 作为 `NSWindow.contentMinSize` 保底。
enum Layout {
    // MARK: 主导航侧栏

    static let sidebarMin: CGFloat = 186
    static let sidebarIdeal: CGFloat = 206
    static let sidebarMax: CGFloat = 260

    // MARK: 整合配置与宏页（左侧树状导航 + 右侧工作区）

    static let configTreeMin: CGFloat = 196
    static let configTreeIdeal: CGFloat = 216
    static let configTreeMax: CGFloat = 260

    /// 编辑器内部再分栏（技能列表 / 物品列表 + 数据库）两栏各自的下限。
    static let innerPrimaryMin: CGFloat = 380
    static let innerSecondaryMin: CGFloat = 240

    /// 右侧主体：要放得下内部分栏的两栏 + 分隔条 + 内边距。
    static let editorMin: CGFloat = innerPrimaryMin + innerSecondaryMin + 20   // 640

    // MARK: 模块页

    static let moduleListMin: CGFloat = 196
    static let moduleListIdeal: CGFloat = 216
    static let moduleListMax: CGFloat = 250

    /// 规则表固定列合计 + 间距 + 内边距的最小可用宽度。
    static let moduleEditorMin: CGFloat = 650

    // MARK: 汇总

    /// 详情区的最小宽度 = 最宽的那一页。
    static let detailMin: CGFloat = max(configTreeMin + editorMin, moduleListMin + moduleEditorMin)

    /// 窗口最小宽度：侧栏理想宽 + 详情区最小宽 + 安全余量。
    static let windowMin: CGFloat = sidebarIdeal + detailMin + 84
    static let windowMinHeight: CGFloat = 640
}
