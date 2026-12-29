import AppKit
import SwiftUI
import ShigureCore

// MARK: - 配置与宏整合树节点定义（参考 Windows ClassConfigEditorControl + ConfigTreeSidebar）

enum ConfigTreeNodeId: Hashable {
    // 专精 / 职业配置
    case state(String)       // ClassStateCatalog category key
    case aura(Int)           // 0...10 index into ConfigAuraBucket.all
    case spellCooldowns
    case itemCooldowns
    case equippedItems
    case totems
    case stats
    case talents
    case overrides
    case currentQueue
    case usableSpells
    case timeline
    case group
    case nameplates
    // 职业共用
    case spellsList
    case itemsList
    // 宏（整合自独立宏页）
    case macroStatic
    case macroDynamic
    case macroSpecial

    var isMacro: Bool {
        switch self {
        case .macroStatic, .macroDynamic, .macroSpecial: return true
        default: return false
        }
    }

    var isStateChild: Bool {
        if case .state = self { return true }
        return false
    }

    var isAuraChild: Bool {
        if case .aura = self { return true }
        return false
    }

    var breadcrumbParts: [String] {
        switch self {
        case .state(let cat):
            return [String(localized: "状态"), localizedReferenceText(ClassStateCatalog.displayName(of: cat))]
        case .aura(let idx):
            let name = ConfigAuraBucket.all.indices.contains(idx) ? ConfigAuraBucket.all[idx].title : ""
            return [String(localized: "光环"), localizedReferenceText(name)]
        case .spellCooldowns: return [String(localized: "技能冷却")]
        case .itemCooldowns: return [String(localized: "物品冷却")]
        case .equippedItems: return [String(localized: "装备")]
        case .totems: return [String(localized: "图腾")]
        case .stats: return [String(localized: "属性")]
        case .talents: return [String(localized: "天赋")]
        case .overrides: return [String(localized: "替换技")]
        case .currentQueue: return [String(localized: "技能列队")]
        case .usableSpells: return [String(localized: "技能可用")]
        case .timeline: return [String(localized: "时间轴")]
        case .group: return [String(localized: "队伍")]
        case .nameplates: return [String(localized: "姓名板")]
        case .spellsList: return [String(localized: "职业共用"), String(localized: "技能列表")]
        case .itemsList: return [String(localized: "职业共用"), String(localized: "物品列表")]
        case .macroStatic: return [String(localized: "宏"), String(localized: "静态宏")]
        case .macroDynamic: return [String(localized: "宏"), String(localized: "动态宏")]
        case .macroSpecial: return [String(localized: "宏"), String(localized: "特殊宏")]
        }
    }
}

struct ConfigAuraBucket: Identifiable {
    let index: Int
    let title: String
    var id: Int { index }

    static let all: [ConfigAuraBucket] = [
        ConfigAuraBucket(index: 0, title: "玩家·增益"),
        ConfigAuraBucket(index: 1, title: "玩家·减益"),
        ConfigAuraBucket(index: 2, title: "目标·敌对"),
        ConfigAuraBucket(index: 3, title: "目标·友善"),
        ConfigAuraBucket(index: 4, title: "焦点·敌对"),
        ConfigAuraBucket(index: 5, title: "焦点·友善"),
        ConfigAuraBucket(index: 6, title: "首领1·敌对"),
        ConfigAuraBucket(index: 7, title: "首领2·敌对"),
        ConfigAuraBucket(index: 8, title: "首领3·敌对"),
        ConfigAuraBucket(index: 9, title: "首领4·敌对"),
        ConfigAuraBucket(index: 10, title: "首领5·敌对")
    ]
}

// MARK: - 顶部职业 / 专精图标条（参考 Windows ClassIconStrip + SpecIconStrip）

struct ClassSpecStripBar: View {
    @Environment(AppModel.self) private var model
    @Bindable var configStore: ConfigEditorStore
    let showingMacros: Bool
    let onSelectClass: (Int) -> Void

    private var showSpecs: Bool {
        !configStore.isForever && configStore.specIds.count > 1
    }

