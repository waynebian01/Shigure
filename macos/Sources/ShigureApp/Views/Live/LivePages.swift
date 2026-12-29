import SwiftUI
import ShigureCore

// MARK: - 通用实时行组件

struct StatusRow: Identifiable, Hashable {
    let id: String
    let category: String
    let unit: String
    let name: String
    let spellId: String
    let type: String
    let value: String
    let iconId: Int64
    let isItem: Bool
}

enum StatusColumn { case category, unit, name, spellId, type, value }

struct LiveEmptyPlaceholder: View {
    @Environment(AppModel.self) private var model
    let title: LocalizedStringResource
    let symbol: String

    var body: some View {
        ContentUnavailableView {
            Label(model.isRunning ? title : "未运行", systemImage: symbol)
        } description: {
            Text(model.isRunning ? "已连接游戏，等待有效状态数据。" : "从工具栏启动运行会话后，这里会显示实时数据。")
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

/// 实时页面顶部分类筛选胶囊栏（与 Windows 实时页一致，支持自适应滚动防重叠）。
struct LiveFilterBar: View {
    let options: [(id: String, title: String)]
    @Binding var selection: String
    var trailingCount: Int? = nil

    var body: some View {
        HStack(spacing: 10) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 6) {
                    ForEach(options, id: \.id) { opt in
                        let selected = selection == opt.id
                        Button {
                            selection = opt.id
                        } label: {
                            Text(opt.title)
                                .font(.caption.weight(selected ? .semibold : .regular))
                                .padding(.horizontal, 10)
                                .padding(.vertical, 4)
                                .foregroundStyle(selected ? .white : .primary)
                                .background(
                                    selected ? Color.accentColor : Color.secondary.opacity(0.12),
                                    in: Capsule()
                                )
                        }
                        .buttonStyle(.plain)
                    }
                }
            }
            if let trailingCount {
                StatusPill(String(localized: "\(trailingCount) 项"), tone: .neutral)
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 8)
        .background(.bar)
    }
}

struct StatusSection: View {
    @Environment(AppModel.self) private var model
    let title: LocalizedStringResource
    let rows: [StatusRow]
    let columns: [StatusColumn]

    var body: some View {
        Section {
            if rows.isEmpty {
                Text("暂无数据").foregroundStyle(.secondary)
            } else {
                ForEach(rows) { row in
                    LabeledContent {
                        Text(row.value)
                            .monospacedDigit()
                            .textSelection(.enabled)
                    } label: {
                        HStack(spacing: 8) {
                            rowIcon(row)
                            if columns.contains(.category) {
                                Text(localizedReferenceText(row.category))
                                    .font(.callout)
                                    .foregroundStyle(.secondary)
                                    .lineLimit(1)
                                    .frame(width: 76, alignment: .leading)
                            }
                            VStack(alignment: .leading, spacing: 1) {
                                Text(localizedReferenceText(row.name))
                                if let detail = detailText(row) {
                                    Text(detail).font(.caption).foregroundStyle(.secondary)
                                }
                            }
                        }
                    }
                    .padding(.vertical, 1)
                }
            }
        } header: {
            HStack {
                Text(title)
                Spacer()
                Text("\(rows.count) 项").font(.caption).monospacedDigit().foregroundStyle(.secondary)
            }
        }
    }

    @ViewBuilder
    private func rowIcon(_ row: StatusRow) -> some View {
        if row.iconId > 0, let image = model.iconCatalog.image(id: row.iconId, isItem: row.isItem) {
            Image(nsImage: image).resizable().frame(width: 20, height: 20).clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
        } else {
            Circle().fill(CategoryAccent.color(row.category)).frame(width: 8, height: 8)
                .frame(width: 20, height: 20)
        }
    }

