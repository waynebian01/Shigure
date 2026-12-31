import Foundation

// MARK: - 模块数组

public enum ModuleNumberArrayKind: String, Sendable, CaseIterable, Codable {
    case spell = "spell"
    case boss = "boss"
    case map = "map"
    case other = "other"
    case raid = "raid"

    public var displayName: String {
        switch self {
        case .spell: return "技能"
        case .boss: return "首领"
        case .map: return "地下城"
        case .raid: return "团队副本"
        case .other: return "其他"
        }
    }
}

public struct ModuleNumberArray: Sendable, Equatable, Identifiable {
    public var id = UUID()
    public var name: String
    public var numbers: [Int64]
    public var kind: ModuleNumberArrayKind

    public init(name: String = "", numbers: [Int64] = [], kind: ModuleNumberArrayKind = .spell) {
        self.name = name
        self.numbers = numbers
        self.kind = kind
    }

    public static func == (lhs: ModuleNumberArray, rhs: ModuleNumberArray) -> Bool {
        lhs.name == rhs.name && lhs.numbers == rhs.numbers && lhs.kind == rhs.kind
    }
}

// MARK: - 通用条件组筛选（动态单位 / 队友数量 / 敌人数量 / 平均血量共用）

public enum UnitTargetFieldKind: Int, Sendable, CaseIterable, Codable {
    case health = 0
    case healingAbsorb = 1
    case role = 2
    case aura = 4
    case dispelMagic = 5
    case dispelCurse = 6
    case dispelDisease = 7
    case dispelPoison = 8
    case dispelBleed = 9

    public var displayName: String {
        switch self {
        case .health: return "生命值"
        case .healingAbsorb: return "治疗吸收"
        case .role: return "职责"
        case .aura: return "光环"
        case .dispelMagic: return "魔法"
        case .dispelCurse: return "诅咒"
        case .dispelDisease: return "疾病"
        case .dispelPoison: return "中毒"
        case .dispelBleed: return "流血"
        }
    }

    public var dispelFieldName: String? {
        switch self {
        case .dispelMagic: return "魔法"
        case .dispelCurse: return "诅咒"
        case .dispelDisease: return "疾病"
        case .dispelPoison: return "中毒"
        case .dispelBleed: return "流血"
        default: return nil
        }
    }
}

public enum UnitSelectionMode: String, Sendable, CaseIterable, Codable {
    case lowest = "Lowest"
    case highest = "Highest"
    case ascending = "Ascending"
    case descending = "Descending"
    case longest = "Longest"
    case shortest = "Shortest"

    public var displayName: String {
        switch self {
        case .lowest: return "最低"
        case .highest: return "最高"
        case .ascending: return "正序"
        case .descending: return "倒序"
        case .longest: return "最长"
        case .shortest: return "最短"
        }
    }
}

public enum CountConditionGroupMode: String, Sendable, CaseIterable, Codable {
    case all = "All"
    case any = "Any"

    public var displayName: String {
        switch self {
        case .all: return "全部满足"
        case .any: return "任一满足"
        }
    }
}

public enum CountConditionFieldKind: Int, Sendable, CaseIterable, Codable {
    case health = 0
    case healingAbsorb = 1
    case role = 2
    case range = 4
    case combat = 5
    case aura = 6
    case wowClass = 7
    case improvedGarrote = 8
    case threat = 9
    case castSpell = 10
    case castCountdown = 11
    case dispelMagic = 12
    case dispelCurse = 13
    case dispelDisease = 14
    case dispelPoison = 15
    case dispelBleed = 16
    case target = 17
    case assistable = 18

    public var displayName: String {
        switch self {
        case .health: return "生命值"
        case .healingAbsorb: return "治疗吸收"
        case .role: return "职责"
        case .range: return "距离"
        case .combat: return "战斗"
        case .aura: return "光环"
        case .wowClass: return "职业"
        case .improvedGarrote: return "强化锁喉"
        case .threat: return "仇恨值"
        case .castSpell: return "施法技能"
        case .castCountdown: return "施法(倒计时)"
        case .dispelMagic: return "魔法"
        case .dispelCurse: return "诅咒"
        case .dispelDisease: return "疾病"
        case .dispelPoison: return "中毒"
        case .dispelBleed: return "流血"
        case .target: return "目标"
        case .assistable: return "可协助"
        }
    }

