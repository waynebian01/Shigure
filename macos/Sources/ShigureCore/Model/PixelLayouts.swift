import Foundation

/// 顶部三行色块协议的容量与索引编码契约（与 Yonaguni/core/block.lua 保持一致）。
public enum MainPixelLayout {
    public static let nameplateRowName = "nameplates"
    public static let groupRowName = "group"
    public static let schemeSpan = 255
    public static let capacityTiers = [255, 510, 765, 1020, 1275, 1530]
    public static let maxCapacity = 1530
    public static let maxScheme = maxCapacity / schemeSpan - 1 // 5
    public static let rgbMarkerBaseRed = maxScheme + 1 // 6
    public static let rgbMarkerMaxRed = rgbMarkerBaseRed + maxScheme // 11
    public static let minCapacityTierSchemes = 1
    public static let maxCapacityTierSchemes = maxCapacity / schemeSpan // 6
    public static let endMarkerRed = 255
    /// macOS 插件在主行左上角向上延伸的竖线引导像素（纯洋红 255,0,255）。
    public static let topGuideRed: UInt8 = 255
    public static let topGuideGreen: UInt8 = 0
    public static let topGuideBlue: UInt8 = 255
}

/// 队伍行 4 格 RGB24 原始生命采样。
public struct GroupMemberHealthRaw: Sendable, Equatable {
    public let health: Int
    public let healthMax: Int
    public let incomingHeals: Int
    public let healAbsorbs: Int

    public init(health: Int = 0, healthMax: Int = 0, incomingHeals: Int = 0, healAbsorbs: Int = 0) {
        self.health = health
        self.healthMax = healthMax
        self.incomingHeals = incomingHeals
        self.healAbsorbs = healAbsorbs
    }
}

/// 时间、恢复速率及正式服千单位生命值编码规则。
public enum TimeValueEncoding {
    public static let deciseconds = "deciseconds"
    public static let centiseconds = "centiseconds"
    public static let powerRegenTenths = "powerRegenTenths"
    public static let health256ToThousands = "health256ToK"

    public static func stateType(_ name: String) -> String? {
        if name.hasSuffix("基础恢复") || name.hasSuffix("施法恢复") {
            return powerRegenTenths
        }
        if name == "公共冷却" || name == "公共冷却max" {
            return centiseconds
        }
        if name.hasSuffix("施法(正计时)")
            || name.hasSuffix("施法(倒计时)")
            || name.hasSuffix("引导")
            || name == "主手攻击剩余时间"
            || name == "副手攻击剩余时间"
            || name == "自动射击剩余时间"
            || name == "雄鹰时间"
            || name == "失控剩余时间"
            || name == "蓄力"
        {
            return deciseconds
        }
        return nil
    }

    public static func decode(raw: Int, type: String?) -> StateValue {
        switch type {
        case deciseconds, powerRegenTenths:
            return .double(Double(raw) / 10.0)
        case centiseconds:
            return .double(Double(raw) / 100.0)
        case health256ToThousands:
            return .int(Int((Int64(raw) * 256 + 500) / 1000))
        default:
            return .int(raw)
        }
    }

    public static func format(_ value: StateValue?, centiseconds: Bool = false) -> String {
        guard let value else { return "-" }
        if case .double(let seconds) = value {
            return String(format: centiseconds ? "%.2f" : "%04.1f", seconds)
        }
        return value.displayText
    }
}

/// 玩家 3 个固定减益槽配置。
public struct PlayerDebuffSlot: Sendable, Equatable, Codable {
    public var remainingDuration: Bool
    public var totalDurationTime: Bool
    public var isPlayer: Bool

    public init(remainingDuration: Bool = false, totalDurationTime: Bool = false, isPlayer: Bool = false) {
        self.remainingDuration = remainingDuration
        self.totalDurationTime = totalDurationTime
        self.isPlayer = isPlayer
    }

    public var isEmpty: Bool { !remainingDuration && !totalDurationTime && !isPlayer }
    public var hasEnabledDuration: Bool { remainingDuration || totalDurationTime }
}

public enum PlayerDebuffLayout {
    public static let slotCount = 3
    public static let helpfulCategory = "玩家·增益"
    public static let harmfulCategory = "玩家·减益"
    public static let remainingDuration = "remainingDuration"
    public static let totalDuration = "totalDurationTime"
    public static let icon = "icon"
    public static let remainingLabel = "剩余时间"
    public static let totalLabel = "最大时间"
    public static let iconLabel = "图标顶部"
    public static let prefix = "player.harmful.slot"

