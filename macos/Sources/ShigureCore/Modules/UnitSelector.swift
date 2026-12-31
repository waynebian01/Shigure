import Foundation

/// 动态队友单位、队友数量、敌人数量、平均血量筛选器及动态队友数值调整（完整对齐 Shigure-Forever v1.2.4.2）。
public enum UnitSelector {
    /// 按 队伍人数 限定当前遍历的队友槽位上限，单人（队伍人数 <= 0）时包含 1 号位（自己）。
    /// 未配置 队伍人数 字段时回退为全部槽位（1..40）。
    public static func teammateSlotCount(in state: GameState) -> Int {
        guard !state.group.isEmpty else { return 0 }
        if let partyCount = state.getValue("队伍人数")?.intValue {
            return min(max(1, partyCount), GroupStateLayout.slotCount)
        }
        return GroupStateLayout.slotCount
    }

    /// 有效敌对姓名板：存在且距离 > 0。
    public static func isValidEnemy(_ plate: [String: StateValue?]) -> Bool {
        guard (plate["存在"] ?? nil)?.boolValue == true else { return false }
        guard let range = (plate["距离"] ?? nil)?.intValue, range > 0 else { return false }
        return true
    }

    // MARK: - 队友单位选择

    public static func resolve(_ unit: ModuleUnit, in state: GameState, numberArrays: [String: Set<Int64>] = [:]) -> String? {
        let slotCount = teammateSlotCount(in: state)
        guard slotCount > 0 else { return nil }
        var candidates: [(slot: Int, key: String, member: [String: StateValue?])] = []
        for slot in 1...slotCount {
            let key = String(slot)
            guard let member = state.group[key] else { continue }
            guard matchesFilterGroups(unit.filterGroups, member: member, isEnemy: false, state: state, numberArrays: numberArrays) else { continue }
            candidates.append((slot, key, member))
        }
        guard !candidates.isEmpty else { return nil }

        switch unit.targetField {
        case .health:
            let pairs = candidates.compactMap { c -> (Int, String, Double)? in
                guard let v = (c.member["生命值"] ?? nil)?.doubleValue else { return nil }
                return (c.slot, c.key, v)
            }
            return pickByDouble(pairs, highest: unit.selectionMode == .highest)

        case .healingAbsorb:
            let pairs = candidates.compactMap { c -> (Int, String, Double)? in
                guard let v = (c.member["治疗吸收"] ?? nil)?.doubleValue else { return nil }
                return (c.slot, c.key, v)
            }
            return pickByDouble(pairs, highest: unit.selectionMode == .highest)

        case .role:
            return unit.selectionMode == .descending ? candidates.last?.key : candidates.first?.key

        case .aura:
            guard let sid = unit.targetAuraSpellId, sid > 0 else { return nil }
            let auraKey = SpellFieldKey.auraMember(spellId: sid, metric: SpellFieldKey.auraValue)
            let owned = candidates.compactMap { c -> (Int, String, Double)? in
                guard let raw = c.member[auraKey] ?? nil, let v = raw.doubleValue else { return nil }
                return (c.slot, c.key, v)
            }
            guard !owned.isEmpty else { return nil }
            switch unit.selectionMode {
            case .ascending: return owned.first?.1
            case .descending: return owned.last?.1
            case .longest, .highest: return pickByDouble(owned, highest: true)
            case .shortest, .lowest: return pickByDouble(owned, highest: false)
            }

        case .dispelMagic, .dispelCurse, .dispelDisease, .dispelPoison, .dispelBleed:
            guard let fieldName = unit.targetField.dispelFieldName else { return nil }
            let pairs = candidates.compactMap { c -> (Int, String, Double)? in
                guard let v = (c.member[fieldName] ?? nil)?.doubleValue, v > 0 else { return nil }
                return (c.slot, c.key, v)
            }
            return pickByDouble(pairs, highest: unit.selectionMode == .longest || unit.selectionMode == .highest)
        }
    }

    public static func resolveValue(_ unit: ModuleUnit, slot: String?, in state: GameState) -> StateValue? {
        guard let slot, let member = state.group[slot] else { return nil }
        switch unit.targetField {
        case .health: return member["生命值"] ?? nil
        case .healingAbsorb: return member["治疗吸收"] ?? nil
        case .role: return member["职责"] ?? nil
        case .aura:
            guard let sid = unit.targetAuraSpellId, sid > 0 else { return nil }
            return member[SpellFieldKey.auraMember(spellId: sid, metric: SpellFieldKey.auraValue)] ?? nil
        case .dispelMagic, .dispelCurse, .dispelDisease, .dispelPoison, .dispelBleed:
            guard let fieldName = unit.targetField.dispelFieldName else { return nil }
            return member[fieldName] ?? nil
        }
    }

    // MARK: - 队友数量 / 敌人数量 / 平均血量

