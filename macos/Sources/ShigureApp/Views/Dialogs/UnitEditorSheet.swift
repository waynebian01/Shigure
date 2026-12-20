import SwiftUI
import ShigureCore

/// 统一动态筛选编辑器：支持 动态队友单位 / 队友数量 / 敌人数量 / 平均血量，共享多条件组 FilterGroups UI。
struct UnitEditorSheet: View {
    @Environment(\.dismiss) private var dismiss
    @Bindable var store: ModuleEditorStore
    let target: UnitEditorTarget

    enum Kind: String, CaseIterable {
        case unit = "动态队友单位"
        case count = "队友数量"
        case enemyCount = "敌人数量"
        case averageHealth = "平均血量"
    }

    @State private var kind: Kind = .unit
    @State private var name = ""
    @State private var valueName = ""
    @State private var targetField: UnitTargetFieldKind = .health
    @State private var selectionMode: UnitSelectionMode = .lowest
    @State private var targetAuraSpellId: Int64 = 0
    @State private var avgTarget: AverageHealthTargetKind = .allies
    @State private var filterGroups: [ModuleCountConditionGroup] = []
    @State private var error: String?

    private var isEnemyScope: Bool {
        kind == .enemyCount || (kind == .averageHealth && avgTarget == .enemies)
    }

    private var availableFilterFields: [CountConditionFieldKind] {
        isEnemyScope ? CountConditionFieldKind.enemyFields : CountConditionFieldKind.allyFields
    }

    private var auraFields: [ConditionField] {
        if isEnemyScope {
            return store.support.catalog.nameplateAuraFields(classId: store.draft.match.classId, specId: store.draft.match.specId)
        }
        return store.support.catalog.groupAuraFields(classId: store.draft.match.classId, specId: store.draft.match.specId)
    }