    public static func fieldKey(rank: Int, metric: String) -> String {
        "\(prefix)\(rank).\(metric)"
    }

    public static func slotLabel(rank: Int) -> String { "玩家减益\(rank)" }

    public static func describe(_ key: String) -> (slot: String, metric: String)? {
        guard key.hasPrefix(prefix), key.count >= prefix.count + 3 else { return nil }
        let rankIdx = key.index(key.startIndex, offsetBy: prefix.count)
        let dotIdx = key.index(after: rankIdx)
        guard key[dotIdx] == ".", let rank = Int(String(key[rankIdx])), (1...slotCount).contains(rank) else { return nil }
        let metricKey = String(key[key.index(after: dotIdx)...])
        let label: String
        switch metricKey {
        case remainingDuration: label = remainingLabel
        case totalDuration: label = totalLabel
        case icon: label = iconLabel
        default: return nil
        }
        return (slotLabel(rank: rank), label)
    }

    public static func isField(_ key: String) -> Bool {
        describe(key) != nil
    }
}

/// 队伍 5 类独立驱散目录（魔法/诅咒/疾病/中毒/流血）。
public enum GroupDispelCatalog {
    public struct Entry: Sendable, Equatable {
        public let configName: String
        public let name: String
        public let auraType: String
        public var fieldName: String { name }
    }

    public static let entries: [Entry] = [
        Entry(configName: "dispelMagic", name: "魔法", auraType: "Magic"),
        Entry(configName: "dispelCurse", name: "诅咒", auraType: "Curse"),
        Entry(configName: "dispelDisease", name: "疾病", auraType: "Disease"),
        Entry(configName: "dispelPoison", name: "中毒", auraType: "Poison"),
        Entry(configName: "dispelBleed", name: "流血", auraType: "Bleed")
    ]

    public static func normalizeFieldName(_ name: String) -> String {
        for entry in entries where "驱散" + entry.name == name {
            return entry.fieldName
        }
        return name
    }

    public static func configName(forFieldName field: String) -> String? {
        entries.first { $0.fieldName == field || $0.configName == field }?.configName
    }
}

/// 队伍成员 3 个减益槽配置。
public struct GroupDebuffSlot: Sendable, Equatable, Codable {
    public var remainingDuration: Bool
    public var totalDurationTime: Bool
    public var icon: Bool
    public var isPlayer: Bool

    public init(remainingDuration: Bool = false, totalDurationTime: Bool = false, icon: Bool = false, isPlayer: Bool = false) {
        self.remainingDuration = remainingDuration
        self.totalDurationTime = totalDurationTime
        self.icon = icon
        self.isPlayer = isPlayer
    }

    public var isEmpty: Bool { !remainingDuration && !totalDurationTime && !icon && !isPlayer }
}

/// 队伍像素行（Row 1）布局常量与字段映射。
public enum GroupStateLayout {
    public static let slotCount = 40
    public static let healthRowFieldsPerSlot = 4
    public static let healthCellCount = slotCount * healthRowFieldsPerSlot // 160
    public static let healthRowTotalCells = 1 + healthCellCount + 1 // 162
    public static let healthRowStartGreen = 2
    public static let healthRowStartBlue = 160
    public static let rowStartGreen = 2
    public static let rowStartBlue = 161
    public static let rowPrefixCells = 1 + healthCellCount // 161
    public static let debuffSlotCount = PlayerDebuffLayout.slotCount

    public static let healthFields = ["health", "healthMax", "incomingHeals", "healAbsorbs"]
    public static let legacyPlayerDebuffFields = ["playerDebuff1", "playerDebuff2", "playerDebuff3"]
    public static let supportedFields: [String] = healthFields + ["role", "assistable"] + GroupDispelCatalog.entries.map(\.configName) + ["class"]
    public static let legacyFields: [String] = healthFields + ["role", "dispel", "class"] + GroupDispelCatalog.entries.map(\.configName) + ["assistable"]
    public static let requiredFields: [String] = healthFields + ["role", "assistable"]

    public static func isHealthRowField(_ field: String) -> Bool {
        healthFields.contains(field)
    }

    public static func ensureRequired(_ fields: [String]) -> [String] {
        let expanded = fields.flatMap { field -> [String] in
            field == "dispel" ? GroupDispelCatalog.entries.map(\.configName) : [field]
        }
        return ensureCurrentRequired(expanded)
    }

    public static func ensureCurrentRequired(_ fields: [String]) -> [String] {
        var result: [String] = []
        var seen = Set<String>()
        for f in fields where supportedFields.contains(f) {
            if seen.insert(f).inserted { result.append(f) }
        }
        for req in requiredFields where seen.insert(req).inserted {
            result.append(req)
        }
        return result
    }