    private func detailText(_ row: StatusRow) -> String? {
        var parts: [String] = []
        if columns.contains(.unit), !row.unit.isEmpty { parts.append(localizedReferenceText(row.unit)) }
        if columns.contains(.type), !row.type.isEmpty { parts.append(localizedReferenceText(row.type)) }
        if columns.contains(.spellId), !row.spellId.isEmpty { parts.append("ID \(row.spellId)") }
        return parts.isEmpty ? nil : parts.joined(separator: " · ")
    }
}

enum CategoryAccent {
    static func color(_ category: String) -> Color {
        switch category {
        case "配置开关": return Color(red: 0xB0 / 255, green: 0x94 / 255, blue: 0xFF / 255)
        case "焦点": return Color(red: 0x78 / 255, green: 0xA8 / 255, blue: 0xFF / 255)
        case "鼠标": return Color(red: 0xF0 / 255, green: 0x8C / 255, blue: 0xC8 / 255)
        case "宠物": return Color(red: 0x8C / 255, green: 0xDC / 255, blue: 0x78 / 255)
        case "物品": return Color(red: 0xE8 / 255, green: 0xA0 / 255, blue: 0x5A / 255)
        case "模块": return .accentColor
        case "特殊": return .yellow
        case "能量": return .cyan
        case "目标": return .red
        case "角色属性": return .mint
        default:
            if category.hasPrefix("首领") { return Color(red: 0xFF / 255, green: 0x9E / 255, blue: 0x60 / 255) }
            return .secondary
        }
    }
}

// MARK: - 1. 状态页（含分类筛选胶囊）

struct StatusPage: View {
    @Environment(AppModel.self) private var model
    @State private var selectedCategory = ""
    @State private var observeVolume = false

    private static let unitCategories: Set<String> = [
        ClassStateCatalog.categoryTarget, ClassStateCatalog.categoryFocus, ClassStateCatalog.categoryMouseover,
        ClassStateCatalog.categoryPet, ClassStateCatalog.categoryBoss1, ClassStateCatalog.categoryBoss2,
        ClassStateCatalog.categoryBoss3, ClassStateCatalog.categoryBoss4, ClassStateCatalog.categoryBoss5
    ]

    private static let filterOptions: [(id: String, title: String)] = {
        var opts: [(String, String)] = [("", String(localized: "全部"))]
        for cat in ClassStateCatalog.bareStateCategories {
            let name = ClassStateCatalog.displayName(of: cat)
            opts.append((cat, localizedReferenceText(name)))
        }
        opts.append(("模块", String(localized: "模块")))
        return opts
    }()

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let rows = buildRows(state: state)
            let filtered = selectedCategory.isEmpty ? rows : rows.filter { $0.category == selectedCategory }
            VStack(spacing: 0) {
                HStack(spacing: 8) {
                    LiveFilterBar(options: Self.filterOptions, selection: $selectedCategory, trailingCount: filtered.count)
                    Toggle(isOn: $observeVolume) {
                        Label("监听音量", systemImage: observeVolume ? "speaker.wave.2.fill" : "speaker.wave.2")
                            .font(.caption)
                    }
                    .toggleStyle(.button)
                    .controlSize(.small)
                    .padding(.trailing, 12)
                    .help("实时采集魔兽世界进程音量峰值（0~100），方便调试钓鱼等音量识别阈值")
                }
                Divider()
                List {
                    StatusSection(title: "角色状态与资源", rows: filtered, columns: [.category, .name, .value])
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }
            .onChange(of: observeVolume) { _, newValue in
                model.setObserveVolume(newValue)
            }
            .onDisappear {
                if observeVolume {
                    observeVolume = false
                    model.setObserveVolume(false)
                }
            }
        } else {
            LiveEmptyPlaceholder(title: "等待游戏状态", symbol: "waveform.path.ecg")
        }
    }

    private func buildRows(state: GameState) -> [StatusRow] {
        var rows: [StatusRow] = []
        rows.append(StatusRow(id: "_ver", category: "模块", unit: "", name: "运行版本", spellId: "", type: "", value: model.snapshot.runningVersion.displayName, iconId: 0, isItem: false))
        if let module = model.snapshot.moduleName {
            rows.append(StatusRow(id: "_mod", category: "模块", unit: "", name: "匹配模块", spellId: "", type: "", value: module, iconId: 0, isItem: false))
        }
        for key in state.valueOrder where !state.itemIds.keys.contains(key)
            && !EncounterTimelineStateLayout.isField(key)
            && !key.hasPrefix(OverrideSpellLayout.prefix)
            && !key.hasPrefix(CurrentSpellLayout.prefix)
            && !key.hasPrefix(UsableSpellLayout.prefix)
            && !EquippedItemLayout.isField(key)
            && !TotemLayout.isField(key)
            && !PlayerStatLayout.isField(key)
            && !PlayerDebuffLayout.isField(key)
            && !TraitsLayout.isField(key) {
            let cat = (key == BuiltinConditionFields.volumeRecognition || key == "音量识别错误")
                ? "模块"
                : ClassStateCatalog.classifyField(key)
            if Self.unitCategories.contains(cat) { continue }
            if model.snapshot.runningVersion.isForever && key == "专精" { continue }
            let formattedValue: String
            if key == BuiltinConditionFields.volumeRecognition, case .double(let d)? = state.values[key] ?? nil {
                formattedValue = String(format: "%.1f", d)
            } else {
                formattedValue = (state.values[key] ?? nil)?.displayText ?? "-"
            }
            rows.append(StatusRow(id: key, category: cat, unit: "", name: key, spellId: "", type: "", value: formattedValue, iconId: 0, isItem: false))
        }
        return rows
    }
}