    public var dispelFieldName: String? {
        switch self {
        case .dispelMagic: return "魔法"
        case .dispelCurse: return "诅咒"
        case .dispelDisease: return "疾病"
        case .dispelPoison: return "中毒"
        case .dispelBleed: return "流血"
        default: return nil
        }
    }

    public static let allyFields: [CountConditionFieldKind] = [
        .health, .healingAbsorb, .role, .wowClass, .assistable,
        .dispelMagic, .dispelCurse, .dispelDisease, .dispelPoison, .dispelBleed, .aura
    ]

    public static let enemyFields: [CountConditionFieldKind] = [
        .health, .range, .combat, .threat, .castSpell, .castCountdown, .target, .improvedGarrote, .aura
    ]
}

public enum CountConditionComparisonKind: String, Sendable, CaseIterable, Codable {
    case equal = "Equal"
    case notEqual = "NotEqual"
    case greaterThan = "GreaterThan"
    case lessThan = "LessThan"
    case greaterThanOrEqual = "GreaterThanOrEqual"
    case lessThanOrEqual = "LessThanOrEqual"
    case `in` = "In"
    case notIn = "NotIn"

    public var symbol: String {
        switch self {
        case .equal: return "=="
        case .notEqual: return "!="
        case .greaterThan: return ">"
        case .lessThan: return "<"
        case .greaterThanOrEqual: return ">="
        case .lessThanOrEqual: return "<="
        case .in: return "in"
        case .notIn: return "not in"
        }
    }
}

public enum CountConditionValueKind: String, Sendable, CaseIterable, Codable {
    case constant = "Constant"
    case stateField = "StateField"
    case numberArray = "NumberArray"
}

public struct ModuleCountCondition: Sendable, Equatable, Identifiable {
    public var id = UUID()
    public var enabled = true
    public var field: CountConditionFieldKind = .health
    public var auraSpellId: Int64?
    public var comparison: CountConditionComparisonKind = .lessThan
    public var valueKind: CountConditionValueKind = .constant
    public var value: Double = 0
    public var valueField: String?

    public init(enabled: Bool = true, field: CountConditionFieldKind = .health, auraSpellId: Int64? = nil,
                comparison: CountConditionComparisonKind = .lessThan, valueKind: CountConditionValueKind = .constant,
                value: Double = 0, valueField: String? = nil) {
        self.enabled = enabled; self.field = field; self.auraSpellId = auraSpellId
        self.comparison = comparison; self.valueKind = valueKind; self.value = value; self.valueField = valueField
    }

    public static func == (lhs: ModuleCountCondition, rhs: ModuleCountCondition) -> Bool {
        lhs.enabled == rhs.enabled && lhs.field == rhs.field && lhs.auraSpellId == rhs.auraSpellId
            && lhs.comparison == rhs.comparison && lhs.valueKind == rhs.valueKind
            && lhs.value == rhs.value && lhs.valueField == rhs.valueField
    }
}

public struct ModuleCountConditionGroup: Sendable, Equatable, Identifiable {
    public var id = UUID()
    public var mode: CountConditionGroupMode = .all
    public var conditions: [ModuleCountCondition] = []

    public init(mode: CountConditionGroupMode = .all, conditions: [ModuleCountCondition] = []) {
        self.mode = mode
        self.conditions = conditions
    }

    public static func == (lhs: ModuleCountConditionGroup, rhs: ModuleCountConditionGroup) -> Bool {
        lhs.mode == rhs.mode && lhs.conditions == rhs.conditions
    }
}

// MARK: - 动态单位 / 数量 / 敌人数量 / 平均血量

public struct ModuleUnit: Sendable, Equatable, Identifiable {
    public var id = UUID()
    public var name: String = ""
    public var valueName: String?
    public var filterGroups: [ModuleCountConditionGroup] = []
    public var targetField: UnitTargetFieldKind = .health
    public var selectionMode: UnitSelectionMode = .lowest
    public var targetAuraSpellId: Int64?

    public init(name: String = "", valueName: String? = nil, filterGroups: [ModuleCountConditionGroup] = [],
                targetField: UnitTargetFieldKind = .health, selectionMode: UnitSelectionMode = .lowest,
                targetAuraSpellId: Int64? = nil) {
        self.name = name; self.valueName = valueName; self.filterGroups = filterGroups
        self.targetField = targetField; self.selectionMode = selectionMode; self.targetAuraSpellId = targetAuraSpellId
    }