    public static func displayName(_ field: String) -> String {
        switch field {
        case "health": return "当前生命值"
        case "healthMax": return "最大生命值"
        case "incomingHeals": return "治疗预估"
        case "healAbsorbs": return "治疗吸收"
        case "role": return "职责"
        case "dispel": return "驱散"
        case "class": return "职业"
        case "assistable": return "可协助"
        default:
            return GroupDispelCatalog.entries.first { $0.configName == field }?.fieldName ?? field
        }
    }

    public static func fieldType(_ field: String) -> String {
        field == "assistable" ? "bool" : "int"
    }

    public static func debuffSlotLabel(rank: Int) -> String { "减益\(rank)" }

    public static func debuffFieldName(rank: Int, metric: String) -> String {
        switch metric {
        case PlayerDebuffLayout.remainingDuration: return "\(debuffSlotLabel(rank: rank)) \(PlayerDebuffLayout.remainingLabel)"
        case PlayerDebuffLayout.totalDuration: return "\(debuffSlotLabel(rank: rank)) \(PlayerDebuffLayout.totalLabel)"
        case PlayerDebuffLayout.icon: return "\(debuffSlotLabel(rank: rank)) \(PlayerDebuffLayout.iconLabel)"
        default: return "\(debuffSlotLabel(rank: rank)) \(metric)"
        }
    }
}

/// 姓名板像素布局常量（Row 1 独立行：起始锚点 0,2,162 + 7 映射格 + 40 槽 × [生命值/距离/战斗/光环/可选字段]）。
public enum NameplateStateLayout {
    public static let slotCount = 40
    public static let mappingFieldCount = 7
    public static let rowStartGreen = 2
    public static let rowStartBlue = 162
    public static let rowPrefixCells = 1
    public static let healthPercentOffset = 1
    public static let rangeOffset = 2
    public static let combatOffset = 3
    public static let auraStartOffset = 4
    public static let fixedFieldCount = auraStartOffset - 1

    public static let improvedGarroteField = "强化锁喉"
    public static let threatField = "仇恨值"
    public static let castSpellField = "施法技能"
    public static let castCountdownField = "施法(倒计时)"
    public static let targetField = "目标"
    public static let mappingClassification = "姓名板"

    public static let mappingFieldNames = [
        "姓名板目标", "姓名板焦点",
        "姓名板首领1", "姓名板首领2", "姓名板首领3", "姓名板首领4", "姓名板首领5"
    ]

    public struct UnitTtdAlias: Sendable, Equatable {
        public let mappingField: String
        public let ttdField: String
        public let classification: String
    }

    public static let unitTtdAliases: [UnitTtdAlias] = [
        UnitTtdAlias(mappingField: "姓名板目标", ttdField: "目标TTD", classification: ClassStateCatalog.categoryTarget),
        UnitTtdAlias(mappingField: "姓名板焦点", ttdField: "焦点TTD", classification: ClassStateCatalog.categoryFocus),
        UnitTtdAlias(mappingField: "姓名板首领1", ttdField: "首领1TTD", classification: ClassStateCatalog.categoryBoss1),
        UnitTtdAlias(mappingField: "姓名板首领2", ttdField: "首领2TTD", classification: ClassStateCatalog.categoryBoss2),
        UnitTtdAlias(mappingField: "姓名板首领3", ttdField: "首领3TTD", classification: ClassStateCatalog.categoryBoss3),
        UnitTtdAlias(mappingField: "姓名板首领4", ttdField: "首领4TTD", classification: ClassStateCatalog.categoryBoss4),
        UnitTtdAlias(mappingField: "姓名板首领5", ttdField: "首领5TTD", classification: ClassStateCatalog.categoryBoss5)
    ]

    public static func supportsImprovedGarrote(isForever: Bool, classId: Int?, specIndex: Int?) -> Bool {
        !isForever && classId == 4 && specIndex == 1
    }

    public static func mappingPixelIndex(regionStart: Int, mappingIndex1Based: Int) -> Int {
        regionStart + mappingIndex1Based - 1
    }

    public static func slotPixelIndex(regionStart: Int, fieldCount: Int, slot: Int, offset: Int) -> Int {
        regionStart + mappingFieldCount + (slot - 1) * fieldCount + offset - 1
    }

    public static func totalPixelCount(perSlotFieldCount: Int) -> Int {
        mappingFieldCount + slotCount * perSlotFieldCount
    }

    public static func isMappingField(_ fieldName: String?) -> Bool {
        let key = SpellFieldKey.stripRoot(fieldName ?? "")
        return mappingFieldNames.contains(key)
    }