// MARK: - 2. 单位页（目标 / 焦点 / 鼠标 / 宠物 / 首领 1–5 + 筛选胶囊）

struct UnitsLivePage: View {
    @Environment(AppModel.self) private var model
    @State private var selectedUnit = ""

    private static let groups: [String] = [
        ClassStateCatalog.categoryTarget, ClassStateCatalog.categoryFocus, ClassStateCatalog.categoryMouseover,
        ClassStateCatalog.categoryPet, ClassStateCatalog.categoryBoss1, ClassStateCatalog.categoryBoss2,
        ClassStateCatalog.categoryBoss3, ClassStateCatalog.categoryBoss4, ClassStateCatalog.categoryBoss5
    ]

    private static let filterOptions: [(id: String, title: String)] =
        [("", String(localized: "全部"))] + groups.map { ($0, localizedReferenceText($0)) }

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let activeGroups = selectedUnit.isEmpty ? Self.groups : Self.groups.filter { $0 == selectedUnit }
            VStack(spacing: 0) {
                LiveFilterBar(options: Self.filterOptions, selection: $selectedUnit)
                Divider()
                List {
                    ForEach(activeGroups, id: \.self) { cat in
                        let rows = state.valueOrder.compactMap { key -> StatusRow? in
                            guard ClassStateCatalog.classifyField(key) == cat else { return nil }
                            return StatusRow(id: key, category: cat, unit: "", name: key, spellId: "", type: "", value: (state.values[key] ?? nil)?.displayText ?? "-", iconId: 0, isItem: false)
                        }
                        if !rows.isEmpty {
                            StatusSection(title: LocalizedStringResource(String.LocalizationValue(cat)), rows: rows, columns: [.name, .value])
                        }
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }
        } else {
            LiveEmptyPlaceholder(title: "等待单位状态", symbol: "target")
        }
    }
}

// MARK: - 3. 光环页

struct AurasLivePage: View {
    @Environment(AppModel.self) private var model

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let auraRows: [StatusRow] = state.auraOrder.compactMap { key in
                guard let parsed = SpellFieldKey.parseAura("auras." + key) else { return nil }
                let name = model.iconCatalog.spellName(parsed.spellId) ?? String(localized: "未知法术")
                let metric: String
                switch parsed.metric {
                case SpellFieldKey.auraApplications: metric = String(localized: "层数")
                case SpellFieldKey.auraExists: metric = String(localized: "存在")
                default: metric = String(localized: "时间")
                }
                return StatusRow(id: key, category: metric, unit: parsed.scope, name: name, spellId: String(parsed.spellId), type: metric,
                                 value: (state.auras[key] ?? nil)?.displayText ?? "-", iconId: parsed.spellId, isItem: false)
            }
            let debuffRows: [StatusRow] = state.valueOrder.compactMap { key in
                guard PlayerDebuffLayout.isField(key) else { return nil }
                return StatusRow(id: key, category: "玩家减益", unit: "", name: key, spellId: "", type: "", value: (state.values[key] ?? nil)?.displayText ?? "-", iconId: 0, isItem: false)
            }
            List {
                StatusSection(title: "监控光环", rows: auraRows, columns: [.category, .unit, .name, .spellId, .value])
                if !debuffRows.isEmpty {
                    StatusSection(title: "玩家减益槽（1–3）", rows: debuffRows, columns: [.name, .value])
                }
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))
        } else {
            LiveEmptyPlaceholder(title: "等待光环状态", symbol: "sparkles")
        }
    }
}

// MARK: - 4. 冷却页

