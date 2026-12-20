import AppKit
import SwiftUI
import ShigureCore

// MARK: - 语义状态胶囊

enum StatusPillTone {
    case neutral, accent, success, warning, danger

    var foreground: Color {
        switch self {
        case .neutral: return .secondary
        case .accent: return .accentColor
        case .success: return .green
        case .warning: return .orange
        case .danger: return .red
        }
    }

    var background: Color {
        switch self {
        case .neutral: return Color.secondary.opacity(0.12)
        case .accent: return Color.accentColor.opacity(0.14)
        case .success: return Color.green.opacity(0.14)
        case .warning: return Color.orange.opacity(0.16)
        case .danger: return Color.red.opacity(0.16)
        }
    }
}

/// 遵循 Apple HIG 的轻量语义胶囊标签（支持可选状态圆点与等宽数字）。
struct StatusPill: View {
    let text: String
    var tone: StatusPillTone = .neutral
    var showDot: Bool = false

    init(_ text: String, tone: StatusPillTone = .neutral, showDot: Bool = false) {
        self.text = text
        self.tone = tone
        self.showDot = showDot
    }

    var body: some View {
        HStack(spacing: 5) {
            if showDot {
                Circle()
                    .fill(tone.foreground)
                    .frame(width: 6, height: 6)
            }
            Text(text)
                .font(.caption.weight(.medium))
                .monospacedDigit()
                .lineLimit(1)
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 3)
        .foregroundStyle(tone.foreground)
        .background(tone.background, in: Capsule())
        .fixedSize(horizontal: true, vertical: true)
    }
}

/// 正式服 / 无限服版本徽章。
struct VersionBadge: View {
    let version: GameVersion

    var body: some View {
        StatusPill(
            String(localized: version.localizedName),
            tone: version.isForever ? .warning : .accent
        )
    }
}

// MARK: - 自适应换行流式布局（防止多控件横向挤压或互相遮挡）

/// 轻量 SwiftUI FlowLayout：当子元素在一行放不下时自动折行，彻底消除横向遮挡与截断。
struct FlowLayout: SwiftUI.Layout {
    var horizontalSpacing: CGFloat = 10
    var verticalSpacing: CGFloat = 8

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let maxWidth = proposal.width ?? .infinity
        var currentX: CGFloat = 0
        var currentY: CGFloat = 0
        var lineHeight: CGFloat = 0
        var usedWidth: CGFloat = 0

        for subview in subviews {
            let size = subview.sizeThatFits(.unspecified)
            if currentX > 0 && currentX + size.width > maxWidth {
                currentY += lineHeight + verticalSpacing
                currentX = 0
                lineHeight = 0
            }
            usedWidth = max(usedWidth, currentX + size.width)
            lineHeight = max(lineHeight, size.height)
            currentX += size.width + horizontalSpacing
        }

        return CGSize(
            width: proposal.width ?? usedWidth,
            height: currentY + lineHeight
        )
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var currentX = bounds.minX
        var currentY = bounds.minY
        var lineHeight: CGFloat = 0

        for subview in subviews {
            let size = subview.sizeThatFits(.unspecified)
            if currentX > bounds.minX && currentX + size.width > bounds.maxX + 0.5 {
                currentY += lineHeight + verticalSpacing
                currentX = bounds.minX
                lineHeight = 0
            }
            subview.place(
                at: CGPoint(x: currentX, y: currentY),
                anchor: .topLeading,
                proposal: ProposedViewSize(size)
            )
            lineHeight = max(lineHeight, size.height)
            currentX += size.width + horizontalSpacing
        }
    }
}

// MARK: - 表面容器与统一栏位

/// macOS「系统设置」风格的圆角图标徽章（24×24 连续圆角底色 + 白色 SF Symbol）。
struct SettingsRowIcon: View {
    let systemName: String
    let color: Color

    var body: some View {
        Image(systemName: systemName)
            .font(.system(size: 12, weight: .semibold))
            .foregroundStyle(.white)
            .frame(width: 24, height: 24)
            .background(
                RoundedRectangle(cornerRadius: 6, style: .continuous)
                    .fill(color.gradient)
            )
    }
}

/// 遵循 macOS 语义色的圆角分组卡片（自动适配深浅色与提高对比度）。
struct HIGCard<Content: View>: View {
    var padding: CGFloat = 12
    @ViewBuilder var content: () -> Content

    var body: some View {
        content()
            .padding(padding)
            .background(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .fill(Color(nsColor: .controlBackgroundColor))
            )
            .overlay(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .strokeBorder(Color(nsColor: .separatorColor).opacity(0.65), lineWidth: 1)
            )
    }
}