    var body: some View {
        HStack(spacing: 12) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 10) {
                    // 职业图标组
                    HStack(spacing: 5) {
                        ForEach(configStore.classFiles) { file in
                            ClassStripIconButton(
                                classId: file.classId,
                                name: localizedReferenceText(file.name),
                                image: model.iconCatalog.classImage(file.classId),
                                isSelected: configStore.selectedClassId == file.classId
                            ) {
                                onSelectClass(file.classId)
                            }
                        }
                    }

                    // 正式服多专精时显示分隔线 + 专精图标组
                    if showSpecs, let classId = configStore.selectedClassId {
                        Divider()
                            .frame(height: 24)
                            .padding(.horizontal, 2)

                        HStack(spacing: 5) {
                            ForEach(configStore.specIds, id: \.self) { specId in
                                let name = localizedReferenceText(configStore.specName(specId))
                                SpecStripIconButton(
                                    name: name,
                                    image: model.iconCatalog.specImage(classId: classId, specId: specId),
                                    isSelected: !showingMacros && configStore.selectedSpecId == specId,
                                    dimmed: showingMacros
                                ) {
                                    configStore.selectedSpecId = specId
                                }
                            }
                        }
                    }
                }
                .padding(.vertical, 2)
                .padding(.horizontal, 2)
            }

            VersionBadge(version: configStore.loadedVersion)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 8)
        .background(.bar)
    }
}

private struct ClassStripIconButton: View {
    let classId: Int
    let name: String
    let image: NSImage?
    let isSelected: Bool
    let action: () -> Void

    @State private var isHovered = false

    var body: some View {
        Button(action: action) {
            ZStack {
                if let image {
                    Image(nsImage: image)
                        .resizable()
                        .aspectRatio(contentMode: .fill)
                } else {
                    Text(String(name.prefix(1)))
                        .font(.caption.bold())
                        .foregroundStyle(.secondary)
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .background(Color.secondary.opacity(0.15))
                }
            }
            .frame(width: 30, height: 30)
            .clipShape(RoundedRectangle(cornerRadius: 7, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 7, style: .continuous)
                    .strokeBorder(
                        isSelected ? Color.accentColor : (isHovered ? Color.primary.opacity(0.35) : Color.primary.opacity(0.12)),
                        lineWidth: isSelected ? 2 : 1
                    )
            )
            .shadow(color: isSelected ? Color.accentColor.opacity(0.35) : .clear, radius: 3, y: 1)
            .scaleEffect(isHovered && !isSelected ? 1.04 : 1.0)
            .animation(.easeOut(duration: 0.12), value: isHovered)
            .animation(.easeOut(duration: 0.15), value: isSelected)
        }
        .buttonStyle(.plain)
        .onHover { isHovered = $0 }
        .help(name)
        .accessibilityLabel(name)
    }
}

private struct SpecStripIconButton: View {
    let name: String
    let image: NSImage?
    let isSelected: Bool
    let dimmed: Bool
    let action: () -> Void

    @State private var isHovered = false

    var body: some View {
        Button(action: action) {
            HStack(spacing: 5) {
                if let image {
                    Image(nsImage: image)
                        .resizable()
                        .aspectRatio(contentMode: .fill)
                        .frame(width: 20, height: 20)
                        .clipShape(RoundedRectangle(cornerRadius: 5, style: .continuous))
                }
                Text(name)
                    .font(.callout.weight(isSelected ? .semibold : .regular))
                    .lineLimit(1)
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 4)
            .frame(height: 30)
            .foregroundStyle(isSelected ? .white : .primary)
            .background(
                RoundedRectangle(cornerRadius: 7, style: .continuous)
                    .fill(isSelected ? Color.accentColor : (isHovered ? Color.secondary.opacity(0.15) : Color.secondary.opacity(0.08)))
            )
            .overlay(
                RoundedRectangle(cornerRadius: 7, style: .continuous)
                    .strokeBorder(isSelected ? Color.clear : Color.primary.opacity(0.1), lineWidth: 1)
            )
            .opacity(dimmed ? 0.6 : 1.0)
        }
        .buttonStyle(.plain)
        .onHover { isHovered = $0 }
        .help(name)
    }
}

// MARK: - 左侧配置与宏整合树状导航栏