    public static func == (lhs: ModuleUnit, rhs: ModuleUnit) -> Bool {
        lhs.name == rhs.name && lhs.valueName == rhs.valueName && lhs.filterGroups == rhs.filterGroups
            && lhs.targetField == rhs.targetField && lhs.selectionMode == rhs.selectionMode
            && lhs.targetAuraSpellId == rhs.targetAuraSpellId
    }
}

public struct ModuleCountField: Sendable, Equatable, Identifiable {
    public var id = UUID()
    public var name: String = ""
    public var filterGroups: [ModuleCountConditionGroup] = []

    public init(name: String = "", filterGroups: [ModuleCountConditionGroup] = []) {
        self.name = name
        self.filterGroups = filterGroups
    }

    public static func == (lhs: ModuleCountField, rhs: ModuleCountField) -> Bool {
        lhs.name == rhs.name && lhs.filterGroups == rhs.filterGroups
    }
}

public struct ModuleEnemyCountField: Sendable, Equatable, Identifiable {
    public var id = UUID()
    public var name: String = ""
    public var filterGroups: [ModuleCountConditionGroup] = []

    public init(name: String = "", filterGroups: [ModuleCountConditionGroup] = []) {
        self.name = name
        self.filterGroups = filterGroups
    }

    public static func == (lhs: ModuleEnemyCountField, rhs: ModuleEnemyCountField) -> Bool {
        lhs.name == rhs.name && lhs.filterGroups == rhs.filterGroups
    }
}

public enum AverageHealthTargetKind: String, Sendable, CaseIterable, Codable {
    case allies = "Allies"
    case enemies = "Enemies"

    public var displayName: String {
        switch self {
        case .allies: return "队友"
        case .enemies: return "敌人"
        }
    }
}

public struct ModuleAverageHealthField: Sendable, Equatable, Identifiable {
    public var id = UUID()
    public var name: String = ""
    public var target: AverageHealthTargetKind = .allies
    public var filterGroups: [ModuleCountConditionGroup] = []

    public init(name: String = "", target: AverageHealthTargetKind = .allies, filterGroups: [ModuleCountConditionGroup] = []) {
        self.name = name
        self.target = target
        self.filterGroups = filterGroups
    }

    public static func == (lhs: ModuleAverageHealthField, rhs: ModuleAverageHealthField) -> Bool {
        lhs.name == rhs.name && lhs.target == rhs.target && lhs.filterGroups == rhs.filterGroups
    }
}

// MARK: - 数值调整 / 公式 / 自定义 / 动态队友目标

public enum ModuleTeammateTargetKind: String, Sendable, CaseIterable, Codable {
    case slot = "Slot"
    case stateField = "StateField"
    case dynamicUnit = "DynamicUnit"
}

public struct ModuleTeammateTarget: Sendable, Equatable, Codable {
    public var kind: ModuleTeammateTargetKind
    public var slot: Int?
    public var field: String?
    public var unitName: String?

    public init(kind: ModuleTeammateTargetKind, slot: Int? = nil, field: String? = nil, unitName: String? = nil) {
        self.kind = kind; self.slot = slot; self.field = field; self.unitName = unitName
    }

    public var selectionValue: String {
        switch kind {
        case .slot: return "slot:\(slot ?? 0)"
        case .stateField: return "state:\(field ?? "")"
        case .dynamicUnit: return "unit:\(unitName ?? "")"
        }
    }

    public static func parseSelectionValue(_ value: String) -> ModuleTeammateTarget? {
        if value.hasPrefix("slot:"), let s = Int(value.dropFirst(5)), (1...GroupStateLayout.slotCount).contains(s) {
            return ModuleTeammateTarget(kind: .slot, slot: s)
        }
        if value == "state:施法目标" || value == "state:队伍类型" {
            return ModuleTeammateTarget(kind: .stateField, field: String(value.dropFirst(6)))
        }
        if value.hasPrefix("unit:"), value.count > 5 {
            return ModuleTeammateTarget(kind: .dynamicUnit, unitName: String(value.dropFirst(5)))
        }
        return nil
    }
}

public struct ModuleValueAdjustment: Sendable, Equatable, Identifiable {
    public static let conditionBooleanValue = "布尔值"

    public var id = UUID()
    public var enabled = true
    public var condition = ""
    public var field = ""
    public var operation = "+"
    public var value = "0"
    public var isCustom = false
    public var isCustomNumeric = false
    public var isPostAdjustment = false
    public var teammateTarget: ModuleTeammateTarget?
    public var formula = ""