    public static func resolve(_ count: ModuleCountField, in state: GameState, numberArrays: [String: Set<Int64>] = [:]) -> Int {
        let slotCount = teammateSlotCount(in: state)
        guard slotCount > 0 else { return 0 }
        var total = 0
        for slot in 1...slotCount {
            guard let member = state.group[String(slot)] else { continue }
            if matchesFilterGroups(count.filterGroups, member: member, isEnemy: false, state: state, numberArrays: numberArrays) {
                total += 1
            }
        }
        return total
    }

    public static func resolve(_ enemyCount: ModuleEnemyCountField, in state: GameState, numberArrays: [String: Set<Int64>] = [:]) -> Int {
        var total = 0
        for slot in 1...NameplateStateLayout.slotCount {
            guard let plate = state.nameplates[String(slot)], isValidEnemy(plate) else { continue }
            if matchesFilterGroups(enemyCount.filterGroups, member: plate, isEnemy: true, state: state, numberArrays: numberArrays) {
                total += 1
            }
        }
        return total
    }

    public static func resolve(_ average: ModuleAverageHealthField, in state: GameState, numberArrays: [String: Set<Int64>] = [:]) -> Int {
        var sum = 0.0
        var count = 0
        if average.target == .allies {
            let slotCount = teammateSlotCount(in: state)
            if slotCount > 0 {
                for slot in 1...slotCount {
                    guard let member = state.group[String(slot)] else { continue }
                    guard matchesFilterGroups(average.filterGroups, member: member, isEnemy: false, state: state, numberArrays: numberArrays) else { continue }
                    if let hp = (member["生命值"] ?? nil)?.doubleValue {
                        sum += hp
                        count += 1
                    }
                }
            }
        } else {
            for slot in 1...NameplateStateLayout.slotCount {
                guard let plate = state.nameplates[String(slot)], isValidEnemy(plate) else { continue }
                guard matchesFilterGroups(average.filterGroups, member: plate, isEnemy: true, state: state, numberArrays: numberArrays) else { continue }
                if let hp = (plate["生命值"] ?? nil)?.doubleValue {
                    sum += hp
                    count += 1
                }
            }
        }
        guard count > 0 else { return 0 }
        return Int((sum / Double(count)).rounded(.toNearestOrEven))
    }

    // MARK: - 通用条件组求值

    public static func matchesFilterGroups(
        _ groups: [ModuleCountConditionGroup],
        member: [String: StateValue?],
        isEnemy: Bool,
        state: GameState,
        numberArrays: [String: Set<Int64>]
    ) -> Bool {
        for group in groups {
            let active = group.conditions.filter(\.enabled)
            if active.isEmpty { continue }
            if group.mode == .all {
                for cond in active {
                    if !evaluateCondition(cond, member: member, isEnemy: isEnemy, state: state, numberArrays: numberArrays) {
                        return false
                    }
                }
            } else {
                var matchedAny = false
                for cond in active {
                    if evaluateCondition(cond, member: member, isEnemy: isEnemy, state: state, numberArrays: numberArrays) {
                        matchedAny = true
                        break
                    }
                }
                if !matchedAny { return false }
            }
        }
        return true
    }

    private static func evaluateCondition(
        _ cond: ModuleCountCondition,
        member: [String: StateValue?],
        isEnemy: Bool,
        state: GameState,
        numberArrays: [String: Set<Int64>]
    ) -> Bool {
        // 解析右值阈值或集合
        if cond.comparison == .in || cond.comparison == .notIn {
            guard cond.valueKind == .numberArray,
                  let arrayName = cond.valueField?.trimmed(),
                  let set = numberArrays[arrayName] else { return false }
            guard let leftInt = readFieldValue(cond, from: member)?.int64Value else { return false }
            let contains = set.contains(leftInt)
            return cond.comparison == .in ? contains : !contains
        }

        let rhs: Double
        if cond.valueKind == .stateField {
            guard let fieldName = cond.valueField?.trimmed(), !fieldName.isEmpty,
                  let resolved = ModuleConditionEvaluator.resolveFieldValue(fieldName, in: state)?.doubleValue else {
                return false
            }
            rhs = resolved
        } else {
            rhs = cond.value
        }

        if cond.field == .aura {
            guard let sid = cond.auraSpellId, sid > 0 else { return false }
            let key = SpellFieldKey.auraMember(spellId: sid, metric: SpellFieldKey.auraValue)
            guard member.keys.contains(key) else { return false }
            let rawOpt = member[key] ?? nil
            if isEnemy {
                // 敌人姓名板光环：== 0 表示缺少，!= 0 表示拥有，其余比较仅在光环存在时判断。
                if cond.comparison == .equal && abs(rhs) < 1e-9 { return rawOpt == nil || (rawOpt?.doubleValue ?? 0) == 0 }
                if cond.comparison == .notEqual && abs(rhs) < 1e-9 { return rawOpt != nil && (rawOpt?.doubleValue ?? 0) != 0 }
                guard let lhs = rawOpt?.doubleValue else { return false }
                return compareDouble(lhs, cond.comparison, rhs)
            } else {
                let lhs = rawOpt?.doubleValue ?? 0
                return compareDouble(lhs, cond.comparison, rhs)
            }
        }

        guard let leftVal = readFieldValue(cond, from: member) else { return false }
        if cond.field == .combat || cond.field == .assistable {
            let lhsBool = leftVal.boolValue ?? (leftVal.doubleValue.map { $0 != 0 } ?? false)
            let rhsBool = abs(rhs) > 1e-9
            return cond.comparison == .notEqual ? (lhsBool != rhsBool) : (lhsBool == rhsBool)
        }
        guard let lhs = leftVal.doubleValue else { return false }
        return compareDouble(lhs, cond.comparison, rhs)
    }