struct CooldownsLivePage: View {
    @Environment(AppModel.self) private var model

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let spellRows: [StatusRow] = state.spellOrder.compactMap { key in
                guard let parsed = SpellFieldKey.parseSpell("spells." + key) else { return nil }
                let name = model.iconCatalog.spellName(parsed.spellId) ?? String(localized: "未知法术")
                let type = state.spellDisplayTypes[key] ?? {
                    switch parsed.metric {
                    case SpellFieldKey.spellChargeCooldown: return String(localized: "充能")
                    case SpellFieldKey.spellCount: return String(localized: "充能层数")
                    case SpellFieldKey.spellDuration: return String(localized: "冷却总时长")
                    default: return String(localized: "冷却")
                    }
                }()
                return StatusRow(id: key, category: type, unit: "", name: name, spellId: String(parsed.spellId), type: type,
                                 value: (state.spells[key] ?? nil)?.displayText ?? "-", iconId: parsed.spellId, isItem: false)
            }
            let itemRows: [StatusRow] = state.itemIds.sorted(by: { $0.key < $1.key }).map { field, itemId in
                StatusRow(id: "item:\(field)", category: "物品", unit: "", name: field, spellId: String(itemId), type: String(localized: "冷却"),
                          value: (state.values[field] ?? nil)?.displayText ?? "-", iconId: itemId, isItem: true)
            }
            List {
                StatusSection(title: "技能冷却与充能", rows: spellRows, columns: [.category, .name, .spellId, .value])
                if !itemRows.isEmpty {
                    StatusSection(title: "物品冷却", rows: itemRows, columns: [.name, .spellId, .value])
                }
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))
        } else {
            LiveEmptyPlaceholder(title: "等待冷却状态", symbol: "timer")
        }
    }
}

// MARK: - 5. 技能页

struct SkillsLivePage: View {
    @Environment(AppModel.self) private var model

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let overrideRows: [StatusRow] = state.valueOrder.compactMap { key in
                guard key.hasPrefix(OverrideSpellLayout.prefix) else { return nil }
                let idText = String(key.dropFirst(OverrideSpellLayout.prefix.count))
                let origId = Int64(idText) ?? 0
                let name = state.overrideDisplayNames[key] ?? model.iconCatalog.spellName(origId) ?? key
                let curVal = (state.values[key] ?? nil)?.int64Value ?? 0
                let targetName = curVal > 0 ? (model.iconCatalog.spellName(curVal).map { "\($0) (\(curVal))" } ?? String(curVal)) : "未替换"
                return StatusRow(id: key, category: "替换技", unit: "", name: name, spellId: idText, type: "", value: targetName, iconId: curVal > 0 ? curVal : origId, isItem: false)
            }
            let currentRows: [StatusRow] = state.valueOrder.compactMap { key in
                guard key.hasPrefix(CurrentSpellLayout.prefix) else { return nil }
                let raw = String(key.dropFirst(CurrentSpellLayout.prefix.count))
                let sid = Int64(raw) ?? 0
                let name = sid > 0 ? (model.iconCatalog.spellName(sid) ?? raw) : raw
                return StatusRow(id: key, category: "技能列队", unit: "", name: name, spellId: sid > 0 ? raw : "", type: "", value: (state.values[key] ?? nil)?.displayText ?? "-", iconId: sid, isItem: false)
            }
            let usableRows: [StatusRow] = state.valueOrder.compactMap { key in
                guard key.hasPrefix(UsableSpellLayout.prefix) else { return nil }
                let raw = String(key.dropFirst(UsableSpellLayout.prefix.count))
                let sid = Int64(raw) ?? 0
                let name = sid > 0 ? (model.iconCatalog.spellName(sid) ?? raw) : raw
                return StatusRow(id: key, category: "技能可用", unit: "", name: name, spellId: sid > 0 ? raw : "", type: "", value: (state.values[key] ?? nil)?.displayText ?? "-", iconId: sid, isItem: false)
            }
            List {
                StatusSection(title: "替换技", rows: overrideRows, columns: [.name, .spellId, .value])
                StatusSection(title: "技能列队（IsCurrentSpell）", rows: currentRows, columns: [.name, .spellId, .value])
                StatusSection(title: "技能可用（IsSpellUsable）", rows: usableRows, columns: [.name, .spellId, .value])
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))
        } else {
            LiveEmptyPlaceholder(title: "等待技能状态", symbol: "wand.and.stars")
        }
    }
}

// MARK: - 6. 已装备物品页

struct EquippedItemsLivePage: View {
    @Environment(AppModel.self) private var model

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let rows: [StatusRow] = state.valueOrder.compactMap { key in
                guard EquippedItemLayout.isField(key) else { return nil }
                let val = (state.values[key] ?? nil)?.displayText ?? "-"
                let itemId = key.hasSuffix("物品ID") ? ((state.values[key] ?? nil)?.int64Value ?? 0) : 0
                let extra = itemId > 0 ? (model.iconCatalog.itemName(itemId).map { "\($0) (\(itemId))" } ?? val) : val
                return StatusRow(id: key, category: "装备", unit: "", name: key, spellId: itemId > 0 ? String(itemId) : "", type: "", value: extra, iconId: itemId, isItem: true)
            }
            List {
                StatusSection(title: "已装备物品（19 槽位）", rows: rows, columns: [.name, .value])
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))
        } else {
            LiveEmptyPlaceholder(title: "等待已装备物品数据", symbol: "shield.lefthalf.filled")
        }
    }
}

