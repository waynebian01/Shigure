import SwiftUI
import ShigureCore

// MARK: - 1. 列表（模块数字数组）

struct NumberArraysTab: View {
    @Bindable var store: ModuleEditorStore

    var body: some View {
        VStack(spacing: 0) {
            if store.draft.numberArrays.isEmpty {
                ContentUnavailableView("暂无模块列表", systemImage: "list.number", description: Text("可在条件中使用「字段 in 列表名」或「敌人数量/队友数量」筛选"))
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                VStack(spacing: 0) {
                    TableColumnHeaderBar(horizontalPadding: 16) {
                        HStack(spacing: 10) {
                            Text("列表名称").frame(width: 150, alignment: .leading)
                            Text("类型").frame(width: 96, alignment: .leading)
                            Text("数字 ID（逗号或空格分隔）").frame(minWidth: 140, maxWidth: .infinity, alignment: .leading)
                            Text("数量").frame(width: 48, alignment: .trailing)
                            Text("").frame(width: 24)
                        }
                    }
                    Divider()
                    List {
                        ForEach(Array(store.draft.numberArrays.enumerated()), id: \.element.id) { index, arr in
                            HStack(spacing: 10) {
                                TextField("列表名称", text: Binding(
                                    get: { arr.name },
                                    set: { store.draft.numberArrays[index].name = $0; store.invalidateValidation() }
                                ))
                                .textFieldStyle(.roundedBorder).frame(width: 150)

                                FixedPopUpPicker(
                                    options: ModuleNumberArrayKind.allCases.map { PopUpOption($0, $0.displayName) },
                                    selection: Binding(
                                        get: { arr.kind },
                                        set: { store.draft.numberArrays[index].kind = $0 }
                                    )
                                )
                                .frame(width: 96)

                                TextField("数字 ID（逗号或空格分隔）", text: Binding(
                                    get: { arr.numbers.map(String.init).joined(separator: ", ") },
                                    set: { text in
                                        let parsed = text.split(whereSeparator: { $0 == "," || $0 == " " || $0 == "，" || $0 == "\n" })
                                            .compactMap { Int64($0.trimmingCharacters(in: .whitespaces)) }
                                        store.draft.numberArrays[index].numbers = parsed
                                    }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(minWidth: 140, maxWidth: .infinity)

                                Text("\(arr.numbers.count) 项")
                                    .font(.caption.monospacedDigit())
                                    .foregroundStyle(.secondary)
                                    .frame(width: 48, alignment: .trailing)

                                Button(role: .destructive) {
                                    store.draft.numberArrays.remove(at: index)
                                    store.invalidateValidation()
                                } label: { Image(systemName: "trash") }
                                .buttonStyle(.borderless)
                                .frame(width: 24)
                            }
                            .padding(.vertical, 2)
                        }
                    }
                    .listStyle(.inset(alternatesRowBackgrounds: true))
                }
            }
            Divider()
            HStack {
                Button {
                    store.draft.numberArrays.append(ModuleNumberArray(name: "列表\(store.draft.numberArrays.count + 1)"))
                    store.invalidateValidation()
                } label: { Label("添加列表", systemImage: "plus") }
                Spacer()
                Text("支持技能 ID、首领编号、地下城/团本 ID 或任意整数集合").font(.caption).foregroundStyle(.secondary)
            }
            .padding(8)
        }
    }
}

// MARK: - 2. 动态数值（动态单位 / 队友数量 / 敌人数量 / 平均血量）

enum UnitEditorTarget: Identifiable {
    case unit(ModuleUnit)
    case count(ModuleCountField)
    case enemyCount(ModuleEnemyCountField)
    case averageHealth(ModuleAverageHealthField)

    var id: UUID {
        switch self {
        case .unit(let u): return u.id
        case .count(let c): return c.id
        case .enemyCount(let e): return e.id
        case .averageHealth(let a): return a.id
        }
    }
}

struct UnitsTab: View {
    @Bindable var store: ModuleEditorStore
    @State private var editing: UnitEditorTarget?

    var body: some View {
        VStack(spacing: 0) {
            if store.draft.units.isEmpty && store.draft.counts.isEmpty && store.draft.enemyCounts.isEmpty && store.draft.averageHealthFields.isEmpty {
                ContentUnavailableView("暂无动态单位 / 数量 / 平均血量", systemImage: "person.crop.circle.badge.questionmark", description: Text("点击下方按钮创建"))
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    if !store.draft.units.isEmpty {
                        Section("动态队友单位（可作施法目标）") {
                            ForEach(store.draft.units) { unit in
                                row(
                                    name: unit.valueName.isNilOrBlank ? unit.name : "\(unit.name) / \(unit.valueName!)",
                                    badge: "队友单位",
                                    color: .accentColor,
                                    summary: UnitSelector.describe(unit),
                                    onEdit: { editing = .unit(unit) },
                                    onDelete: { store.deleteUnit(unit) }
                                )
                                .contextMenu {
                                    Button("编辑") { editing = .unit(unit) }
                                    Button("删除", role: .destructive) { store.deleteUnit(unit) }
                                }
                                .onTapGesture(count: 2) { editing = .unit(unit) }
                            }
                        }
                    }
                    if !store.draft.counts.isEmpty {
                        Section("队友数量") {
                            ForEach(store.draft.counts) { count in
                                row(
                                    name: count.name,
                                    badge: "队友数",
                                    color: .green,
                                    summary: UnitSelector.describe(count),
                                    onEdit: { editing = .count(count) },
                                    onDelete: { store.deleteCount(count) }
                                )
                                .contextMenu {
                                    Button("编辑") { editing = .count(count) }
                                    Button("删除", role: .destructive) { store.deleteCount(count) }
                                }
                                .onTapGesture(count: 2) { editing = .count(count) }
                            }
                        }
                    }
                    if !store.draft.enemyCounts.isEmpty {
                        Section("敌人数量（姓名板）") {
                            ForEach(store.draft.enemyCounts) { ec in
                                row(
                                    name: ec.name,
                                    badge: "敌人数",
                                    color: .red,
                                    summary: UnitSelector.describe(ec),
                                    onEdit: { editing = .enemyCount(ec) },
                                    onDelete: { store.deleteEnemyCount(ec) }
                                )
                                .contextMenu {
                                    Button("编辑") { editing = .enemyCount(ec) }
                                    Button("删除", role: .destructive) { store.deleteEnemyCount(ec) }
                                }
                                .onTapGesture(count: 2) { editing = .enemyCount(ec) }
                            }
                        }
                    }
                    if !store.draft.averageHealthFields.isEmpty {
                        Section("平均血量") {
                            ForEach(store.draft.averageHealthFields) { avg in
                                row(
                                    name: avg.name,
                                    badge: avg.target == .allies ? "队友均血" : "敌人均血",
                                    color: .orange,
                                    summary: UnitSelector.describe(avg),
                                    onEdit: { editing = .averageHealth(avg) },
                                    onDelete: { store.deleteAverageHealth(avg) }
                                )
                                .contextMenu {
                                    Button("编辑") { editing = .averageHealth(avg) }
                                    Button("删除", role: .destructive) { store.deleteAverageHealth(avg) }
                                }
                                .onTapGesture(count: 2) { editing = .averageHealth(avg) }
                            }
                        }
                    }
                }
                .listStyle(.inset)
            }
            Divider()
            FlowLayout(horizontalSpacing: 8, verticalSpacing: 6) {
                Button { editing = .unit(ModuleUnit()) } label: { Label("动态队友", systemImage: "plus") }
                Button { editing = .count(ModuleCountField()) } label: { Label("队友数量", systemImage: "plus") }
                Button { editing = .enemyCount(ModuleEnemyCountField()) } label: { Label("敌人数量", systemImage: "plus") }
                Button { editing = .averageHealth(ModuleAverageHealthField()) } label: { Label("平均血量", systemImage: "plus") }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
        }
        .sheet(item: $editing) { target in
            UnitEditorSheet(store: store, target: target)
        }
    }

    private func row(
        name: String,
        badge: String,
        color: Color,
        summary: String,
        onEdit: @escaping () -> Void,
        onDelete: @escaping () -> Void
    ) -> some View {
        HStack(spacing: 10) {
            Text(name).fontWeight(.medium).frame(width: 150, alignment: .leading).lineLimit(1)
            Text(badge).font(.caption.weight(.medium))
                .padding(.horizontal, 7).padding(.vertical, 2)
                .background(color.opacity(0.14), in: Capsule())
                .foregroundStyle(color)
                .fixedSize()
            Text(summary).font(.callout).foregroundStyle(.secondary).lineLimit(2)
                .frame(maxWidth: .infinity, alignment: .leading)
            HStack(spacing: 6) {
                Button(action: onEdit) { Image(systemName: "pencil") }
                    .buttonStyle(.borderless).help("编辑")
                Button(role: .destructive, action: onDelete) { Image(systemName: "trash") }
                    .buttonStyle(.borderless).help("删除")
            }
        }
        .padding(.vertical, 2)
        .contentShape(Rectangle())
    }
}

// MARK: - 3. 初次调整 / 公式 / 自定义 / 最终调整

enum AdjustmentTabMode {
    case pre      // 初次调整（在动态单位之前）
    case formula  // 公式（DAG 自动排序）
    case custom   // 自定义字段（布尔 / 数值，DAG 排序）
    case post     // 最终调整（在所有派生计算之后）

    var title: String {
        switch self {
        case .pre: return "初次调整（动态单位计算前执行）"
        case .formula: return "公式（按依赖拓扑序自动计算，支持 $field[...] 与基础数学函数）"
        case .custom: return "自定义字段（创建模块内布尔开关或数值变量）"
        case .post: return "最终调整（全部动态单位与公式计算后执行，支持动态队友目标）"
        }
    }

    func matches(_ a: ModuleValueAdjustment) -> Bool {
        switch self {
        case .pre: return a.isPreAdjustment
        case .formula: return a.isFormula
        case .custom: return a.isCustom && a.formula.isBlank
        case .post: return a.isPostOnly
        }
    }
}

struct ValueAdjustmentsTab: View {
    @Environment(AppModel.self) private var model
    @Bindable var store: ModuleEditorStore
    let mode: AdjustmentTabMode

    @State private var conditionAdjustmentId: UUID?
    @State private var formulaAdjustmentId: UUID?

    private var filteredIndices: [Int] {
        store.draft.valueAdjustments.indices.filter { mode.matches(store.draft.valueAdjustments[$0]) }
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Text(mode.title).font(.caption).foregroundStyle(.secondary)
                Spacer()
            }
            .padding(.horizontal, 12).padding(.vertical, 6)
            Divider()
            if filteredIndices.isEmpty {
                ContentUnavailableView("暂无条目", systemImage: "slider.horizontal.3", description: Text("点击下方「添加」创建"))
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(filteredIndices, id: \.self) { index in
                        let adj = store.draft.valueAdjustments[index]
                        switch mode {
                        case .formula: formulaRow(index: index, adjustment: adj)
                        case .custom: customRow(index: index, adjustment: adj)
                        case .pre, .post: adjustRow(index: index, adjustment: adj)
                        }
                    }
                }
                .listStyle(.inset)
            }
            Divider()
            HStack {
                Button { addEntry() } label: { Label("添加", systemImage: "plus") }
                Spacer()
            }
            .padding(8)
        }
        .sheet(item: Binding(get: { conditionAdjustmentId.map { UUIDSheetTarget(id: $0) } }, set: { conditionAdjustmentId = $0?.id })) { target in
            if let index = store.draft.valueAdjustments.firstIndex(where: { $0.id == target.id }) {
                ConditionEditorSheet(
                    context: ConditionEditorContext(store: store, allowRuleSettings: false, currentRuleId: nil),
                    initial: ConditionEditorInitial(condition: store.draft.valueAdjustments[index].condition)
                ) { result in
                    store.draft.valueAdjustments[index].condition = result.condition
                    store.invalidateValidation()
                }
            }
        }
        .sheet(item: Binding(get: { formulaAdjustmentId.map { UUIDSheetTarget(id: $0) } }, set: { formulaAdjustmentId = $0?.id })) { target in
            if let index = store.draft.valueAdjustments.firstIndex(where: { $0.id == target.id }) {
                let current = store.draft.valueAdjustments[index]
                TextEditorSheet(
                    title: "编辑公式",
                    text: current.field.isEmpty ? current.formula : "\(current.field) = \(FormulaEvaluator.normalizeExpression(current.formula))",
                    confirmTitle: "确定",
                    monospaced: true,
                    hint: "可写成「名称 = 表达式」；支持 + - * / 括号、$field[字段名]、int/round/floor/ceil/min/max"
                ) { text in
                    if let split = FormulaEvaluator.splitAssignment(text) {
                        store.draft.valueAdjustments[index].field = split.field
                        store.draft.valueAdjustments[index].formula = split.formula
                    } else {
                        store.draft.valueAdjustments[index].formula = FormulaEvaluator.normalizeExpression(text)
                    }
                    store.invalidateValidation()
                }
            }
        }
    }

    private func addEntry() {
        switch mode {
        case .pre:
            store.draft.valueAdjustments.append(ModuleValueAdjustment(field: "生命值", operation: "+", value: "0", isPostAdjustment: false))
        case .post:
            store.draft.valueAdjustments.append(ModuleValueAdjustment(field: "生命值", operation: "+", value: "0", isPostAdjustment: true))
        case .custom:
            store.draft.valueAdjustments.append(ModuleValueAdjustment(field: "自定义\(filteredIndices.count + 1)", operation: "=", value: ModuleValueAdjustment.conditionBooleanValue, isCustom: true, isCustomNumeric: false))
        case .formula:
            let item = ModuleValueAdjustment(field: "公式\(filteredIndices.count + 1)", formula: "0")
            store.draft.valueAdjustments.append(item)
            formulaAdjustmentId = item.id
        }
        store.invalidateValidation()
    }

    private func adjustRow(index: Int, adjustment: ModuleValueAdjustment) -> some View {
        let fields = store.support.adjustmentFields(module: store.draft, includeDerived: mode == .post)
        let teammateOpts = teammateTargetOptions()
        return HStack(spacing: 8) {
            Toggle("", isOn: Binding(get: { adjustment.enabled }, set: { store.draft.valueAdjustments[index].enabled = $0 })).labelsHidden()
            FixedPopUpPicker(
                options: [PopUpOption("", String(localized: "全局字段"))] + teammateOpts,
                selection: Binding(
                    get: { adjustment.teammateTarget?.selectionValue ?? "" },
                    set: {
                        store.draft.valueAdjustments[index].teammateTarget = ModuleTeammateTarget.parseSelectionValue($0)
                        store.invalidateValidation()
                    }
                )
            )
            .frame(width: 112)
            FixedPopUpPicker(
                options: fieldOptions(current: adjustment.field, fields: adjustment.teammateTarget != nil ? store.support.catalog.groupFields(classId: store.draft.match.classId, specId: store.draft.match.specId) : fields),
                selection: Binding(get: { adjustment.field }, set: { store.draft.valueAdjustments[index].field = $0; store.invalidateValidation() })
            )
            .frame(width: 156)
            FixedPopUpPicker(
                options: [PopUpOption("+", "+"), PopUpOption("-", "-"), PopUpOption("=", "=")],
                selection: Binding(get: { adjustment.operation }, set: { store.draft.valueAdjustments[index].operation = $0 })
            )
            .frame(width: 52)
            TextField("值", text: Binding(get: { adjustment.value }, set: { store.draft.valueAdjustments[index].value = $0 }))
                .textFieldStyle(.roundedBorder).frame(width: 64)
            Button { conditionAdjustmentId = adjustment.id } label: {
                Text(adjustment.condition.isBlank ? String(localized: "始终") : store.support.humanizeCondition(adjustment.condition, module: store.draft))
                    .lineLimit(2)
                    .padding(.horizontal, 6).padding(.vertical, 3)
                    .frame(minWidth: 80, maxWidth: .infinity, alignment: .leading)
                    .background(Color.secondary.opacity(0.08), in: RoundedRectangle(cornerRadius: 5, style: .continuous))
            }
            .buttonStyle(.plain)
            Button(role: .destructive) {
                store.draft.valueAdjustments.remove(at: index)
                store.invalidateValidation()
            } label: { Image(systemName: "trash") }
            .buttonStyle(.borderless)
        }
    }

    private func customRow(index: Int, adjustment: ModuleValueAdjustment) -> some View {
        HStack(spacing: 8) {
            Toggle("", isOn: Binding(get: { adjustment.enabled }, set: { store.draft.valueAdjustments[index].enabled = $0 })).labelsHidden()
            TextField("变量名", text: Binding(get: { adjustment.field }, set: { store.draft.valueAdjustments[index].field = $0; store.invalidateValidation() }))
                .textFieldStyle(.roundedBorder).frame(width: 160)
            FixedPopUpPicker(
                options: [PopUpOption(false, String(localized: "布尔开关")), PopUpOption(true, String(localized: "数值"))],
                selection: Binding(
                    get: { adjustment.isCustomNumeric },
                    set: {
                        store.draft.valueAdjustments[index].isCustomNumeric = $0
                        if !$0 { store.draft.valueAdjustments[index].value = ModuleValueAdjustment.conditionBooleanValue }
                        else if store.draft.valueAdjustments[index].value == ModuleValueAdjustment.conditionBooleanValue { store.draft.valueAdjustments[index].value = "1" }
                        store.invalidateValidation()
                    }
                )
            )
            .frame(width: 100)
            if adjustment.isCustomNumeric {
                TextField("数值", text: Binding(get: { adjustment.value }, set: { store.draft.valueAdjustments[index].value = $0 }))
                    .textFieldStyle(.roundedBorder).frame(width: 72)
            } else {
                Text("条件成立=是").font(.caption).foregroundStyle(.secondary).frame(width: 72)
            }
            Button { conditionAdjustmentId = adjustment.id } label: {
                Text(adjustment.condition.isBlank ? String(localized: "始终") : store.support.humanizeCondition(adjustment.condition, module: store.draft))
                    .lineLimit(2).frame(maxWidth: .infinity, alignment: .leading)
            }
            .buttonStyle(.plain)
            Button(role: .destructive) {
                store.draft.valueAdjustments.remove(at: index)
                store.invalidateValidation()
            } label: { Image(systemName: "trash") }
            .buttonStyle(.borderless)
        }
    }

    private func formulaRow(index: Int, adjustment: ModuleValueAdjustment) -> some View {
        HStack(spacing: 10) {
            Toggle("", isOn: Binding(get: { adjustment.enabled }, set: { store.draft.valueAdjustments[index].enabled = $0 })).labelsHidden()
            TextField("数值名称", text: Binding(get: { adjustment.field }, set: { store.draft.valueAdjustments[index].field = $0; store.invalidateValidation() }))
                .textFieldStyle(.roundedBorder).frame(width: 180)
            Button { formulaAdjustmentId = adjustment.id } label: {
                Text(adjustment.formula.isBlank ? String(localized: "点击编辑公式") : adjustment.formula)
                    .font(.system(.body, design: .monospaced)).lineLimit(2)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            .buttonStyle(.plain)
            Button(role: .destructive) {
                store.draft.valueAdjustments.remove(at: index)
                store.invalidateValidation()
            } label: { Image(systemName: "trash") }
            .buttonStyle(.borderless)
        }
    }

    private func fieldOptions(current: String, fields: [ConditionField]) -> [PopUpOption<String>] {
        var opts = [PopUpOption("", "")] + fields.map { PopUpOption($0.name, $0.displayName) }
        if !current.isEmpty && !fields.contains(where: { $0.name == current }) {
            opts.append(PopUpOption(current, current))
        }
        return opts
    }

    private func teammateTargetOptions() -> [PopUpOption<String>] {
        var opts: [PopUpOption<String>] = [
            PopUpOption("state:施法目标", String(localized: "队友: 施法目标")),
            PopUpOption("state:队伍类型", String(localized: "队友: 队伍类型"))
        ]
        for u in store.draft.units where !u.name.isBlank {
            opts.append(PopUpOption("unit:\(u.name)", String(localized: "动态队友: \(u.name)")))
        }
        for slot in 1...10 {
            opts.append(PopUpOption("slot:\(slot)", String(localized: "队友槽位 \(slot)")))
        }
        return opts
    }
}

struct UUIDSheetTarget: Identifiable { let id: UUID }