struct ConfigTreeSidebar: View {
    @Bindable var configStore: ConfigEditorStore
    @Bindable var macroStore: MacroEditorStore
    @Binding var selection: ConfigTreeNodeId

    @State private var statesExpanded = true
    @State private var aurasExpanded = false

    var body: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: 2) {
                sectionHeader(configStore.isForever ? String(localized: "职业配置") : String(localized: "专精配置"))

                // 1. 状态折叠组
                groupHeaderRow(
                    title: String(localized: "状态"),
                    svgIcon: "Status",
                    isExpanded: $statesExpanded,
                    isActiveGroup: selection.isStateChild,
                    badge: countBadge(totalStatesCount)
                ) {
                    if !statesExpanded {
                        withAnimation(.snappy(duration: 0.18)) {
                            statesExpanded = true
                            aurasExpanded = false
                        }
                    } else {
                        withAnimation(.snappy(duration: 0.18)) {
                            statesExpanded = false
                        }
                    }
                }
                if statesExpanded {
                    ForEach(configStore.stateCategories, id: \.self) { cat in
                        treeLeafRow(
                            title: localizedReferenceText(ClassStateCatalog.displayName(of: cat)),
                            node: .state(cat),
                            isChild: true,
                            badge: countBadge(stateCount(for: cat))
                        )
                    }
                }

                // 2. 光环折叠组
                groupHeaderRow(
                    title: String(localized: "光环"),
                    svgIcon: "capslock",
                    isExpanded: $aurasExpanded,
                    isActiveGroup: selection.isAuraChild,
                    badge: countBadge(totalAurasCount)
                ) {
                    if !aurasExpanded {
                        withAnimation(.snappy(duration: 0.18)) {
                            aurasExpanded = true
                            statesExpanded = false
                        }
                    } else {
                        withAnimation(.snappy(duration: 0.18)) {
                            aurasExpanded = false
                        }
                    }
                }
                if aurasExpanded {
                    ForEach(ConfigAuraBucket.all) { bucket in
                        treeLeafRow(
                            title: localizedReferenceText(bucket.title),
                            node: .aura(bucket.index),
                            isChild: true,
                            badge: countBadge(auraCount(for: bucket.index))
                        )
                    }
                }

                // 3. 其余专精配置项
                treeLeafRow(title: String(localized: "技能冷却"), svgIcon: "book", node: .spellCooldowns, badge: countBadge(configStore.spec.spells.count))
                treeLeafRow(title: String(localized: "物品冷却"), svgIcon: "EquippedItems", node: .itemCooldowns, badge: countBadge(configStore.spec.items.count))
                treeLeafRow(title: String(localized: "装备"), svgIcon: "EquippedItems", node: .equippedItems, badge: countBadge(configStore.spec.equippedItems.count))
                treeLeafRow(title: String(localized: "图腾"), svgIcon: "Totems", node: .totems, badge: countBadge(configStore.spec.totems.count))
                treeLeafRow(
                    title: String(localized: "属性"),
                    svgIcon: "person-gear",
                    node: .stats,
                    badge: countBadge(PlayerStatLayout.supportedStats(isForever: configStore.isForever).filter { configStore.spec.stats.contains($0.key) }.count)
                )
                treeLeafRow(title: String(localized: "天赋"), svgIcon: "Talents", node: .talents, badge: talentsBadge)
                treeLeafRow(title: String(localized: "替换技"), svgIcon: "Macros", node: .overrides, badge: countBadge(configStore.spec.overrides.count))
                treeLeafRow(title: String(localized: "技能列队"), svgIcon: "CommonFields", node: .currentQueue, badge: countBadge(configStore.spec.current.count))
                treeLeafRow(title: String(localized: "技能可用"), svgIcon: "Macros", node: .usableSpells, badge: countBadge(configStore.spec.usable.count))
                if !configStore.isForever {
                    treeLeafRow(
                        title: String(localized: "时间轴"),
                        svgIcon: "Timeline",
                        node: .timeline,
                        badge: configStore.spec.timeline == true ? TreeBadge(text: String(localized: "开"), accent: true) : nil
                    )
                }
                treeLeafRow(title: String(localized: "队伍"), svgIcon: "Party", node: .group, badge: groupBadge)
                treeLeafRow(title: String(localized: "姓名板"), svgIcon: "Nameplates", node: .nameplates, badge: nameplatesBadge)

                // 职业共用
                sectionHeader(String(localized: "职业共用"), topPadding: 10)
                treeLeafRow(title: String(localized: "技能列表"), svgIcon: "book", node: .spellsList, badge: countBadge(configStore.editableSpellsList.count))
                treeLeafRow(title: String(localized: "物品列表"), svgIcon: "EquippedItems", node: .itemsList, badge: countBadge(configStore.document?.itemsList.count ?? 0))

                // 宏（整合自独立宏页，顺序对齐 Windows：静态宏 / 动态宏 / 特殊宏）
                sectionHeader(String(localized: "宏"), topPadding: 10, dirtyDot: macroStore.isDirty)
                treeLeafRow(title: String(localized: "静态宏"), svgIcon: "Macros", node: .macroStatic, badge: countBadge(macroStore.staticCount))
                treeLeafRow(title: String(localized: "动态宏"), svgIcon: "Party", node: .macroDynamic, badge: countBadge(macroStore.dynamicCount))
                treeLeafRow(title: String(localized: "特殊宏"), svgIcon: "Macros", node: .macroSpecial, badge: countBadge(macroStore.specialCount))
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 8)
        }
        .background(Color(nsColor: .controlBackgroundColor).opacity(0.45))
        .onChange(of: selection) { _, newValue in
            if newValue.isStateChild && !statesExpanded {
                withAnimation(.snappy(duration: 0.18)) { statesExpanded = true }
            } else if newValue.isAuraChild && !aurasExpanded {
                withAnimation(.snappy(duration: 0.18)) { aurasExpanded = true }
            }
        }
    }

    // MARK: 徽章统计

    private struct TreeBadge {
        let text: String
        let accent: Bool
    }

    private func countBadge(_ count: Int) -> TreeBadge? {
        count > 0 ? TreeBadge(text: "\(count)", accent: false) : nil
    }

    private func stateCount(for category: String) -> Int {
        guard configStore.document != nil else { return 0 }
        let names = configStore.spec.nestedStates
            ? (configStore.spec.categorizedStates[category] ?? [])
            : configStore.spec.flatStates.filter { ClassStateCatalog.isInCategory(name: $0, category: category, isForever: configStore.isForever) }
        return names.filter { !ConfigEditorStore.fixedStateNames.contains($0) }.count
    }

    private var totalStatesCount: Int {
        configStore.stateCategories.reduce(0) { $0 + stateCount(for: $1) }
    }

    private func auraCount(for bucketIndex: Int) -> Int {
        guard configStore.document != nil else { return 0 }
        switch bucketIndex {
        case 0: return configStore.spec.playerAuras.count
        case 1: return configStore.spec.playerDebuffs.values.filter { !$0.isEmpty }.count
        case 2: return configStore.spec.targetHarmfulAuras.count
        case 3: return configStore.spec.targetHelpfulAuras.count
        case 4: return configStore.spec.focusHarmfulAuras.count
        case 5: return configStore.spec.focusHelpfulAuras.count
        case 6...10: return configStore.spec.bossHarmfulAuras(index: bucketIndex - 5).count
        default: return 0
        }
    }

    private var totalAurasCount: Int {
        ConfigAuraBucket.all.reduce(0) { $0 + auraCount(for: $1.index) }
    }

    private var talentsBadge: TreeBadge? {
        guard configStore.document != nil else { return nil }
        let count = configStore.spec.talents.count
        if count > 0 { return TreeBadge(text: "\(count)", accent: false) }
        if configStore.spec.traits?.hasAny == true { return TreeBadge(text: String(localized: "开"), accent: true) }
        return nil
    }

    private var groupBadge: TreeBadge? {
        guard let g = configStore.spec.group, g.groupSwitch else { return nil }
        let text = g.auras.isEmpty ? String(localized: "开") : String(localized: "开·\(g.auras.count)")
        return TreeBadge(text: text, accent: true)
    }

    private var nameplatesBadge: TreeBadge? {
        guard let np = configStore.spec.nameplates else { return nil }
        let text = np.auras.isEmpty ? String(localized: "开") : String(localized: "开·\(np.auras.count)")
        return TreeBadge(text: text, accent: true)
    }

    // MARK: 行视图组件

    private func sectionHeader(_ title: String, topPadding: CGFloat = 2, dirtyDot: Bool = false) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            if topPadding > 4 {
                Divider().padding(.vertical, 2)
            }
            HStack(spacing: 5) {
                Text(title)
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(.secondary)
                if dirtyDot {
                    Circle().fill(Color.orange).frame(width: 6, height: 6)
                }
                Spacer()
            }
            .padding(.horizontal, 8)
            .padding(.top, topPadding > 4 ? 2 : 0)
            .padding(.bottom, 2)
        }
    }

    private func groupHeaderRow(
        title: String,
        svgIcon: String,
        isExpanded: Binding<Bool>,
        isActiveGroup: Bool,
        badge: TreeBadge?,
        action: @escaping () -> Void
    ) -> some View {
        let highlighted = !isExpanded.wrappedValue && isActiveGroup
        return TreeRowButton(isSelected: highlighted, action: action) {
            HStack(spacing: 6) {
                UiIcon(name: isExpanded.wrappedValue ? "caret-down" : "caret-right", size: 10)
                    .foregroundStyle(isActiveGroup ? Color.accentColor : .secondary)
                    .frame(width: 12)
                UiIcon(name: svgIcon, size: 14)
                    .foregroundStyle(highlighted ? Color.white : (isActiveGroup ? Color.accentColor : .secondary))
                    .frame(width: 16)
                Text(title)
                    .font(.callout.weight(isActiveGroup ? .semibold : .regular))
                    .lineLimit(1)
                Spacer(minLength: 4)
                if let badge {
                    treeBadgeView(badge, onSelectedRow: highlighted)
                }
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 5)
        }
    }

    private func treeLeafRow(
        title: String,
        svgIcon: String? = nil,
        node: ConfigTreeNodeId,
        isChild: Bool = false,
        badge: TreeBadge?
    ) -> some View {
        let isSelected = selection == node
        return TreeRowButton(isSelected: isSelected) {
            selection = node
        } label: {
            HStack(spacing: 6) {
                if isChild {
                    Rectangle()
                        .fill(isSelected ? Color.white.opacity(0.6) : Color.secondary.opacity(0.25))
                        .frame(width: 1, height: 14)
                        .padding(.leading, 13)
                        .padding(.trailing, 4)
                } else if let svgIcon {
                    Color.clear.frame(width: 12)
                    UiIcon(name: svgIcon, size: 14)
                        .foregroundStyle(isSelected ? Color.white : .secondary)
                        .frame(width: 16)
                }
                Text(title)
                    .font(.callout.weight(isSelected ? .medium : .regular))
                    .lineLimit(1)
                Spacer(minLength: 4)
                if let badge {
                    treeBadgeView(badge, onSelectedRow: isSelected)
                }
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 5)
        }
    }

    private func treeBadgeView(_ badge: TreeBadge, onSelectedRow: Bool) -> some View {
        Text(badge.text)
            .font(.caption2.weight(.semibold).monospacedDigit())
            .padding(.horizontal, 6)
            .padding(.vertical, 1.5)
            .foregroundStyle(
                onSelectedRow
                    ? Color.white
                    : (badge.accent ? Color.accentColor : Color.secondary)
            )
            .background(
                Capsule().fill(
                    onSelectedRow
                        ? Color.white.opacity(0.24)
                        : (badge.accent ? Color.accentColor.opacity(0.15) : Color.secondary.opacity(0.12))
                )
            )
            .fixedSize()
    }
}

private struct TreeRowButton<Label: View>: View {
    let isSelected: Bool
    let action: () -> Void
    @ViewBuilder let label: () -> Label

    @State private var isHovered = false

    var body: some View {
        Button(action: action) {
            label()
                .frame(maxWidth: .infinity, alignment: .leading)
                .foregroundStyle(isSelected ? .white : .primary)
                .background(
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .fill(
                            isSelected
                                ? Color.accentColor
                                : (isHovered ? Color.primary.opacity(0.06) : Color.clear)
                        )
                )
                .contentShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
        }
        .buttonStyle(.plain)
        .onHover { isHovered = $0 }
    }
}