// MARK: - 6.1 角色属性页

struct StatsLivePage: View {
    @Environment(AppModel.self) private var model

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let isForever = model.snapshot.runningVersion.isForever
            let rows: [StatusRow] = PlayerStatLayout.supportedStats(isForever: isForever).compactMap { def in
                let key = PlayerStatLayout.fieldKey(def.key)
                guard state.values.keys.contains(key) else { return nil }
                let value = state.values[key] ?? nil
                return StatusRow(
                    id: "stat:\(def.key)",
                    category: PlayerStatLayout.category,
                    unit: "",
                    name: def.label,
                    spellId: "",
                    type: "",
                    value: PlayerStatLayout.formatValue(def, value: value),
                    iconId: 0,
                    isItem: false
                )
            }
            if rows.isEmpty {
                ContentUnavailableView {
                    Label("无属性数据", systemImage: "chart.bar.doc.horizontal")
                } description: {
                    Text("请在「配置 → 属性」中启用需要监控的角色属性并保存。")
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    StatusSection(title: "角色属性", rows: rows, columns: [.name, .value])
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }
        } else {
            LiveEmptyPlaceholder(title: "等待角色属性数据", symbol: "chart.bar.doc.horizontal")
        }
    }
}

// MARK: - 6.2 图腾页

struct TotemsLivePage: View {
    @Environment(AppModel.self) private var model

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let rows: [StatusRow] = (1...TotemLayout.slotCount).compactMap { slot in
                let haveKey = TotemLayout.fieldKey(slot: slot, metric: TotemLayout.haveTotem)
                let spellKey = TotemLayout.fieldKey(slot: slot, metric: TotemLayout.spellId)
                let durKey = TotemLayout.fieldKey(slot: slot, metric: TotemLayout.duration)
                let hasHave = state.values.keys.contains(haveKey)
                let hasSpell = state.values.keys.contains(spellKey)
                let hasDur = state.values.keys.contains(durKey)
                guard hasHave || hasSpell || hasDur else { return nil }

                let haveText = hasHave ? ((state.values[haveKey] ?? nil)?.displayText ?? "-") : "-"
                let sidVal = hasSpell ? (state.values[spellKey] ?? nil) : nil
                let sid = sidVal?.int64Value ?? 0
                let spellText: String
                if !hasSpell {
                    spellText = "-"
                } else if sid > 0, let name = model.iconCatalog.spellName(sid) {
                    spellText = "\(name) (\(sid))"
                } else {
                    spellText = sidVal?.displayText ?? "-"
                }
                let durText = hasDur ? ((state.values[durKey] ?? nil)?.displayText ?? "-") : "-"

                return StatusRow(
                    id: "totem:\(slot)",
                    category: TotemLayout.category,
                    unit: "",
                    name: TotemLayout.slotLabel(slot),
                    spellId: sid > 0 ? String(sid) : "",
                    type: haveText,
                    value: "\(haveText) · \(spellText) · \(durText)",
                    iconId: sid,
                    isItem: false
                )
            }
            if rows.isEmpty {
                ContentUnavailableView {
                    Label("无图腾数据", systemImage: "flame")
                } description: {
                    Text("请在「配置 → 图腾」中启用需要监控的图腾槽位并保存。")
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    StatusSection(title: "图腾槽位（1–6）· 存在 / 法术 / 剩余时间", rows: rows, columns: [.name, .value])
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }
        } else {
            LiveEmptyPlaceholder(title: "等待图腾数据", symbol: "flame")
        }
    }
}

// MARK: - 7. 天赋页