    private static func readFieldValue(_ cond: ModuleCountCondition, from member: [String: StateValue?]) -> StateValue? {
        switch cond.field {
        case .health: return member["生命值"] ?? nil
        case .healingAbsorb: return member["治疗吸收"] ?? nil
        case .role: return member["职责"] ?? nil
        case .range: return member["距离"] ?? nil
        case .combat: return member["战斗"] ?? nil
        case .wowClass: return member["职业"] ?? nil
        case .assistable: return member["可协助"] ?? nil
        case .improvedGarrote: return member[NameplateStateLayout.improvedGarroteField] ?? nil
        case .threat: return member[NameplateStateLayout.threatField] ?? nil
        case .castSpell: return member[NameplateStateLayout.castSpellField] ?? nil
        case .castCountdown: return member[NameplateStateLayout.castCountdownField] ?? nil
        case .target: return member[NameplateStateLayout.targetField] ?? nil
        case .dispelMagic, .dispelCurse, .dispelDisease, .dispelPoison, .dispelBleed:
            guard let name = cond.field.dispelFieldName else { return nil }
            return member[name] ?? nil
        case .aura:
            guard let sid = cond.auraSpellId, sid > 0 else { return nil }
            return member[SpellFieldKey.auraMember(spellId: sid, metric: SpellFieldKey.auraValue)] ?? nil
        }
    }

    private static func compareDouble(_ lhs: Double, _ op: CountConditionComparisonKind, _ rhs: Double) -> Bool {
        let eps = 1e-9
        switch op {
        case .equal: return abs(lhs - rhs) <= eps
        case .notEqual: return abs(lhs - rhs) > eps
        case .greaterThan: return lhs > rhs + eps
        case .lessThan: return lhs < rhs - eps
        case .greaterThanOrEqual: return lhs >= rhs - eps
        case .lessThanOrEqual: return lhs <= rhs + eps
        case .in, .notIn: return false
        }
    }

    private static func pickByDouble(_ items: [(Int, String, Double)], highest: Bool) -> String? {
        guard var best = items.first else { return nil }
        for item in items.dropFirst() {
            if highest {
                if item.2 > best.2 || (item.2 == best.2 && item.0 < best.0) { best = item }
            } else {
                if item.2 < best.2 || (item.2 == best.2 && item.0 < best.0) { best = item }
            }
        }
        return best.1
    }

    // MARK: - 人类可读摘要（单一来源）

    public static func describe(_ unit: ModuleUnit, auraNames: [Int64: String] = [:]) -> String {
        var head = "\(unit.targetField.displayName)·\(unit.selectionMode.displayName)"
        if unit.targetField == .aura, let sid = unit.targetAuraSpellId {
            head = "\(auraNames[sid] ?? "光环 \(sid)")·\(unit.selectionMode.displayName)"
        }
        let filters = describeFilterGroups(unit.filterGroups, auraNames: auraNames)
        var text = filters.isEmpty ? head : "\(head) | \(filters)"
        if let vn = unit.valueName, !vn.isBlank { text += " → \(vn)" }
        return text
    }

    public static func describe(_ count: ModuleCountField, auraNames: [Int64: String] = [:]) -> String {
        let filters = describeFilterGroups(count.filterGroups, auraNames: auraNames)
        return filters.isEmpty ? "全部队友数量" : "队友数量 | \(filters)"
    }

    public static func describe(_ count: ModuleEnemyCountField, auraNames: [Int64: String] = [:]) -> String {
        let filters = describeFilterGroups(count.filterGroups, auraNames: auraNames)
        return filters.isEmpty ? "全部有效敌人数量" : "敌人数量 | \(filters)"
    }

    public static func describe(_ avg: ModuleAverageHealthField, auraNames: [Int64: String] = [:]) -> String {
        let head = "\(avg.target.displayName)平均血量"
        let filters = describeFilterGroups(avg.filterGroups, auraNames: auraNames)
        return filters.isEmpty ? head : "\(head) | \(filters)"
    }