/// 表格列头条：固定与下方自定义列表使用一致的水平内边距，保证列头与单元格精确对齐。
struct TableColumnHeaderBar<Content: View>: View {
    var horizontalPadding: CGFloat = 16
    @ViewBuilder var content: () -> Content

    var body: some View {
        content()
            .font(.caption.weight(.medium))
            .foregroundStyle(.secondary)
            .padding(.horizontal, horizontalPadding)
            .padding(.vertical, 6)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(Color(nsColor: .controlBackgroundColor).opacity(0.55))
    }
}

/// 编辑器底部统一操作条（状态胶囊 + 路径 + 放弃/刷新/保存）。
struct EditorFooterBar: View {
    let statusText: String
    let isDirty: Bool
    let isSaving: Bool
    let canSave: Bool
    let filePath: String?
    var saveShortcut: Bool = true
    let onDiscard: () -> Void
    let onReload: () -> Void
    let onSave: () -> Void

    var body: some View {
        HStack(spacing: 10) {
            StatusPill(
                isDirty ? String(localized: "未保存") : String(localized: "已就绪"),
                tone: isDirty ? .warning : .success,
                showDot: true
            )

            VStack(alignment: .leading, spacing: 1) {
                Text(statusText)
                    .font(.caption)
                    .foregroundStyle(isDirty ? .orange : .secondary)
                    .lineLimit(1)
                    .truncationMode(.tail)
                if let filePath, !filePath.isEmpty {
                    Text(filePath)
                        .font(.caption2.monospaced())
                        .foregroundStyle(.tertiary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                        .help(filePath)
                }
            }
            .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)

            HStack(spacing: 8) {
                if isDirty {
                    Button("放弃修改", action: onDiscard)
                        .controlSize(.regular)
                }
                Button(action: onReload) {
                    Label("刷新", systemImage: "arrow.clockwise")
                }
                .controlSize(.regular)
                .help("从当前项目插件重新加载")

                saveButton
            }
            .fixedSize()
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 9)
        .background(.bar)
    }

    @ViewBuilder
    private var saveButton: some View {
        let btn = Button(action: onSave) {
            Label(
                String(localized: isSaving ? "保存中…" : "保存"),
                systemImage: "square.and.arrow.down"
            )
        }
        .buttonStyle(.borderedProminent)
        .controlSize(.regular)
        .disabled(!canSave || isSaving)

        if saveShortcut {
            btn.keyboardShortcut("s", modifiers: [.command])
        } else {
            btn
        }
    }
}

/// 分段容量进度条（参考 Windows MacroCapacityBar，采用 Apple HIG 语义色）。
struct MacroCapacityProgressBar: View {
    let dynamicSlots: Int
    let staticSlots: Int
    let specialSlots: Int
    let capacity: Int

    private var total: Int { dynamicSlots + staticSlots + specialSlots }
    private var isOverflow: Bool { total > capacity }

    var body: some View {
        GeometryReader { geo in
            let w = max(1, geo.size.width)
            let denom = max(1, Double(capacity))
            let dynW = min(w, w * Double(dynamicSlots) / denom)
            let statW = min(max(0, w - dynW), w * Double(staticSlots) / denom)
            let specW = min(max(0, w - dynW - statW), w * Double(specialSlots) / denom)

            ZStack(alignment: .leading) {
                Capsule()
                    .fill(Color.secondary.opacity(0.14))
                if isOverflow {
                    Capsule()
                        .fill(Color.red)
                } else {
                    HStack(spacing: 0) {
                        if dynW > 0 { Rectangle().fill(Color.accentColor).frame(width: dynW) }
                        if statW > 0 { Rectangle().fill(Color.green).frame(width: statW) }
                        if specW > 0 { Rectangle().fill(Color.purple).frame(width: specW) }
                    }
                    .clipShape(Capsule())
                }
            }
        }
        .frame(height: 6)
    }
}

/// 紧凑搜索框（带放大镜图标和一键清除按钮）。
struct CompactSearchField: View {
    let placeholder: LocalizedStringKey
    @Binding var text: String

    var body: some View {
        HStack(spacing: 6) {
            Image(systemName: "magnifyingglass")
                .font(.caption)
                .foregroundStyle(.secondary)
            TextField(placeholder, text: $text)
                .textFieldStyle(.plain)
            if !text.isEmpty {
                Button {
                    text = ""
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .help("清除搜索")
            }
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 5)
        .background(
            RoundedRectangle(cornerRadius: 7, style: .continuous)
                .fill(Color(nsColor: .textBackgroundColor))
        )
        .overlay(
            RoundedRectangle(cornerRadius: 7, style: .continuous)
                .strokeBorder(Color(nsColor: .separatorColor).opacity(0.8), lineWidth: 1)
        )
    }
}