struct TalentsLivePage: View {
    @Environment(AppModel.self) private var model

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let treeRows: [StatusRow] = state.traitTrees.sorted(by: { $0.key < $1.key }).map { tree, spent in
                StatusRow(id: "tree:\(tree)", category: "天赋系", unit: "", name: "第 \(tree) 系已投入点数", spellId: "", type: "", value: String(spent), iconId: 0, isItem: false)
            }
            let rankRows: [StatusRow] = state.traitRanks.sorted(by: { $0.key < $1.key }).map { sid, rank in
                let name = model.iconCatalog.spellName(sid) ?? "天赋 \(sid)"
                return StatusRow(id: "trait:\(sid)", category: "天赋等级", unit: "", name: name, spellId: String(sid), type: "", value: "\(rank) 点", iconId: sid, isItem: false)
            }
            let talentStateRows: [StatusRow] = state.valueOrder.compactMap { key in
                guard key == "英雄天赋" || key.hasPrefix("天赋.") || TraitsLayout.isField(key) else { return nil }
                return StatusRow(id: key, category: "天赋", unit: "", name: key, spellId: "", type: "", value: (state.values[key] ?? nil)?.displayText ?? "-", iconId: 0, isItem: false)
            }
            List {
                StatusSection(title: "天赋状态", rows: talentStateRows, columns: [.name, .value])
                if !treeRows.isEmpty {
                    StatusSection(title: "天赋树花费", rows: treeRows, columns: [.name, .value])
                }
                if !rankRows.isEmpty {
                    StatusSection(title: "已点天赋", rows: rankRows, columns: [.name, .spellId, .value])
                }
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))
        } else {
            LiveEmptyPlaceholder(title: "等待天赋状态", symbol: "star.circle")
        }
    }
}

// MARK: - 8. 动态单位与计算值页

struct DynamicUnitsLivePage: View {
    @Environment(AppModel.self) private var model

    @ViewBuilder
    var body: some View {
        if model.snapshot.state != nil {
            let rows: [StatusRow] = model.snapshot.dynamicValues.map {
                let category = String(localized: $0.kind == "单位" ? "动态单位" : "动态数值")
                return StatusRow(id: $0.id, category: category, unit: "", name: $0.name, spellId: "", type: $0.kind, value: $0.value, iconId: 0, isItem: false)
            }
            List {
                StatusSection(title: "模块派生计算结果", rows: rows, columns: [.category, .name, .value])
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))
        } else {
            LiveEmptyPlaceholder(title: "等待模块动态计算", symbol: "function")
        }
    }
}

// MARK: - 9. 队伍页

struct PartyPage: View {
    @Environment(AppModel.self) private var model

    struct Row: Identifiable {
        let id: Int
        let unit: String
        let health: String
        let role: String
        let className: String
        let assistable: String
        let extra: String
    }

    var body: some View {
        Table(rows) {
            TableColumn("单位", value: \.unit).width(min: 64, ideal: 76, max: 110)
            TableColumn("生命值", value: \.health).width(min: 110, ideal: 150, max: 200)
            TableColumn("职责", value: \.role).width(min: 52, ideal: 68, max: 96)
            TableColumn("职业", value: \.className).width(min: 56, ideal: 76, max: 110)
            TableColumn("可协助", value: \.assistable).width(min: 48, ideal: 56, max: 80)
            TableColumn("驱散 / 减益 / 光环", value: \.extra)
        }
    }

