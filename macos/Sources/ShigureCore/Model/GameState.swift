import Foundation

/// 一帧的游戏状态。包含顶层状态、spells/auras 字典、40 人 group、40 槽 nameplates、traits、装备及模块运行时动态字段。
public struct GameState: Sendable, Equatable {
    /// 普通状态字段（按 config 顺序，供状态页展示）。
    public var values: [String: StateValue?]
    public var valueOrder: [String]
    /// 键形如 "8122.cooldown"、"47540.count"、"47540.duration"。
    public var spells: [String: StateValue?]
    public var spellOrder: [String]
    /// 键形如 "player.450193.value"、"player.450193.exists"、"target.harmful.589.value"、"player.harmful.slot1.remainingDuration"。
    public var auras: [String: StateValue?]
    public var auraOrder: [String]
    /// 键 "1".."40"，成员字段包含 生命值/当前生命值/最大生命值/治疗预估/治疗吸收/职责/职业/五类驱散/光环/减益。
    public var group: [String: [String: StateValue?]]
    /// 键 "1".."40"，姓名板字段包含 存在/生命值/距离/战斗/TTD/仇恨值/施法技能/施法(倒计时)/强化锁喉/光环。
    public var nameplates: [String: [String: StateValue?]]
    /// 天赋树各 spellId 的当前点数（ranks 启用时填充）。
    public var traitRanks: [Int64: Int]
    /// 正式服天赋所属树（1=通用天赋, 2=专精天赋）。
    public var traitTrees: [Int64: Int]
    /// spells 字段 → 冷却/充能/充能层数/施法次数/总冷却。
    public var spellDisplayTypes: [String: String]
    /// auras 显示键 → 合并后的全部 spellId。
    public var auraDisplayIds: [String: [Int64]]
    /// 物品冷却状态字段名 → itemId。
    public var itemIds: [String: Int64]
    /// 替换技与已知天赋显示名（key → "名称 / spellId"）。
    public var overrideDisplayNames: [String: String]
    /// 队伍光环规范键 → 别名键列表。
    public var groupFieldAliases: [String: [String]]
    public var groupFieldNames: [String: String]

    // 模块运行时动态字段
    public var dynamicUnits: [String: String?]? = nil
    public var dynamicUnitHealth: [String: StateValue?]? = nil
    public var dynamicCounts: [String: Int]? = nil
    public var dynamicValues: [String: StateValue?]? = nil
    public var dynamicModuleId: String? = nil

    public init() {
        values = [:]
        valueOrder = []
        spells = [:]
        spellOrder = []
        auras = [:]
        auraOrder = []
        group = [:]
        nameplates = [:]
        traitRanks = [:]
        traitTrees = [:]
        spellDisplayTypes = [:]
        auraDisplayIds = [:]
        itemIds = [:]
        overrideDisplayNames = [:]
        groupFieldAliases = [:]
        groupFieldNames = [:]
    }

    public mutating func setValue(_ key: String, _ value: StateValue?) {
        if values[key] == nil { valueOrder.append(key) }
        values[key] = .some(value)
    }

    public mutating func setSpell(_ key: String, _ value: StateValue?) {
        if spells[key] == nil { spellOrder.append(key) }
        spells[key] = .some(value)
    }

    public mutating func setAura(_ key: String, _ value: StateValue?) {
        if auras[key] == nil { auraOrder.append(key) }
        auras[key] = .some(value)
    }

    /// 剥离 `state.`，路由 `spells.` / `auras.` / `group.<slot>.` / `nameplates.<slot>.`，否则顶层字段。
    public func getValue(_ key: String) -> StateValue? {
        var normalized = key.trimmed()
        if let rest = normalized.dropPrefixIgnoringCase("state.") { normalized = rest }
        if let rest = normalized.dropPrefixIgnoringCase("spells.") { return spells[rest] ?? nil }
        if let rest = normalized.dropPrefixIgnoringCase("auras.") { return auras[rest] ?? nil }
        if let rest = normalized.dropPrefixIgnoringCase("group.") {
            let parts = rest.split(separator: ".", maxSplits: 1)
            if parts.count == 2 { return group[String(parts[0])]?[String(parts[1])] ?? nil }
        }
        if let rest = normalized.dropPrefixIgnoringCase("nameplates.") {
            let parts = rest.split(separator: ".", maxSplits: 1)
            if parts.count == 2 { return nameplates[String(parts[0])]?[String(parts[1])] ?? nil }
        }
        return values[normalized] ?? nil
    }

    public func getInt(_ key: String, default defaultValue: Int = 0) -> Int {
        guard let value = getValue(key) else { return defaultValue }
        switch value {
        case .int(let i): return i
        case .double(let d): return Int(d)
        case .bool(let b): return b ? 1 : 0
        case .string(let s): return InvariantNumber.parseInt(s) ?? defaultValue
        }
    }

    public func getBool(_ key: String, default defaultValue: Bool = false) -> Bool {
        guard let value = getValue(key) else { return defaultValue }
        switch value {
        case .bool(let b): return b
        case .int(let i): return i != 0
        case .double(let d): return d != 0
        case .string(let s): return InvariantNumber.parseInt(s).map { $0 != 0 } ?? defaultValue
        }
    }

    public func groupMember(_ slot: String) -> [String: StateValue?]? {
        group[slot]
    }

    public func nameplate(_ slot: String) -> [String: StateValue?]? {
        nameplates[slot]
    }
}