    public init(
        enabled: Bool = true,
        condition: String = "",
        field: String = "",
        operation: String = "+",
        value: String = "0",
        isCustom: Bool = false,
        isCustomNumeric: Bool = false,
        isPostAdjustment: Bool = false,
        teammateTarget: ModuleTeammateTarget? = nil,
        formula: String = ""
    ) {
        self.enabled = enabled; self.condition = condition; self.field = field
        self.operation = operation; self.value = value
        self.isCustom = isCustom; self.isCustomNumeric = isCustomNumeric
        self.isPostAdjustment = isPostAdjustment; self.teammateTarget = teammateTarget
        self.formula = formula
    }

    public var effectiveOperation: String { isCustom ? "=" : operation }

    public var isConditionBoolean: Bool {
        formula.isBlank && (isCustom ? !isCustomNumeric : value.trimmed() == Self.conditionBooleanValue)
    }

    public var isFormula: Bool { !formula.isBlank }
    public var isPreAdjustment: Bool { !isCustom && !isPostAdjustment && formula.isBlank }
    public var isPostOnly: Bool { isPostAdjustment && !isCustom && formula.isBlank }

    public func parsedOperand() -> StateValue? {
        let op = effectiveOperation
        guard op == "+" || op == "-" || op == "=" else { return nil }
        if op == "=" && isConditionBoolean { return .bool(false) }
        if let n = InvariantNumber.parseInt(value) { return .int(n) }
        if op == "=" {
            let lower = value.trimmed().lowercased()
            if lower == "true" { return .bool(true) }
            if lower == "false" { return .bool(false) }
        }
        return nil
    }

    public static func == (lhs: ModuleValueAdjustment, rhs: ModuleValueAdjustment) -> Bool {
        lhs.enabled == rhs.enabled && lhs.condition == rhs.condition && lhs.field == rhs.field
            && lhs.operation == rhs.operation && lhs.value == rhs.value
            && lhs.isCustom == rhs.isCustom && lhs.isCustomNumeric == rhs.isCustomNumeric
            && lhs.isPostAdjustment == rhs.isPostAdjustment && lhs.teammateTarget == rhs.teammateTarget
            && lhs.formula == rhs.formula
    }
}

// MARK: - 匹配 / 规则 / 次逻辑 / 模块定义

public struct ModuleMatch: Sendable, Equatable {
    public var classId: Int?
    public var specId: Int?
    public var partyType: String?
    public var heroTalent: Int?

    public init(classId: Int? = nil, specId: Int? = nil, partyType: String? = nil, heroTalent: Int? = nil) {
        self.classId = classId; self.specId = specId; self.partyType = partyType; self.heroTalent = heroTalent
    }

    public var specificity: Int {
        (classId == nil ? 0 : 1)
            + (specId == nil ? 0 : 1)
            + (Self.normalizePartyType(partyType) == nil ? 0 : 1)
            + (heroTalent == nil ? 0 : 1)
    }

    public func matches(classId: Int?, specId: Int?, partyType: Int?, heroTalent: Int?) -> Bool {
        (self.classId == nil || self.classId == classId)
            && (self.specId == nil || self.specId == specId)
            && Self.matchesPartyType(self.partyType, actual: partyType)
            && (self.heroTalent == nil || self.heroTalent == heroTalent)
    }

    public static func normalizePartyType(_ value: String?) -> String? {
        let text = value?.trimmed() ?? ""
        if text.isEmpty || text == "*" || text.equalsIgnoringCase("any") { return nil }
        if text == "单人" { return "0" }
        if text == "团队" { return "1-40" }
        if text == "队伍" { return "46" }
        if let n = InvariantNumber.parseInt(text) {
            return (1...40).contains(n) ? "1-40" : String(n)
        }
        let parts = text.split(separator: "-", maxSplits: 1).map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
        if parts.count == 2, let a = InvariantNumber.parseInt(parts[0]), let b = InvariantNumber.parseInt(parts[1]) {
            return a <= b ? "\(a)-\(b)" : "\(b)-\(a)"
        }
        return text
    }

    public static func partyTypeSortKey(_ value: String?) -> Int {
        guard let normalized = normalizePartyType(value) else { return Int.max }
        if normalized == "0" { return 0 }
        if normalized == "46" { return 1 }
        if normalized == "1-40" { return 2 }
        return 3
    }