    public static func isComputedTtdField(_ fieldName: String?) -> Bool {
        let key = SpellFieldKey.stripRoot(fieldName ?? "")
        if unitTtdAliases.contains(where: { $0.ttdField == key }) { return true }
        guard key.lowercased().hasPrefix("nameplates.") else { return false }
        let parts = key.split(separator: ".", maxSplits: 2)
        guard parts.count == 3, let slot = Int(parts[1]), (1...slotCount).contains(slot) else { return false }
        return parts[2] == "TTD"
    }

    public static func isCastCountdownField(_ fieldName: String?) -> Bool {
        let key = SpellFieldKey.stripRoot(fieldName ?? "")
        guard key.lowercased().hasPrefix("nameplates.") else { return false }
        let parts = key.split(separator: ".", maxSplits: 2)
        guard parts.count == 3, let slot = Int(parts[1]), (1...slotCount).contains(slot) else { return false }
        return parts[2] == castCountdownField
    }
}

/// 正式服首领时间轴布局（5 槽 × 3 格）。
public enum EncounterTimelineStateLayout {
    public static let slotCount = 5
    public static let pixelsPerSlot = 3
    public static let pixelCount = slotCount * pixelsPerSlot
    public static let category = "时间轴"
    public static let anyClassification = "任意时间轴"
    public static let anySpellIdField = "timeline.any.spellID"
    public static let anyRemainingField = "timeline.any.remaining"

    public static let classifications: [String] = (1...slotCount).map { "时间轴\($0)" } + [anyClassification]

    public static func spellIdField(slot: Int) -> String { "时间轴\(slot)技能ID" }
    public static func remainingField(slot: Int) -> String { "时间轴\(slot)剩余时间" }
    public static func isSupported(isForever: Bool) -> Bool { !isForever }

    public static func parseField(_ name: String?) -> (slot: Int, remaining: Bool)? {
        let key = SpellFieldKey.stripRoot(name ?? "")
        if key.equalsIgnoringCase(anyRemainingField) { return (0, true) }
        if key.equalsIgnoringCase(anySpellIdField) { return (0, false) }
        guard key.hasPrefix(category) else { return nil }
        for slot in 1...slotCount {
            if key == remainingField(slot: slot) { return (slot, true) }
            if key == spellIdField(slot: slot) { return (slot, false) }
        }
        return nil
    }

    public static func isAnyField(_ name: String?) -> Bool {
        let key = SpellFieldKey.stripRoot(name ?? "")
        return key.equalsIgnoringCase(anySpellIdField) || key.equalsIgnoringCase(anyRemainingField)
    }

    public static func isField(_ name: String) -> Bool {
        parseField(name) != nil
    }
}

/// 替换技（5 个固定目标槽位）。
public enum OverrideSpellLayout {
    public static let targetCount = 5
    public static let category = "替换技"
    public static let prefix = "override."
    public static func fieldKey(originalId: Int64) -> String { "\(prefix)\(originalId)" }
}

/// 技能列队（`C_Spell.IsCurrentSpell`）。
public enum CurrentSpellLayout {
    public static let category = "技能列队"
    public static let prefix = "技能列队."
    private static let maxId: Int64 = 9_007_199_254_740_991

    public static func isId(_ value: String) -> Bool {
        !value.isEmpty && value.allSatisfy { $0.isASCII && $0.isNumber }
    }

    public static func normalize(_ value: String) throws -> String {
        if value.unicodeScalars.contains(where: { CharacterSet.controlCharacters.contains($0) }) {
            throw LuaStoreError("技能列队标识不能为空或包含控制字符。")
        }
        let trimmed = value.trimmed()
        guard !trimmed.isEmpty else { throw LuaStoreError("技能列队标识不能为空或包含控制字符。") }
        if trimmed.count > 1, (trimmed.hasPrefix("+") || trimmed.hasPrefix("-")),
           trimmed.dropFirst().allSatisfy({ $0.isASCII && $0.isNumber }) {
            throw LuaStoreError("技能列队 ID 必须是有效的正整数。")
        }
        if isId(trimmed) {
            guard let id = Int64(trimmed), id > 0, id <= maxId else {
                throw LuaStoreError("技能列队 ID 必须是有效的正整数。")
            }
            return String(id)
        }
        return trimmed
    }

