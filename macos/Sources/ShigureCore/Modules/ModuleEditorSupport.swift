import Foundation

/// 模块编辑器纯逻辑：字段目录合成、校验（缺失引用 / DAG 环 / 次逻辑环 / 规则引用环）。
public struct ModuleEditorSupport: Sendable {
    public let catalog: ConditionFieldCatalog

    public init(catalog: ConditionFieldCatalog) {
        self.catalog = catalog
    }

    public func conditionFields(module: ModuleDefinition, includeRuleSettings: Bool, includeRuleReferences: Bool = true) -> [ConditionField] {
        var fields = catalog.fields(classId: module.match.classId, specId: module.match.specId)
        var seen = Set(fields.map(\.name))
        func add(_ f: ConditionField) { if seen.insert(f.name).inserted { fields.append(f) } }

        if includeRuleSettings {
            add(ConditionField(name: ShigureConditionFields.delay, displayName: "延迟 (ms)", type: .int, category: .shigure))
            add(ConditionField(name: ShigureConditionFields.logicDelay, displayName: "逻辑延迟 (ms)", type: .int, category: .shigure))
            add(ConditionField(name: ShigureConditionFields.hitDelay, displayName: "延迟命中 (ms)", type: .int, category: .shigure))
            add(ConditionField(name: ShigureConditionFields.matchDelay, displayName: "持续命中 (ms)", type: .int, category: .shigure))
            add(ConditionField(name: ShigureConditionFields.continueLogic, displayName: "继续逻辑", type: .bool, category: .shigure))
        }
        for unit in module.units where !unit.name.isBlank {
            add(ConditionField(name: unit.name, displayName: "\(unit.name) (存在)", type: .bool, category: .dynamicUnit))
            if let vn = unit.valueName, !vn.isBlank {
                add(ConditionField(name: vn, displayName: "\(vn) (\(unit.targetField.displayName))", type: .int, category: .dynamicUnit))
            }
        }
        for count in module.counts where !count.name.isBlank {
            add(ConditionField(name: count.name, displayName: "队友数: \(count.name)", type: .int, category: .dynamicValue))
        }
        for count in module.enemyCounts where !count.name.isBlank {
            add(ConditionField(name: count.name, displayName: "敌人数: \(count.name)", type: .int, category: .dynamicValue))
        }
        for avg in module.averageHealthFields where !avg.name.isBlank {
            add(ConditionField(name: avg.name, displayName: "平均血量: \(avg.name)", type: .int, category: .dynamicValue))
        }
        for adj in module.valueAdjustments where (adj.isFormula || adj.isCustom) && !adj.field.isBlank {
            let name = adj.field.trimmed()
            let isBool = adj.isCustom ? !adj.isCustomNumeric : FormulaEvaluator.isBooleanExpression(adj.formula)
            let label = adj.isCustom ? "\(name) (自定义)" : "\(name) (公式)"
            add(ConditionField(name: name, displayName: label, type: isBool ? .bool : .int, category: .dynamicValue))
        }
        if includeRuleReferences {
            for entry in ModuleApl.entries(of: module) where !entry.rule.id.isBlank {
                let label = entry.rule.comment.isBlank
                    ? "\(entry.logicName)#\(entry.localIndex + 1) \(ModuleSpecialActions.displaySpell(entry.rule.spell))"
                    : "\(entry.logicName)#\(entry.localIndex + 1) \(entry.rule.comment)"
                add(ConditionField(name: ConditionOperand.ruleField(id: entry.rule.id), displayName: label, type: .bool, category: .ruleRef))
            }
        }
        return fields
    }

    public func adjustmentFields(module: ModuleDefinition, includeDerived: Bool = true) -> [ConditionField] {
        var fields: [ConditionField] = []
        var seen = Set<String>()
        func add(_ name: String, _ display: String, _ type: ConditionFieldType, _ category: ConditionFieldCategory) {
            if seen.insert(name).inserted { fields.append(ConditionField(name: name, displayName: display, type: type, category: category)) }
        }
        for field in catalog.fields(classId: module.match.classId, specId: module.match.specId) {
            if field.category == .state || field.category == .spell || field.category == .aura || field.category == .talent || field.category == .equipped {
                add(field.name, field.displayName, field.type, field.category)
            }
        }
        if includeDerived {
            for unit in module.units {
                if let vn = unit.valueName, !vn.isBlank { add(vn, "\(vn) (值名称)", .int, .dynamicUnit) }
            }
            for count in module.counts where !count.name.isBlank { add(count.name, "队友数: \(count.name)", .int, .dynamicValue) }
            for count in module.enemyCounts where !count.name.isBlank { add(count.name, "敌人数: \(count.name)", .int, .dynamicValue) }
            for avg in module.averageHealthFields where !avg.name.isBlank { add(avg.name, "平均血量: \(avg.name)", .int, .dynamicValue) }
            for adj in module.valueAdjustments where (adj.isFormula || adj.isCustom) && !adj.field.isBlank {
                let isBool = adj.isCustom && !adj.isCustomNumeric
                add(adj.field.trimmed(), "\(adj.field.trimmed())", isBool ? .bool : .int, .dynamicValue)
            }
        }
        return fields
    }

    public func thresholdFields(module: ModuleDefinition) -> [String] {
        adjustmentFields(module: module, includeDerived: true)
            .filter { $0.category == .state || $0.category == .dynamicUnit || $0.category == .dynamicValue }
            .map(\.name)
    }