    private static func matchesPartyType(_ expected: String?, actual: Int?) -> Bool {
        guard let normalized = normalizePartyType(expected) else { return true }
        guard let actual else { return false }
        let parts = normalized.split(separator: "-", maxSplits: 1).map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
        if parts.count == 2, let a = InvariantNumber.parseInt(parts[0]), let b = InvariantNumber.parseInt(parts[1]) {
            return actual >= a && actual <= b
        }
        return InvariantNumber.parseInt(normalized) == actual
    }
}

public struct ModuleRule: Sendable, Equatable, Identifiable {
    /// 持久化规则 ID（用于 `rule.<id>` 条件引用）。
    public var id: String
    public var enabled = true
    public var condition = ""
    public var comment = ""
    public var delayMs: Int?
    public var logicDelayMs: Int?
    public var hitDelayMs: Int?
    public var matchDelayMs: Int?
    public var continueLogic: Bool?
    public var unit: Int?
    public var unitName: String?
    public var spell = ""
    public var callTargetId: String?
    public var callTargetName: String?
    public var macroCondition = ""
    public var hotkey = ""

    public init(
        id: String = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased(),
        enabled: Bool = true,
        condition: String = "",
        comment: String = "",
        delayMs: Int? = nil,
        logicDelayMs: Int? = nil,
        hitDelayMs: Int? = nil,
        matchDelayMs: Int? = nil,
        continueLogic: Bool? = nil,
        unit: Int? = nil,
        unitName: String? = nil,
        spell: String = "",
        callTargetId: String? = nil,
        callTargetName: String? = nil,
        macroCondition: String = "",
        hotkey: String = ""
    ) {
        self.id = id; self.enabled = enabled; self.condition = condition; self.comment = comment
        self.delayMs = delayMs; self.logicDelayMs = logicDelayMs; self.hitDelayMs = hitDelayMs
        self.matchDelayMs = matchDelayMs; self.continueLogic = continueLogic
        self.unit = unit; self.unitName = unitName; self.spell = spell
        self.callTargetId = callTargetId; self.callTargetName = callTargetName
        self.macroCondition = macroCondition; self.hotkey = hotkey
    }

    public func describeCondition() -> String { condition }
}

public struct ModuleSubLogic: Sendable, Equatable, Identifiable {
    public var id: String
    public var name: String
    public var rules: [ModuleRule]

    public init(
        id: String = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased(),
        name: String = "",
        rules: [ModuleRule] = []
    ) {
        self.id = id; self.name = name; self.rules = rules
    }
}

public struct ModuleDefinition: Sendable, Equatable, Identifiable {
    public var id = ""
    public var name = "新模块"
    public var author = ""
    public var recommendedTalent = ""
    public var version = ""
    public var match = ModuleMatch()
    public var units: [ModuleUnit] = []
    public var counts: [ModuleCountField] = []
    public var enemyCounts: [ModuleEnemyCountField] = []
    public var averageHealthFields: [ModuleAverageHealthField] = []
    public var valueAdjustments: [ModuleValueAdjustment] = []
    public var numberArrays: [ModuleNumberArray] = []
    public var rules: [ModuleRule] = []
    public var subLogics: [ModuleSubLogic] = []
    public var dependencies: ModuleDependencySnapshot?
    public var fileURL: URL?

    public init() {}

    public var hasCompatibleVersion: Bool {
        !version.isBlank && version.trimmed() == AppInfo.version
    }

    public func numberArrayMap() -> [String: Set<Int64>] {
        var map: [String: Set<Int64>] = [:]
        for arr in numberArrays where !arr.name.isBlank {
            if map[arr.name] == nil { map[arr.name] = Set(arr.numbers) }
        }
        return map
    }

    public static func createDefault(name: String = "新模块") -> ModuleDefinition {
        var m = ModuleDefinition()
        m.id = ModuleStore.createModuleId(name: name)
        m.name = name
        m.version = AppInfo.version
        return m
    }
}

public struct DefaultModuleSelection: Sendable, Equatable, Codable, Identifiable {
    public var classId: Int?
    public var specId: Int?
    public var partyType: String?
    public var heroTalent: Int?
    public var moduleId: String