    public static func validate(_ values: [String]) throws -> [String] {
        var result: [String] = []
        var seen = Set<String>()
        for v in values {
            let norm = try normalize(v)
            guard seen.insert(norm).inserted else { throw LuaStoreError("技能列队标识“\(norm)”重复。") }
            result.append(norm)
        }
        result.sort { a, b in
            let aId = isId(a), bId = isId(b)
            if aId != bId { return aId }
            if aId { return (Int64(a) ?? 0) < (Int64(b) ?? 0) }
            return a.utf8.lexicographicallyPrecedes(b.utf8)
        }
        return result
    }
}

/// 技能可用（`C_Spell.IsSpellUsable`）。
public enum UsableSpellLayout {
    public struct Entry: Sendable, Equatable, Codable {
        public var identifier: String
        public var insufficientPower: Bool

        public init(identifier: String, insufficientPower: Bool = false) {
            self.identifier = identifier
            self.insufficientPower = insufficientPower
        }
    }

    public static let category = "技能可用"
    public static let prefix = "技能可用."
    private static let maxId: Int64 = 9_007_199_254_740_991

    public static func isId(_ value: String) -> Bool {
        !value.isEmpty && value.allSatisfy { $0.isASCII && $0.isNumber }
    }

    public static func normalize(_ value: String) throws -> String {
        if value.unicodeScalars.contains(where: { CharacterSet.controlCharacters.contains($0) }) {
            throw LuaStoreError("技能可用标识不能为空或包含控制字符。")
        }
        let trimmed = value.trimmed()
        guard !trimmed.isEmpty else { throw LuaStoreError("技能可用标识不能为空或包含控制字符。") }
        if trimmed.count > 1, (trimmed.hasPrefix("+") || trimmed.hasPrefix("-")),
           trimmed.dropFirst().allSatisfy({ $0.isASCII && $0.isNumber }) {
            throw LuaStoreError("技能可用 ID 必须是有效的正整数。")
        }
        if isId(trimmed) {
            guard let id = Int64(trimmed), id > 0, id <= maxId else {
                throw LuaStoreError("技能可用 ID 必须是有效的正整数。")
            }
            return String(id)
        }
        return trimmed
    }

    public static func validate(_ entries: [Entry]) throws -> [Entry] {
        var result: [Entry] = []
        var seen = Set<String>()
        for entry in entries {
            let norm = try normalize(entry.identifier)
            guard seen.insert(norm).inserted else { throw LuaStoreError("技能可用标识“\(norm)”重复。") }
            result.append(Entry(identifier: norm, insufficientPower: entry.insufficientPower))
        }
        result.sort { a, b in
            let aId = isId(a.identifier), bId = isId(b.identifier)
            if aId != bId { return aId }
            if aId { return (Int64(a.identifier) ?? 0) < (Int64(b.identifier) ?? 0) }
            return a.identifier.utf8.lexicographicallyPrecedes(b.identifier.utf8)
        }
        return result
    }
}

/// 玩家已装备物品 19 槽位配置。
public struct EquippedItemSlot: Sendable, Equatable, Codable {
    public var itemId: Bool
    public var cooldown: Bool
    public var itemType: Bool
    public var itemSubType: Bool
    public var setID: Bool
    public var enchantInfo: Bool

    public init(itemId: Bool = false, cooldown: Bool = false, itemType: Bool = false,
                itemSubType: Bool = false, setID: Bool = false, enchantInfo: Bool = false) {
        self.itemId = itemId
        self.cooldown = cooldown
        self.itemType = itemType
        self.itemSubType = itemSubType
        self.setID = setID
        self.enchantInfo = enchantInfo
    }

    public var isEmpty: Bool { !itemId && !cooldown && !itemType && !itemSubType && !setID && !enchantInfo }
}

public enum EquippedItemLayout {
    public static let slotCount = 19
    public static let category = "装备"
    public static let prefix = "装备."

    public static let itemId = "itemId"
    public static let cooldown = "cooldown"
    public static let itemType = "itemType"
    public static let itemSubType = "itemSubType"
    public static let setId = "setID"
    public static let enchantInfo = "enchantInfo"

    public static let slotNames = [
        "头部", "颈部", "肩部", "衬衣", "胸部", "腰部", "腿部", "脚部", "手腕", "手",
        "手指1", "手指2", "饰品1", "饰品2", "背部", "主手", "副手", "远程", "战袍"
    ]

    public static let slots: [(id: Int, name: String)] = slotNames.enumerated().map { ($0.offset + 1, $0.element) }

    public static func isField(_ key: String) -> Bool {
        key.hasPrefix(prefix)
    }

    public static let itemClassNames = [
        "消耗品", "容器", "武器", "宝石", "护甲", "材料", "弹药", "商品", "物品强化", "配方",
        "货币", "箭袋", "任务", "钥匙", "永久", "杂项", "雕文", "战斗宠物", "时光徽章", "专业装备"
    ]