    private var rows: [Row] {
        guard let state = model.snapshot.state else {
            return [Row(id: 0, unit: String(localized: "队伍"), health: "-", role: "-", className: "-", assistable: "-", extra: String(localized: "无队伍数据"))]
        }
        let count = max(
            state.getInt("队伍人数"),
            state.group.keys.compactMap(Int.init).filter {
                (state.group[String($0)]?["职责"] ?? nil)?.intValue ?? 0 != 0
            }.max() ?? 0
        )
        guard count > 0 else {
            return [Row(id: 0, unit: String(localized: "队伍"), health: "-", role: "-", className: "-", assistable: "-", extra: String(localized: "无队伍数据"))]
        }
        return (1...min(count, GroupStateLayout.slotCount)).map { i in
            guard let member = state.group[String(i)] else {
                return Row(id: i, unit: "Unit \(i)", health: "-", role: "-", className: "-", assistable: "-", extra: "-")
            }
            let hpPct = (member["生命值"] ?? nil)?.displayText ?? "-"
            let hpCur = (member["当前生命值"] ?? nil)?.displayText
            let hpMax = (member["最大生命值"] ?? nil)?.displayText
            let healthText: String
            if let hpCur, let hpMax, hpMax != "0" {
                healthText = "\(hpPct)% (\(hpCur)/\(hpMax))"
            } else {
                healthText = hpPct == "-" ? "-" : "\(hpPct)%"
            }

            let roleVal = (member["职责"] ?? nil)?.intValue
            let roleText: String
            switch roleVal {
            case 1: roleText = "坦克"
            case 2: roleText = "治疗"
            case 3: roleText = "输出"
            case nil, 0: roleText = "-"
            default: roleText = String(roleVal!)
            }

            let classVal = (member["职业"] ?? nil)?.intValue
            let classText = (classVal.flatMap { $0 > 0 ? ClassNames.className($0) : nil }) ?? (classVal.map { $0 > 0 ? String($0) : "-" } ?? "-")

            let assistableText: String
            if let assistVal = member["可协助"] ?? nil {
                assistableText = (assistVal.boolValue ?? (assistVal.intValue.map { $0 != 0 } ?? false)) ? "是" : "否"
            } else {
                assistableText = "-"
            }

            var parts: [String] = []
            // 治疗预估 / 吸收（仅非 0 显示）
            for key in ["治疗预估", "治疗吸收"] {
                if let val = member[key] ?? nil, !val.isZero {
                    parts.append("\(key): \(val.displayText)")
                }
            }
            // 驱散
            for key in ["魔法", "诅咒", "疾病", "中毒", "流血"] {
                if let val = member[key] ?? nil, !val.isZero {
                    parts.append("\(key): \(val.displayText)")
                }
            }
            // 减益槽
            for key in member.keys.sorted() where key.hasPrefix("减益") || key.hasPrefix("playerDebuff") {
                if let val = member[key] ?? nil, !val.isZero {
                    parts.append("\(key): \(val.displayText)")
                }
            }
            // 光环：过滤掉所有多等级别名键与 .exists 键，每个光环只显示一个规范名称
            let aliasKeys = Set(state.groupFieldAliases.values.flatMap { $0 })
            var seenAuraNames = Set<String>()
            var auraEntries: [(label: String, value: String)] = []
            for key in member.keys.sorted() {
                guard !aliasKeys.contains(key),
                      let parsed = SpellFieldKey.parseAuraMember(key),
                      parsed.metric != SpellFieldKey.auraExists,
                      let val = member[key] ?? nil,
                      !val.isZero else { continue }
                let label: String
                if let configuredName = state.groupFieldNames[key], !configuredName.isEmpty {
                    label = configuredName
                } else {
                    let spellName = model.iconCatalog.spellName(parsed.spellId) ?? String(parsed.spellId)
                    label = parsed.metric == SpellFieldKey.auraApplications
                        ? "\(spellName) \(String(localized: "层数"))"
                        : spellName
                }
                if seenAuraNames.insert(label).inserted {
                    auraEntries.append((label, val.displayText))
                }
            }
            for entry in auraEntries {
                parts.append("\(entry.label): \(entry.value)")
            }

            return Row(
                id: i,
                unit: "Unit \(i)",
                health: healthText,
                role: roleText,
                className: classText,
                assistable: assistableText,
                extra: parts.isEmpty ? "-" : parts.joined(separator: "  ")
            )
        }
    }
}

// MARK: - 10. 姓名板页

struct NameplatesLivePage: View {
    @Environment(AppModel.self) private var model

    struct PlateRow: Identifiable {
        let id: Int
        let slot: String
        let hp: String
        let range: String
        let combat: String
        let ttd: String
        let extra: String
    }

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let rows: [PlateRow] = (1...NameplateStateLayout.slotCount).compactMap { slot in
                guard let p = state.nameplates[String(slot)], (p["存在"] ?? nil)?.boolValue == true else { return nil }
                let hp = (p["生命值"] ?? nil)?.displayText ?? "-"
                let range = (p["距离"] ?? nil)?.displayText ?? "-"
                let combat = (p["战斗"] ?? nil)?.boolValue == true ? "是" : "否"
                let ttd = (p["TTD"] ?? nil).map { "\($0.displayText)s" } ?? "-"
                let skip: Set<String> = ["存在", "生命值", "距离", "战斗", "TTD"]
                let extras = p.keys.sorted().filter { !skip.contains($0) }.compactMap { k -> String? in
                    guard let v = p[k] ?? nil, !v.isZero else { return nil }
                    if let parsed = SpellFieldKey.parseAuraMember(k) {
                        let sname = model.iconCatalog.spellName(parsed.spellId) ?? String(parsed.spellId)
                        return "\(sname): \(v.displayText)"
                    }
                    return "\(k): \(v.displayText)"
                }.joined(separator: "  ")
                return PlateRow(id: slot, slot: "#\(slot)", hp: "\(hp)%", range: "\(range)yd", combat: combat, ttd: ttd, extra: extras)
            }
            if rows.isEmpty {
                ContentUnavailableView("当前无激活敌对姓名板", systemImage: "rectangle.stack.person.crop")
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                Table(rows) {
                    TableColumn("槽位", value: \.slot).width(52)
                    TableColumn("血量", value: \.hp).width(64)
                    TableColumn("距离", value: \.range).width(64)
                    TableColumn("战斗", value: \.combat).width(48)
                    TableColumn("TTD", value: \.ttd).width(64)
                    TableColumn("目标 / 施法 / 仇恨 / 光环", value: \.extra)
                }
            }
        } else {
            LiveEmptyPlaceholder(title: "等待姓名板数据", symbol: "rectangle.stack.person.crop")
        }
    }
}