    public init(classId: Int?, specId: Int?, partyType: String?, heroTalent: Int?, moduleId: String) {
        self.classId = classId
        self.specId = specId
        self.partyType = ModuleMatch.normalizePartyType(partyType)
        self.heroTalent = heroTalent
        self.moduleId = moduleId
    }

    public var id: String { "\(classId ?? -1)/\(specId ?? -1)/\(partyType ?? "*")/\(heroTalent ?? -1)/\(moduleId)" }

    public var specificity: Int {
        ModuleMatch(classId: classId, specId: specId, partyType: partyType, heroTalent: heroTalent).specificity
    }

    public func matches(classId: Int?, specId: Int?, partyType: Int?, heroTalent: Int?) -> Bool {
        ModuleMatch(classId: classId, specId: specId, partyType: self.partyType, heroTalent: heroTalent)
            .matches(classId: classId, specId: specId, partyType: partyType, heroTalent: heroTalent)
    }

    public func hasSameFilter(classId: Int?, specId: Int?, partyType: String?, heroTalent: Int?) -> Bool {
        self.classId == classId
            && self.specId == specId
            && ModuleMatch.normalizePartyType(self.partyType) == ModuleMatch.normalizePartyType(partyType)
            && self.heroTalent == heroTalent
    }
}

public enum ModuleNormalizer {
    /// 与 Windows Shigure-Forever 1.2.4.2 一致：只做当前格式的基础规范化，不迁移旧字段。
    public static func normalize(_ module: inout ModuleDefinition) {
        module.name = module.name.trimmed().isEmpty ? "新模块" : module.name.trimmed()
        if module.id.isBlank { module.id = ModuleStore.createModuleId(name: module.name) }
        module.match.partyType = ModuleMatch.normalizePartyType(module.match.partyType)

        module.numberArrays.removeAll { $0.name.isBlank }
        for i in module.numberArrays.indices {
            module.numberArrays[i].name = module.numberArrays[i].name.trimmed()
        }
        module.units.removeAll { $0.name.isBlank }
        for i in module.units.indices {
            module.units[i].name = module.units[i].name.trimmed()
            module.units[i].valueName = module.units[i].valueName.isNilOrBlank ? nil : module.units[i].valueName!.trimmed()
        }
        module.counts.removeAll { $0.name.isBlank }
        for i in module.counts.indices {
            module.counts[i].name = module.counts[i].name.trimmed()
        }
        module.enemyCounts.removeAll { $0.name.isBlank }
        for i in module.enemyCounts.indices {
            module.enemyCounts[i].name = module.enemyCounts[i].name.trimmed()
        }
        module.averageHealthFields.removeAll { $0.name.isBlank }
        for i in module.averageHealthFields.indices {
            module.averageHealthFields[i].name = module.averageHealthFields[i].name.trimmed()
        }
        module.valueAdjustments.removeAll { $0.field.isBlank }
        for i in module.valueAdjustments.indices {
            module.valueAdjustments[i].field = module.valueAdjustments[i].field.trimmed()
            module.valueAdjustments[i].condition = module.valueAdjustments[i].condition.trimmed()
            module.valueAdjustments[i].formula = module.valueAdjustments[i].formula.trimmed()
        }
        for i in module.rules.indices { normalizeRule(&module.rules[i]) }
        for s in module.subLogics.indices {
            if module.subLogics[s].id.isBlank {
                module.subLogics[s].id = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
            }
            module.subLogics[s].name = module.subLogics[s].name.trimmed()
            for i in module.subLogics[s].rules.indices {
                normalizeRule(&module.subLogics[s].rules[i])
            }
        }
    }

    private static func normalizeRule(_ rule: inout ModuleRule) {
        if rule.id.isBlank {
            rule.id = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
        }
        rule.comment = rule.comment.trimmed()
        rule.spell = ModuleSpecialActions.normalizeSpellAction(rule.spell)
        rule.hotkey = rule.hotkey.trimmed()
        rule.macroCondition = MacroConditionText.normalize(rule.macroCondition)
        if rule.delayMs.map({ $0 <= 0 }) == true { rule.delayMs = nil }
        if rule.logicDelayMs.map({ $0 <= 0 }) == true { rule.logicDelayMs = nil }
        if rule.hitDelayMs.map({ $0 <= 0 }) == true { rule.hitDelayMs = nil }
        if rule.matchDelayMs.map({ $0 <= 0 }) == true { rule.matchDelayMs = nil }
        if rule.continueLogic == false { rule.continueLogic = nil }
    }
}