    public static let weaponSubclasses = [
        "单手斧", "双手斧", "弓", "枪械", "单手锤", "双手锤", "长柄武器", "单手剑", "双手剑", "战刃",
        "法杖", "熊爪", "猫爪", "拳套武器", "杂项", "匕首", "投掷武器", "长矛", "弩", "魔杖", "鱼竿"
    ]

    public static let armorSubclasses = [
        "杂项", "布甲", "皮甲", "锁甲", "板甲", "装饰品", "盾牌", "圣契", "神像", "图腾", "符印", "圣物"
    ]

    public static func isValidSlot(_ slot: Int) -> Bool { (1...slotCount).contains(slot) }
    public static func supportsEnchantInfo(_ slot: Int) -> Bool { slot == 16 || slot == 17 }
    public static func isWeaponSlot(_ slot: Int) -> Bool { slot == 16 || slot == 17 || slot == 18 }
    public static func slotName(_ slot: Int) -> String { isValidSlot(slot) ? slotNames[slot - 1] : "槽位\(slot)" }
    public static func slotLabel(_ slot: Int) -> String { "\(slotName(slot))(\(slot))" }

    public static func metricLabel(_ metric: String) -> String {
        switch metric {
        case itemId: return "物品ID"
        case cooldown: return "冷却"
        case itemType: return "类型"
        case itemSubType: return "子类型"
        case setId: return "套装ID"
        case enchantInfo: return "临时附魔"
        default: return metric
        }
    }

    public static func fieldKey(slot: Int, metric: String) -> String { "\(prefix)\(slot).\(metric)" }
    public static func displayName(slot: Int, metric: String) -> String { "\(slotLabel(slot)) / \(metricLabel(metric))" }

    public static func normalize(slot: Int, entry: EquippedItemSlot) -> EquippedItemSlot {
        var copy = entry
        if !supportsEnchantInfo(slot) { copy.enchantInfo = false }
        return copy
    }

    public static func pixelCount(slot: Int, entry: EquippedItemSlot) -> Int {
        let n = normalize(slot: slot, entry: entry)
        return (n.itemId ? 2 : 0) + (n.cooldown ? 1 : 0) + (n.itemType ? 1 : 0)
            + (n.itemSubType ? 1 : 0) + (n.setID ? 2 : 0) + (n.enchantInfo ? 2 : 0)
    }

    public static func totalPixelCount(_ slots: [Int: EquippedItemSlot]) -> Int {
        (1...slotCount).reduce(0) { sum, slot in
            sum + (slots[slot].map { pixelCount(slot: slot, entry: $0) } ?? 0)
        }
    }

    public static func enabledMetrics(slot: Int, entry: EquippedItemSlot) -> [(metric: String, isRgb: Bool)] {
        let n = normalize(slot: slot, entry: entry)
        var out: [(String, Bool)] = []
        if n.itemId { out.append((itemId, true)) }
        if n.cooldown { out.append((cooldown, false)) }
        if n.itemType { out.append((itemType, false)) }
        if n.itemSubType { out.append((itemSubType, false)) }
        if n.setID { out.append((setId, true)) }
        if n.enchantInfo { out.append((enchantInfo, true)) }
        return out
    }

    public static func parseField(_ key: String?) -> (slot: Int, metric: String)? {
        let text = SpellFieldKey.stripRoot(key ?? "")
        guard text.hasPrefix(prefix) else { return nil }
        let rest = text.dropFirst(prefix.count)
        guard let dot = rest.firstIndex(of: ".") else { return nil }
        guard let slot = Int(rest[..<dot]), isValidSlot(slot) else { return nil }
        let metric = String(rest[rest.index(after: dot)...])
        guard [itemId, cooldown, itemType, itemSubType, setId, enchantInfo].contains(metric) else { return nil }
        if metric == enchantInfo && !supportsEnchantInfo(slot) { return nil }
        return (slot, metric)
    }

    public static func formatItemType(_ value: StateValue?) -> String {
        guard case .int(let id) = value else { return value?.displayText ?? "-" }
        if id >= 0 && id < itemClassNames.count { return "\(itemClassNames[id])(\(id))" }
        return String(id)
    }

    public static func formatItemSubType(slot: Int, value: StateValue?, itemTypeValue: StateValue? = nil) -> String {
        guard case .int(let id) = value else { return value?.displayText ?? "-" }
        let classId: Int? = {
            if case .int(let c) = itemTypeValue { return c }
            return nil
        }()
        let table: [String]? = switch classId {
        case 2: weaponSubclasses
        case 4: armorSubclasses
        case nil: isWeaponSlot(slot) ? weaponSubclasses : armorSubclasses
        default: nil
        }
        if let table, id >= 0 && id < table.count { return "\(table[id])(\(id))" }
        return String(id)
    }
}