    public func takenNames(module: ModuleDefinition, excluding own: [String?]) -> Set<String> {
        var taken = Set<String>()
        for u in module.units {
            taken.insert(u.name.lowercased())
            if let v = u.valueName { taken.insert(v.lowercased()) }
        }
        for c in module.counts { taken.insert(c.name.lowercased()) }
        for c in module.enemyCounts { taken.insert(c.name.lowercased()) }
        for a in module.averageHealthFields { taken.insert(a.name.lowercased()) }
        for arr in module.numberArrays { taken.insert(arr.name.lowercased()) }
        for f in catalog.fields(classId: module.match.classId, specId: module.match.specId) { taken.insert(f.name.lowercased()) }
        for f in catalog.groupFields(classId: module.match.classId, specId: module.match.specId) { taken.insert(f.name.lowercased()) }
        for name in own { if let name, !name.isEmpty { taken.remove(name.lowercased()) } }
        return taken
    }

    public func validateName(_ name: String, taken: Set<String>) -> String? {
        if name.isBlank { return "名称不能为空。" }
        if name.contains(".") || name.contains("$") { return "名称不能包含 '.' 或 '$'。" }
        if InvariantNumber.parseInt(name) != nil { return "名称不能是纯数字(会与单位编号混淆)。" }
        if taken.contains(name.lowercased()) { return "名称「\(name)」已被占用。" }
        return nil
    }

    // MARK: - 模块全局与规则校验

    public struct ValidationCatalog: Sendable {
        public let availableFields: Set<String>
        public let groupFields: Set<String>
        public let spellIds: Set<Int64>
        public let itemIds: Set<Int64>
        public let groupAuraIds: Set<Int64>
        public let numberArrayNames: Set<String>
        public let derivedErrors: [String: String]
        public let ruleIds: Set<String>
    }

    public func validationCatalog(module: ModuleDefinition) -> ValidationCatalog {
        let classId = module.match.classId
        let specId = module.match.specId
        var available = Set(conditionFields(module: module, includeRuleSettings: true).map { Self.normalizeFieldName($0.name) })
        var group = Set(catalog.groupFields(classId: classId, specId: specId).map(\.name))
        available.formUnion(catalog.auraAliasFieldNames(classId: classId, specId: specId, groupOnly: false))
        group.formUnion(catalog.auraAliasFieldNames(classId: classId, specId: specId, groupOnly: true))
        for unit in module.units where !unit.name.isBlank {
            for g in group { available.insert("\(unit.name).\(g)") }
        }
        let auraIds = Set(catalog.groupAuraFields(classId: classId, specId: specId).compactMap(\.spellId))
        let dag = ModuleDerivedComputation(module: module)
        let ruleIds = Set(ModuleApl.entries(of: module).map(\.rule.id))
        return ValidationCatalog(
            availableFields: available,
            groupFields: group,
            spellIds: Set(catalog.conditionSpells(classId: classId).map(\.spellId)),
            itemIds: Set(catalog.conditionItems(classId: classId).map(\.itemId)),
            groupAuraIds: auraIds,
            numberArrayNames: Set(module.numberArrays.map(\.name)),
            derivedErrors: dag.allErrors,
            ruleIds: ruleIds
        )
    }

    public static func normalizeFieldName(_ fieldName: String) -> String {
        let name = fieldName.trimmed()
        if let rest = name.dropPrefixIgnoringCase("state.") { return rest }
        if let rest = name.dropPrefixIgnoringCase("spells.") { return "spells.\(rest)" }
        if let rest = name.dropPrefixIgnoringCase("auras.") { return "auras.\(rest)" }
        return name
    }

    public func ruleIssues(_ rule: ModuleRule, in module: ModuleDefinition, logicId: String = "", catalog v: ValidationCatalog) -> [String] {
        var issues: [String] = []
        if ModuleApl.isInvocation(rule) {
            if let err = ModuleApl.callError(in: module, sourceId: logicId, targetId: rule.callTargetId) {
                issues.append("次逻辑引用无效：\(err)")
            }
        }
        for ref in ModuleConditionEvaluator.referencedFields(rule.condition) {
            let norm = Self.normalizeFieldName(ref)
            if norm.isEmpty || norm == BuiltinConditionFields.alwaysMatch || norm == BuiltinConditionFields.volumeRecognition { continue }
            if let rid = ConditionOperand.ruleId(from: norm) {
                if !v.ruleIds.contains(rid) { issues.append("引用规则不存在：\(norm)") }
                continue
            }
            if let err = v.derivedErrors[norm] {
                issues.append(err)
                continue
            }
            if v.availableFields.contains(norm) { continue }
            // 允许 group.<1..40>.<field> 和 nameplates.<1..40>.<field> 以及 traits.rank.<id>
            if norm.hasPrefix("group.") || norm.hasPrefix("nameplates.") || TraitsLayout.isField(norm) { continue }
            issues.append("条件字段不存在：\(ref)")
        }
        return issues
    }

    public func moduleSaveBlockers(_ module: ModuleDefinition) -> [String] {
        var errors: [String] = []
        if let aplErr = ModuleApl.validationError(in: module) { errors.append(aplErr) }
        if let refErr = ModuleRuleReferences.cycleError(in: module) { errors.append(refErr) }
        let dag = ModuleDerivedComputation(module: module)
        for (name, err) in dag.allErrors.sorted(by: { $0.key < $1.key }) {
            errors.append("\(name)：\(err)")
        }
        return errors
    }

    public func humanizeCondition(_ condition: String, module: ModuleDefinition) -> String {
        let trimmed = condition.trimmed()
        if trimmed.isEmpty { return "始终命中" }
        let map = Dictionary(uniqueKeysWithValues: conditionFields(module: module, includeRuleSettings: false).map { ($0.name, $0.displayName) })
        var text = trimmed
        for (key, display) in map where key != display && text.contains(key) {
            text = text.replacingOccurrences(of: key, with: display)
        }
        return text
    }
}