// MARK: - 11. 首领时间轴页

struct TimelineLivePage: View {
    @Environment(AppModel.self) private var model

    struct SlotRow: Identifiable {
        let id: Int
        let slot: String
        let spellId: Int64
        let name: String
        let remaining: String
    }

    @ViewBuilder
    var body: some View {
        if let state = model.snapshot.state {
            let rows: [SlotRow] = (1...EncounterTimelineStateLayout.slotCount).map { slot in
                let sid = state.getValue(EncounterTimelineStateLayout.spellIdField(slot: slot))?.int64Value ?? 0
                let rem = state.getValue(EncounterTimelineStateLayout.remainingField(slot: slot))?.displayText ?? "-"
                let name = sid > 0 ? (model.iconCatalog.spellName(sid) ?? "未知技能 (\(sid))") : "-"
                return SlotRow(id: slot, slot: "时间轴 \(slot)", spellId: sid, name: name, remaining: sid > 0 ? "\(rem)s" : "-")
            }
            Table(rows) {
                TableColumn("槽位", value: \.slot).width(80)
                TableColumn("技能") { row in
                    HStack(spacing: 6) {
                        if row.spellId > 0 { SpellIconView(spellId: row.spellId) }
                        Text(row.name)
                    }
                }
                TableColumn("法术 ID") { row in Text(row.spellId > 0 ? String(row.spellId) : "-").monospacedDigit() }.width(96)
                TableColumn("剩余时间", value: \.remaining).width(96)
            }
        } else {
            LiveEmptyPlaceholder(title: "等待首领时间轴", symbol: "clock.arrow.trianglehead.counterclockwise.rotate.90")
        }
    }
}

// MARK: - 12. 逻辑页

struct LogicPage: View {
    @Environment(AppModel.self) private var model

    struct Row: Identifiable { let id: String; let value: String }

    var body: some View {
        let info = model.snapshot.unitInfo
        let priority = ["当前模块", "所属逻辑", "调用路径", "规则编号", "规则注释", "动作技能", "动作单位", "动作按键", "延迟命中剩余", "命中条件", "发送失败", "条件错误", "调用错误"]
        let sortedKeys = info.keys.sorted { a, b in
            let ia = priority.firstIndex(of: a) ?? Int.max
            let ib = priority.firstIndex(of: b) ?? Int.max
            return ia != ib ? ia < ib : a < b
        }
        let rows = sortedKeys.map { Row(id: $0, value: info[$0]?.displayText ?? "-") }
        Table(rows.isEmpty ? [Row(id: String(localized: "逻辑信息"), value: String(localized: "无推荐目标"))] : rows) {
            TableColumn("名称") { Text(localizedReferenceText($0.id)) }.width(min: 110, ideal: 160, max: 220)
            TableColumn("值") { Text($0.value).textSelection(.enabled) }
        }
    }
}

// MARK: - 13. 日志页

struct LogPage: View {
    @Environment(AppModel.self) private var model
    @State private var autoScroll = true

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                Toggle("自动滚动到底部", isOn: $autoScroll)
                Spacer()
                StatusPill(String(localized: "\(model.logEntries.count) 条"), tone: .neutral)
                Button("复制全部") {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(model.logText, forType: .string)
                }
                Button("打开日志目录") { model.revealInFinder(model.paths.logDirectory) }
                Button("清空", role: .destructive) { model.clearLog() }
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 9)
            .background(.bar)
            Divider()

            ScrollViewReader { proxy in
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 3) {
                        ForEach(model.logEntries) { entry in
                            Text(entry.formatted)
                                .font(.system(.caption, design: .monospaced))
                                .textSelection(.enabled)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .id(entry.id)
                        }
                    }
                    .padding(14)
                }
                .background(Color(nsColor: .textBackgroundColor))
                .onChange(of: model.logEntries.last?.id) { _, lastId in
                    if autoScroll, let lastId { proxy.scrollTo(lastId, anchor: .bottom) }
                }
            }
        }
    }
}