/// 天赋树（Traits）配置与布局常量。
public struct TraitsConfig: Sendable, Equatable, Codable {
    public var spent: Bool
    public var ranks: Bool

    public init(spent: Bool = false, ranks: Bool = false) {
        self.spent = spent
        self.ranks = ranks
    }

    public var hasAny: Bool { spent || ranks }
}

public enum TraitsLayout {
    public static let category = "天赋"
    public static let prefix = "traits."
    public static let countField = "traits.count"
    public static let countDisplayName = "天赋总数"
    public static let spentPrefix = "traits.spent."
    public static let rankPrefix = "traits.rank."
    public static let retailClassTreeName = "通用天赋"
    public static let retailSpecTreeName = "专精天赋"

    public static let foreverTreeCount = 3
    public static let retailTreeCount = 2
    public static let maxTreeCount = 3
    public static let maxCount = 255
    public static let countPixels = 1
    public static let classCountPixels = 1
    public static let rankValueOffset = 2
    public static let pixelsPerRank = 3

    public static func treeCount(isForever: Bool) -> Int { isForever ? foreverTreeCount : retailTreeCount }
    public static func spentField(treeIndex: Int) -> String { "\(spentPrefix)\(treeIndex)" }
    public static func rankField(spellId: Int64) -> String { "\(rankPrefix)\(spellId)" }

    public static func spentDisplayName(treeIndex: Int, isForever: Bool = true) -> String {
        if !isForever {
            if treeIndex == 1 { return "\(retailClassTreeName)花费" }
            if treeIndex == 2 { return "\(retailSpecTreeName)花费" }
        }
        return "天赋树\(treeIndex)花费"
    }

    public static func parseSpentField(_ fieldName: String?) -> Int? {
        let key = SpellFieldKey.stripRoot(fieldName ?? "")
        guard key.hasPrefix(spentPrefix), let idx = Int(key.dropFirst(spentPrefix.count)), (1...maxTreeCount).contains(idx) else { return nil }
        return idx
    }

    public static func parseRankField(_ fieldName: String?) -> Int64? {
        let key = SpellFieldKey.stripRoot(fieldName ?? "")
        guard key.hasPrefix(rankPrefix), let id = Int64(key.dropFirst(rankPrefix.count)), id > 0 else { return nil }
        return id
    }

    public static func isField(_ fieldName: String?) -> Bool {
        let key = SpellFieldKey.stripRoot(fieldName ?? "")
        return key == countField || parseSpentField(key) != nil || parseRankField(key) != nil
    }
}

public struct TotemSlot: Sendable, Equatable, Codable {
    public var haveTotem: Bool
    public var spellID: Bool
    public var duration: Bool

    public init(haveTotem: Bool = false, spellID: Bool = false, duration: Bool = false) {
        self.haveTotem = haveTotem
        self.spellID = spellID
        self.duration = duration
    }

    public var isEmpty: Bool { !haveTotem && !spellID && !duration }
}

public enum TotemLayout {
    public static let slotCount = 6
    public static let category = "图腾"
    public static let prefix = "图腾."

    public static let haveTotem = "haveTotem"
    public static let spellId = "spellID"
    public static let duration = "duration"

    public static func isValidSlot(_ slot: Int) -> Bool { (1...slotCount).contains(slot) }
    public static func slotLabel(_ slot: Int) -> String { "图腾\(slot)" }

    public static func metricLabel(_ metric: String) -> String {
        switch metric {
        case haveTotem: return "存在"
        case spellId: return "法术ID"
        case duration: return "剩余时间"
        default: return metric
        }
    }

    public static func fieldKey(slot: Int, metric: String) -> String { "\(prefix)\(slot).\(metric)" }
    public static func displayName(slot: Int, metric: String) -> String { "\(slotLabel(slot)) / \(metricLabel(metric))" }

    public static func pixelCount(_ entry: TotemSlot) -> Int {
        (entry.haveTotem ? 1 : 0) + (entry.spellID ? 2 : 0) + (entry.duration ? 1 : 0)
    }

    public static func totalPixelCount(_ slots: [Int: TotemSlot]) -> Int {
        (1...slotCount).reduce(0) { sum, slot in
            sum + (slots[slot].map { pixelCount($0) } ?? 0)
        }
    }