    public static func describeFilterGroups(_ groups: [ModuleCountConditionGroup], auraNames: [Int64: String] = [:]) -> String {
        let groupTexts = groups.compactMap { g -> String? in
            let parts = g.conditions.filter(\.enabled).map { c -> String in
                let lhs: String
                if c.field == .aura, let sid = c.auraSpellId {
                    lhs = auraNames[sid] ?? "光环\(sid)"
                } else {
                    lhs = c.field.displayName
                }
                let rhs: String
                switch c.valueKind {
                case .constant:
                    rhs = c.value == c.value.rounded(.towardZero) ? String(Int64(c.value)) : JSONWriter.formatDouble(c.value)
                case .stateField, .numberArray:
                    rhs = c.valueField ?? ""
                }
                return "\(lhs) \(c.comparison.symbol) \(rhs)"
            }
            if parts.isEmpty { return nil }
            let sep = g.mode == .all ? " 且 " : " 或 "
            return parts.count > 1 ? "(\(parts.joined(separator: sep)))" : parts[0]
        }
        return groupTexts.joined(separator: " 且 ")
    }
}

/// 按本帧队友目标调整成员字段（初次调整与最终调整共用）。
public enum TeammateValueAdjustment {
    @discardableResult
    public static func apply(
        module: ModuleDefinition,
        state: inout GameState,
        adjustment: ModuleValueAdjustment,
        matched: Bool
    ) -> Bool {
        let slotCount = UnitSelector.teammateSlotCount(in: state)
        guard let target = adjustment.teammateTarget,
              let slot = resolveTarget(state: state, target: target),
              let slotIndex = Int(slot),
              slotIndex >= 1 && slotIndex <= slotCount,
              var member = state.group[slot],
              member.keys.contains(adjustment.field),
              let operand = adjustment.parsedOperand() else {
            return false
        }
        let current = member[adjustment.field] ?? nil
        let op = adjustment.effectiveOperation
        let newValue: StateValue
        if op == "=" {
            newValue = adjustment.isConditionBoolean ? .bool(matched) : operand
        } else if case .int(let delta) = operand, case .double(let curDouble)? = current {
            newValue = .double(op == "-" ? curDouble - Double(delta) : curDouble + Double(delta))
        } else if case .int(let delta) = operand, let curInt = current?.intValue {
            newValue = .int(op == "-" ? curInt - delta : curInt + delta)
        } else {
            return false
        }

        member[adjustment.field] = .some(newValue)
        var changedFields: Set<String> = [adjustment.field]
        if let aliases = state.groupFieldAliases[adjustment.field] {
            for alias in aliases where member.keys.contains(alias) {
                member[alias] = .some(newValue)
                changedFields.insert(alias)
            }
        }
        state.group[slot] = member
        refreshSelectedValues(module: module, state: &state, slot: slot, changedFields: changedFields)
        return true
    }

    private static func resolveTarget(state: GameState, target: ModuleTeammateTarget) -> String? {
        let index: Int
        switch target.kind {
        case .slot:
            index = target.slot ?? 0
        case .stateField:
            guard let f = target.field, f == "施法目标" || f == "队伍类型",
                  let val = state.getValue(f)?.intValue else { return nil }
            index = (f == "队伍类型" && (val == 0 || val == 46)) ? 1 : val
        case .dynamicUnit:
            guard let name = target.unitName,
                  let resolved = state.dynamicUnits?[name] ?? nil,
                  let idx = Int(resolved) else { return nil }
            index = idx
        }
        return (1...GroupStateLayout.slotCount).contains(index) ? String(index) : nil
    }

    private static func refreshSelectedValues(module: ModuleDefinition, state: inout GameState, slot: String, changedFields: Set<String>) {
        guard let units = state.dynamicUnits, var unitValues = state.dynamicUnitHealth else { return }
        for unit in module.units {
            guard let vn = unit.valueName, !vn.isBlank, units[unit.name] == slot else { continue }
            let fieldName: String
            if let dispel = unit.targetField.dispelFieldName {
                fieldName = dispel
            } else {
                switch unit.targetField {
                case .health: fieldName = "生命值"
                case .healingAbsorb: fieldName = "治疗吸收"
                case .role: fieldName = "职责"
                case .aura:
                    guard let sid = unit.targetAuraSpellId else { continue }
                    fieldName = SpellFieldKey.auraMember(spellId: sid, metric: SpellFieldKey.auraValue)
                default: continue
                }
            }
            if changedFields.contains(fieldName) {
                unitValues[vn] = .some(UnitSelector.resolveValue(unit, slot: slot, in: state))
            }
        }
        state.dynamicUnitHealth = unitValues
    }
}