    private var stateFields: [String] { store.support.thresholdFields(module: store.draft) }
    private var numberArrays: [ModuleNumberArray] { store.draft.numberArrays }

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Text("编辑\(kind.rawValue)").font(.title3.bold())
                Spacer()
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
            .background(.bar)
            Divider()
            Form {
                Section("基础设置") {
                    TextField("名称", text: $name).textFieldStyle(.roundedBorder)
                    if kind == .unit {
                        TextField("值名称（可选，如 最低血量）", text: $valueName).textFieldStyle(.roundedBorder)
                        LabeledContent("排序目标字段") {
                            FixedPopUpPicker(
                                options: UnitTargetFieldKind.allCases.map { PopUpOption($0, $0.displayName) },
                                selection: $targetField
                            )
                            .frame(width: 200)
                        }
                        LabeledContent("选取方式") {
                            FixedPopUpPicker(
                                options: selectionModesForTargetField.map { PopUpOption($0, $0.displayName) },
                                selection: $selectionMode
                            )
                            .frame(width: 200)
                        }
                        if targetField == .aura {
                            LabeledContent("目标光环") {
                                FixedPopUpPicker(
                                    options: [PopUpOption(Int64(0), String(localized: "选择光环"))] + auraFields.compactMap { f in
                                        f.spellId.map { PopUpOption($0, f.displayName) }
                                    },
                                    selection: $targetAuraSpellId
                                )
                                .frame(width: 240)
                            }
                        }
                    } else if kind == .averageHealth {
                        LabeledContent("统计对象") {
                            Picker("", selection: $avgTarget) {
                                ForEach(AverageHealthTargetKind.allCases, id: \.self) { t in
                                    Text(t.displayName).tag(t)
                                }
                            }
                            .pickerStyle(.segmented).labelsHidden().frame(width: 180)
                        }
                    }
                }

                Section {
                    if filterGroups.isEmpty {
                        Text("无筛选条件组（包含所有有效\(isEnemyScope ? "敌人" : "队友")）")
                            .font(.caption).foregroundStyle(.secondary)
                    } else {
                        ForEach(Array(filterGroups.enumerated()), id: \.element.id) { gIdx, group in
                            filterGroupView(groupIndex: gIdx, group: group)
                        }
                    }
                    Button {
                        filterGroups.append(ModuleCountConditionGroup(mode: .all, conditions: [
                            ModuleCountCondition(field: availableFilterFields.first ?? .health, comparison: .lessThan, value: 80)
                        ]))
                    } label: { Label("添加筛选条件组（组间为「且」）", systemImage: "plus") }
                } header: {
                    Text("筛选条件组")
                }

                Section("预览") {
                    Text(previewText).font(.callout).foregroundStyle(.secondary)
                }
            }
            .formStyle(.grouped)
            Divider()
            HStack {
                if let error { Text(error).font(.caption).foregroundStyle(.red) }
                Spacer()
                Button("取消") { dismiss() }.keyboardShortcut(.cancelAction)
                Button("确定") { confirm() }.keyboardShortcut(.defaultAction).buttonStyle(.borderedProminent)
            }
            .padding(12)
        }
        .frame(minWidth: 820, idealWidth: 880, minHeight: 580)
        .onAppear(perform: seed)
    }

    private var selectionModesForTargetField: [UnitSelectionMode] {
        switch targetField {
        case .health, .healingAbsorb: return [.lowest, .highest]
        case .role: return [.ascending, .descending]
        case .aura: return [.longest, .shortest, .ascending, .descending]
        case .dispelMagic, .dispelCurse, .dispelDisease, .dispelPoison, .dispelBleed: return [.longest, .shortest]
        }
    }

    private func filterGroupView(groupIndex gIdx: Int, group: ModuleCountConditionGroup) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Text("条件组 \(gIdx + 1)").font(.caption.bold())
                FixedPopUpPicker(
                    options: CountConditionGroupMode.allCases.map { PopUpOption($0, $0.displayName) },
                    selection: Binding(
                        get: { filterGroups[gIdx].mode },
                        set: { filterGroups[gIdx].mode = $0 }
                    )
                )
                .frame(width: 110)
                Button {
                    filterGroups[gIdx].conditions.append(ModuleCountCondition(field: availableFilterFields.first ?? .health, comparison: .lessThan, value: 80))
                } label: { Label("添加条件", systemImage: "plus") }
                .controlSize(.small)
                Spacer()
                Button(role: .destructive) { filterGroups.remove(at: gIdx) } label: { Image(systemName: "trash") }
                    .buttonStyle(.borderless)
            }
            ForEach(Array(group.conditions.enumerated()), id: \.element.id) { cIdx, cond in
                conditionRow(groupIndex: gIdx, condIndex: cIdx, cond: cond)
            }
        }
        .padding(8)
        .background(Color.secondary.opacity(0.06), in: RoundedRectangle(cornerRadius: 6))
    }

    private func conditionRow(groupIndex gIdx: Int, condIndex cIdx: Int, cond: ModuleCountCondition) -> some View {
        HStack(spacing: 6) {
            Toggle("", isOn: Binding(
                get: { filterGroups[gIdx].conditions[cIdx].enabled },
                set: { filterGroups[gIdx].conditions[cIdx].enabled = $0 }
            ))
            .labelsHidden()

            FixedPopUpPicker(
                options: availableFilterFields.map { PopUpOption($0, $0.displayName) },
                selection: Binding(
                    get: { filterGroups[gIdx].conditions[cIdx].field },
                    set: { filterGroups[gIdx].conditions[cIdx].field = $0 }
                )
            )
            .frame(width: 110)

            if cond.field == .aura {
                FixedPopUpPicker(
                    options: [PopUpOption(Int64(0), String(localized: "光环"))] + auraFields.compactMap { f in
                        f.spellId.map { PopUpOption($0, f.displayName) }
                    },
                    selection: Binding(
                        get: { filterGroups[gIdx].conditions[cIdx].auraSpellId ?? 0 },
                        set: { filterGroups[gIdx].conditions[cIdx].auraSpellId = $0 > 0 ? $0 : nil }
                    )
                )
                .frame(width: 150)
            }

            FixedPopUpPicker(
                options: CountConditionComparisonKind.allCases.map { PopUpOption($0, $0.symbol) },
                selection: Binding(
                    get: { filterGroups[gIdx].conditions[cIdx].comparison },
                    set: { filterGroups[gIdx].conditions[cIdx].comparison = $0 }
                )
            )
            .frame(width: 68)

            FixedPopUpPicker(
                options: [
                    PopUpOption(CountConditionValueKind.constant, String(localized: "常量")),
                    PopUpOption(CountConditionValueKind.stateField, String(localized: "状态字段")),
                    PopUpOption(CountConditionValueKind.numberArray, String(localized: "列表"))
                ],
                selection: Binding(
                    get: { filterGroups[gIdx].conditions[cIdx].valueKind },
                    set: { filterGroups[gIdx].conditions[cIdx].valueKind = $0 }
                )
            )
            .frame(width: 84)

            switch cond.valueKind {
            case .constant:
                TextField("数值", value: Binding(
                    get: { filterGroups[gIdx].conditions[cIdx].value },
                    set: { filterGroups[gIdx].conditions[cIdx].value = $0 }
                ), format: .number)
                .textFieldStyle(.roundedBorder)
                .frame(width: 80)
            case .stateField:
                FixedPopUpPicker(
                    options: [PopUpOption("", "")] + stateFields.map { PopUpOption($0, $0) },
                    selection: Binding(
                        get: { filterGroups[gIdx].conditions[cIdx].valueField ?? "" },
                        set: { filterGroups[gIdx].conditions[cIdx].valueField = $0.isEmpty ? nil : $0 }
                    )
                )
                .frame(minWidth: 120, maxWidth: .infinity)
            case .numberArray:
                FixedPopUpPicker(
                    options: [PopUpOption("", "")] + numberArrays.map { PopUpOption($0.name, $0.name) },
                    selection: Binding(
                        get: { filterGroups[gIdx].conditions[cIdx].valueField ?? "" },
                        set: { filterGroups[gIdx].conditions[cIdx].valueField = $0.isEmpty ? nil : $0 }
                    )
                )
                .frame(minWidth: 120, maxWidth: .infinity)
            }

            Button(role: .destructive) {
                filterGroups[gIdx].conditions.remove(at: cIdx)
            } label: { Image(systemName: "xmark.circle") }
            .buttonStyle(.borderless)
        }
    }

    private var previewText: String {
        switch kind {
        case .unit:
            return UnitSelector.describe(buildUnit())
        case .count:
            return UnitSelector.describe(buildCount())
        case .enemyCount:
            return UnitSelector.describe(buildEnemyCount())
        case .averageHealth:
            return UnitSelector.describe(buildAverageHealth())
        }
    }

    private func seed() {
        switch target {
        case .unit(let u):
            kind = .unit; name = u.name; valueName = u.valueName ?? ""
            targetField = u.targetField; selectionMode = u.selectionMode
            targetAuraSpellId = u.targetAuraSpellId ?? 0; filterGroups = u.filterGroups
        case .count(let c):
            kind = .count; name = c.name; filterGroups = c.filterGroups
        case .enemyCount(let e):
            kind = .enemyCount; name = e.name; filterGroups = e.filterGroups
        case .averageHealth(let a):
            kind = .averageHealth; name = a.name; avgTarget = a.target; filterGroups = a.filterGroups
        }
    }

    private func buildUnit() -> ModuleUnit {
        var u: ModuleUnit
        if case .unit(let orig) = target { u = orig } else { u = ModuleUnit() }
        u.name = name.trimmed()
        u.valueName = valueName.trimmed().isEmpty ? nil : valueName.trimmed()
        u.targetField = targetField
        u.selectionMode = selectionMode
        u.targetAuraSpellId = targetField == .aura && targetAuraSpellId > 0 ? targetAuraSpellId : nil
        u.filterGroups = filterGroups
        return u
    }

    private func buildCount() -> ModuleCountField {
        var c: ModuleCountField
        if case .count(let orig) = target { c = orig } else { c = ModuleCountField() }
        c.name = name.trimmed()
        c.filterGroups = filterGroups
        return c
    }

    private func buildEnemyCount() -> ModuleEnemyCountField {
        var e: ModuleEnemyCountField
        if case .enemyCount(let orig) = target { e = orig } else { e = ModuleEnemyCountField() }
        e.name = name.trimmed()
        e.filterGroups = filterGroups
        return e
    }

    private func buildAverageHealth() -> ModuleAverageHealthField {
        var a: ModuleAverageHealthField
        if case .averageHealth(let orig) = target { a = orig } else { a = ModuleAverageHealthField() }
        a.name = name.trimmed()
        a.target = avgTarget
        a.filterGroups = filterGroups
        return a
    }

    private func confirm() {
        let ownNames: [String?]
        switch target {
        case .unit(let u): ownNames = [u.name, u.valueName]
        case .count(let c): ownNames = [c.name]
        case .enemyCount(let e): ownNames = [e.name]
        case .averageHealth(let a): ownNames = [a.name]
        }
        let taken = store.support.takenNames(module: store.draft, excluding: ownNames)
        if let err = store.support.validateName(name, taken: taken) {
            error = err
            return
        }
        if kind == .unit && !valueName.trimmed().isEmpty {
            if valueName.trimmed().equalsIgnoringCase(name.trimmed()) {
                error = String(localized: "值名称不能与单位名称相同。")
                return
            }
            if let err = store.support.validateName(valueName, taken: taken) {
                error = err
                return
            }
        }
        switch kind {
        case .unit: store.upsertUnit(buildUnit())
        case .count: store.upsertCount(buildCount())
        case .enemyCount: store.upsertEnemyCount(buildEnemyCount())
        case .averageHealth: store.upsertAverageHealth(buildAverageHealth())
        }
        dismiss()
    }
}