    public static func enabledMetrics(_ entry: TotemSlot) -> [(metric: String, type: String, isRgb: Bool)] {
        var out: [(String, String, Bool)] = []
        if entry.haveTotem { out.append((haveTotem, "bool", false)) }
        if entry.spellID { out.append((spellId, "int", true)) }
        if entry.duration { out.append((duration, "int", false)) }
        return out
    }

    public static func isField(_ key: String?) -> Bool { parseField(key) != nil }

    public static func parseField(_ key: String?) -> (slot: Int, metric: String)? {
        let text = SpellFieldKey.stripRoot(key ?? "")
        guard text.hasPrefix(prefix) else { return nil }
        let rest = text.dropFirst(prefix.count)
        guard let dot = rest.firstIndex(of: ".") else { return nil }
        guard let slot = Int(rest[..<dot]), isValidSlot(slot) else { return nil }
        let metric = String(rest[rest.index(after: dot)...])
        guard [haveTotem, spellId, duration].contains(metric) else { return nil }
        return (slot, metric)
    }
}

public enum PlayerStatLayout {
    public static let category = "属性"
    public static let prefix = "属性."
    public static let pixelsPerStat = 2

    public struct StatDefinition: Sendable, Equatable {
        public let key: String
        public let label: String
        public let valueType: String
        public let retailSupported: Bool
        public let foreverSupported: Bool
        public let isPercent: Bool
        public let unitSuffix: String?
    }

    public static let allStats: [StatDefinition] = [
        .init(key: "stamina", label: "耐力", valueType: "int", retailSupported: true, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "strength", label: "力量", valueType: "int", retailSupported: true, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "agility", label: "敏捷", valueType: "int", retailSupported: true, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "intellect", label: "智力", valueType: "int", retailSupported: true, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "spirit", label: "精神", valueType: "int", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "attackPower", label: "攻击强度", valueType: "int", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "spellDamage", label: "法术伤害", valueType: "int", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "spellHealing", label: "法术治疗", valueType: "int", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "crit", label: "暴击", valueType: "centiseconds", retailSupported: true, foreverSupported: true, isPercent: true, unitSuffix: nil),
        .init(key: "mastery", label: "精通", valueType: "centiseconds", retailSupported: true, foreverSupported: false, isPercent: true, unitSuffix: nil),
        .init(key: "haste", label: "急速", valueType: "centiseconds", retailSupported: true, foreverSupported: true, isPercent: true, unitSuffix: nil),
        .init(key: "versatility", label: "全能", valueType: "centiseconds", retailSupported: true, foreverSupported: false, isPercent: true, unitSuffix: nil),
        .init(key: "defense", label: "防御", valueType: "int", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "dodge", label: "躲闪", valueType: "centiseconds", retailSupported: false, foreverSupported: true, isPercent: true, unitSuffix: nil),
        .init(key: "armor", label: "护甲", valueType: "int", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "weaponDamageMin", label: "武器最低伤害", valueType: "int", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "weaponDamageMax", label: "武器最高伤害", valueType: "int", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: nil),
        .init(key: "attackSpeed", label: "攻击速度", valueType: "centiseconds", retailSupported: false, foreverSupported: true, isPercent: false, unitSuffix: "秒"),
    ]

    private static let byKey: [String: StatDefinition] = Dictionary(uniqueKeysWithValues: allStats.map { ($0.key, $0) })

    public static func supportedStats(isForever: Bool) -> [StatDefinition] {
        allStats.filter { isForever ? $0.foreverSupported : $0.retailSupported }
    }

    public static func fieldKey(_ key: String) -> String { "\(prefix)\(key)" }

    public static func totalPixelCount(_ enabled: Set<String>, isForever: Bool) -> Int {
        supportedStats(isForever: isForever).filter { enabled.contains($0.key) }.count * pixelsPerStat
    }

    public static func isField(_ fieldName: String?) -> Bool { parseField(fieldName) != nil }

    public static func parseField(_ fieldName: String?) -> StatDefinition? {
        let text = SpellFieldKey.stripRoot(fieldName ?? "")
        guard text.hasPrefix(prefix) else { return nil }
        return byKey[String(text.dropFirst(prefix.count))]
    }

    public static func formatValue(_ definition: StatDefinition, value: StateValue?) -> String {
        if definition.valueType == TimeValueEncoding.centiseconds {
            let text = TimeValueEncoding.format(value, centiseconds: true)
            if definition.isPercent { return "\(text)%" }
            if let suffix = definition.unitSuffix, !suffix.isEmpty { return "\(text)\(suffix)" }
            return text
        }
        return value?.displayText ?? "-"
    }
}
