import Foundation

public struct LuaStoreError: Error, CustomStringConvertible, Sendable {
    public let message: String
    public var description: String { message }
    public init(_ message: String) { self.message = message }
}

/// 读写 Yonaguni `class/{retail|forever}_*.lua` 中的 ClassBlocks、spellsList 与 itemsList。
/// 支持全部 13 类配置区：states / auras(+playerDebuffs) / spells / talents / override / current /
/// timeline / items / equippedItems / traits / group(+5驱散+debuffs) / nameplates。
public enum ClassBlocksStore {
    public static let stateCategories = ClassStateCatalog.topCategories

    public struct AuraEntry: Sendable, Equatable {
        public var highPrecision = false
        public var name: String = ""
        public var spellId: Int64?
        public var spellIds: [Int64] = []
        /// nil 表示关闭，非 nil（保存写 `maxApps = true`）表示显示层数。
        public var maxApps: Int?
        public var isPlayer = false

        public init(name: String = "", spellId: Int64? = nil, spellIds: [Int64] = [],
                    maxApps: Int? = nil, isPlayer: Bool = false, highPrecision: Bool = false) {
            self.name = name; self.spellId = spellId; self.spellIds = spellIds
            self.maxApps = maxApps; self.isPlayer = isPlayer; self.highPrecision = highPrecision
        }
    }

    public struct SpellEntry: Sendable, Equatable {
        public var highPrecision = false
        public var name: String = ""
        public var spellId: Int64
        public var charge = false
        public var showDuration = false
        public var castCount: Int?
        public var forcedKnown = false
        public var inSpellBook = false
        public var useSpellName = false

        public init(name: String = "", spellId: Int64, charge: Bool = false, showDuration: Bool = false,
                    castCount: Int? = nil, forcedKnown: Bool = false, inSpellBook: Bool = false,
                    useSpellName: Bool = false, highPrecision: Bool = false) {
            self.name = name; self.spellId = spellId; self.charge = charge; self.showDuration = showDuration
            self.castCount = castCount; self.forcedKnown = forcedKnown; self.inSpellBook = inSpellBook
            self.useSpellName = useSpellName; self.highPrecision = highPrecision
        }
    }

    public struct ItemEntry: Sendable, Equatable {
        public var highPrecision = false
        public var itemId: Int64?
        public var name: String = ""
        public var isEquipped = false

        public init(itemId: Int64? = nil, name: String = "", isEquipped: Bool = false, highPrecision: Bool = false) {
            self.itemId = itemId; self.name = name; self.isEquipped = isEquipped; self.highPrecision = highPrecision
        }
    }

    public struct TalentEntry: Sendable, Equatable {
        public var spellId: Int64
        public var name: String

        public init(spellId: Int64, name: String = "") {
            self.spellId = spellId
            self.name = name
        }
    }

    public struct OverrideEntry: Sendable, Equatable {
        public var name: String
        public var originalId: Int64
        /// 固定 5 个槽位（nil 表示留空）。
        public var targetIds: [Int64?]

        public init(name: String = "", originalId: Int64, targetIds: [Int64?] = Array(repeating: nil, count: OverrideSpellLayout.targetCount)) {
            self.name = name
            self.originalId = originalId
            var padded = targetIds
            while padded.count < OverrideSpellLayout.targetCount { padded.append(nil) }
            self.targetIds = Array(padded.prefix(OverrideSpellLayout.targetCount))
        }
    }

    public struct GroupAuraEntry: Sendable, Equatable {
        public var highPrecision = false
        public var name: String = ""
        public var spellId: Int64?
        public var spellIds: [Int64] = []
        public var maxApps: Int?

        public init(name: String = "", spellId: Int64? = nil, spellIds: [Int64] = [],
                    maxApps: Int? = nil, highPrecision: Bool = false) {
            self.name = name; self.spellId = spellId; self.spellIds = spellIds
            self.maxApps = maxApps; self.highPrecision = highPrecision
        }
    }

    public struct GroupBlocks: Sendable, Equatable {
        public var groupSwitch: Bool = true
        public var state: [String] = GroupStateLayout.requiredFields
        public var auras: [GroupAuraEntry] = []
        public var debuffs: [Int: GroupDebuffSlot] = [:]

        public init(groupSwitch: Bool = true,
                    state: [String] = GroupStateLayout.requiredFields,
                    auras: [GroupAuraEntry] = [],
                    debuffs: [Int: GroupDebuffSlot] = [:]) {
            self.groupSwitch = groupSwitch
            self.state = state
            self.auras = auras
            self.debuffs = debuffs
        }
    }

    public struct NameplateBlocks: Sendable, Equatable {
        /// nil 保留省略值；正式服奇袭默认 true。
        public var improvedGarrote: Bool?
        public var threat: Bool?
        public var castSpell: Bool?
        public var castCountdown: Bool?
        public var target: Bool?
        public var auras: [AuraEntry] = []

        public init(improvedGarrote: Bool? = nil, threat: Bool? = nil, castSpell: Bool? = nil,
                    castCountdown: Bool? = nil, target: Bool? = nil, auras: [AuraEntry] = []) {
            self.improvedGarrote = improvedGarrote
            self.threat = threat
            self.castSpell = castSpell
            self.castCountdown = castCountdown
            self.target = target
            self.auras = auras
        }
    }

    public struct SpecBlocks: Sendable, Equatable {
        public var nestedStates = true
        public var flatStates: [String] = []
        public var categorizedStates: [String: [String]] = Dictionary(uniqueKeysWithValues: ClassStateCatalog.topCategories.map { ($0, [String]()) })
        public var playerAuras: [AuraEntry] = []
        public var playerDebuffs: [Int: PlayerDebuffSlot] = [:]
        public var targetHarmfulAuras: [AuraEntry] = []
        public var targetHelpfulAuras: [AuraEntry] = []
        public var focusHarmfulAuras: [AuraEntry] = []
        public var focusHelpfulAuras: [AuraEntry] = []
        public var boss1HarmfulAuras: [AuraEntry] = []
        public var boss2HarmfulAuras: [AuraEntry] = []
        public var boss3HarmfulAuras: [AuraEntry] = []
        public var boss4HarmfulAuras: [AuraEntry] = []
        public var boss5HarmfulAuras: [AuraEntry] = []
        public var spells: [SpellEntry] = []
        public var talents: [TalentEntry] = []
        public var overrides: [OverrideEntry] = []
        public var current: [String] = []
        public var usable: [UsableSpellLayout.Entry] = []
        public var timeline: Bool?
        public var items: [ItemEntry] = []
        public var equippedItems: [Int: EquippedItemSlot] = [:]
        public var totems: [Int: TotemSlot] = [:]
        public var stats: Set<String> = []
        public var traits: TraitsConfig?
        public var group: GroupBlocks?
        public var nameplates: NameplateBlocks? = NameplateBlocks()

        public init() {}

        public func bossHarmfulAuras(index: Int) -> [AuraEntry] {
            switch index {
            case 1: return boss1HarmfulAuras
            case 2: return boss2HarmfulAuras
            case 3: return boss3HarmfulAuras
            case 4: return boss4HarmfulAuras
            case 5: return boss5HarmfulAuras
            default: return []
            }
        }

        public mutating func setBossHarmfulAuras(_ list: [AuraEntry], index: Int) {
            switch index {
            case 1: boss1HarmfulAuras = list
            case 2: boss2HarmfulAuras = list
            case 3: boss3HarmfulAuras = list
            case 4: boss4HarmfulAuras = list
            case 5: boss5HarmfulAuras = list
            default: break
            }
        }
    }

    public struct SpellsListEntry: Sendable, Equatable {
        public var spellId: Int64
        public var index: Int
        public var name: String
        public var rank: Int?
        public var originalSpellId: Int64
        public var originalIndex: Int
        public var originalName: String
        public var originalRank: Int?

        public init(spellId: Int64, index: Int, name: String, rank: Int? = nil) {
            self.spellId = spellId; self.index = index; self.name = name; self.rank = rank
            originalSpellId = 0; originalIndex = 0; originalName = ""; originalRank = nil
        }

        public var isNew: Bool { originalSpellId == 0 }
        var isChanged: Bool { !isNew && (spellId != originalSpellId || index != originalIndex || name != originalName || rank != originalRank) }
    }

    public struct ItemsListEntry: Sendable, Equatable {
        public var itemId: Int64
        public var index: Int
        public var name: String
        public var originalItemId: Int64
        public var originalIndex: Int
        public var originalName: String

        public init(itemId: Int64, index: Int, name: String) {
            self.itemId = itemId; self.index = index; self.name = name
            originalItemId = 0; originalIndex = 0; originalName = ""
        }

        public var isNew: Bool { originalItemId == 0 }
        var isChanged: Bool { !isNew && (itemId != originalItemId || index != originalIndex || name != originalName) }
    }

    public struct Document: Sendable {
        public var fileURL: URL
        public var sourceText: String
        public var tableStart: Int
        public var tableEndExclusive: Int
        public var specs: [Int: SpecBlocks]
        public var spellsList: [SpellsListEntry]
        public var deletedSpellsListOriginalIds: Set<Int64> = []
        public var itemsList: [ItemsListEntry]
        public var deletedItemsListOriginalIds: Set<Int64> = []
        public var isModernFormat: Bool
    }

    // MARK: - Load & Parse

    public static func load(_ url: URL) throws -> Document {
        let source = try TextFile.read(url)
        return try parse(source: source, fileURL: url)
    }

    public static func parse(source: String, fileURL: URL) throws -> Document {
        let blocksAssign = AddonLuaNames.assignment(in: source, member: "ClassBlocks")
        guard let extracted = try LuaLiteParser.extract(source, blocksAssign) else {
            throw LuaStoreError("\(fileURL.lastPathComponent) 中未找到 \(blocksAssign)")
        }
        var specs: [Int: SpecBlocks] = [:]
        var modern = false
        for entry in extracted.table.entries {
            guard case .int(let specId)? = entry.key, case .table(let specTable) = entry.value else { continue }
            let (spec, specModern) = try parseSpec(specTable)
            modern = modern || specModern
            specs[Int(specId)] = spec
        }
        let spellsAssign = AddonLuaNames.assignment(in: source, member: "spellsList")
        let itemsAssign = AddonLuaNames.assignment(in: source, member: "itemsList")
        return Document(
            fileURL: fileURL,
            sourceText: source,
            tableStart: extracted.tableStart,
            tableEndExclusive: extracted.tableEndExclusive,
            specs: specs,
            spellsList: parseSpellsList(LuaLiteParser.extractAssignedTable(source, spellsAssign)),
            itemsList: parseItemsList(LuaLiteParser.extractAssignedTable(source, itemsAssign)),
            isModernFormat: modern
        )
    }

    static func parseSpellsList(_ table: LuaTable?) -> [SpellsListEntry] {
        guard let table else { return [] }
        var result: [SpellsListEntry] = []
        for entry in table.entries {
            guard case .int(let spellId)? = entry.key, case .table(let spell) = entry.value else { continue }
            let indexValue = spell.number("index")
            let name = spell.string("name")?.trimmed()
            guard let indexValue, indexValue > 0, indexValue <= Double(Int32.max), indexValue == indexValue.rounded(.towardZero),
                  let name, !name.isBlank else { continue }
            let rankValue = spell.number("Rank").flatMap { r -> Int? in
                r > 0 && r <= Double(Int32.max) && r == r.rounded(.towardZero) ? Int(r) : nil
            }
            var e = SpellsListEntry(spellId: spellId, index: Int(indexValue), name: name, rank: rankValue)
            e.originalSpellId = spellId
            e.originalIndex = Int(indexValue)
            e.originalName = name
            e.originalRank = rankValue
            result.append(e)
        }
        return result
    }

    static func parseItemsList(_ table: LuaTable?) -> [ItemsListEntry] {
        guard let table else { return [] }
        var result: [ItemsListEntry] = []
        for entry in table.entries {
            guard case .int(let itemId)? = entry.key, itemId > 0 else { continue }
            var index = 0
            var name: String?
            switch entry.value {
            case .string(let text):
                name = text.trimmed()
            case .table(let item):
                name = item.string("name")?.trimmed()
                if let n = item.number("index"), n > 0, n <= Double(Int32.max), n == n.rounded(.towardZero) {
                    index = Int(n)
                }
            default: break
            }
            guard let name, !name.isBlank else { continue }
            var e = ItemsListEntry(itemId: itemId, index: index, name: name)
            e.originalItemId = itemId
            e.originalIndex = index
            e.originalName = name
            result.append(e)
        }
        assignMissingItemsListIndices(&result)
        return result
    }

    static func assignMissingItemsListIndices(_ entries: inout [ItemsListEntry]) {
        var used = Set(entries.filter { $0.index > 0 }.map(\.index))
        var next = 1
        for i in entries.indices where entries[i].index <= 0 {
            while used.contains(next) { next += 1 }
            entries[i].index = next
            used.insert(next)
            next += 1
        }
    }

    static func parseSpec(_ spec: LuaTable) throws -> (SpecBlocks, Bool) {
        var result = SpecBlocks()
        let isModern = spec.table("states") != nil || spec.table("auras") != nil || spec.table("spells") != nil
            || spec.table("items") != nil || spec.table("group") != nil || spec.table("nameplates") != nil
            || spec.table("talents") != nil || spec.table("override") != nil || spec.table("equippedItems") != nil
            || spec.table("totems") != nil || spec.table("stats") != nil || spec.table("traits") != nil
            || spec.table("current") != nil || spec.table("usable") != nil
        if !isModern { return (result, false) }

        if let states = spec.table("states") {
            let hasEnglish = ClassStateCatalog.topCategories.contains { cat in
                guard let enCat = ClassStateCatalog.luaCategoryKey(cat) else { return false }
                return states.table(enCat) != nil
            }
            let hasLegacyChinese = stateCategories.contains { states.table($0) != nil }
            let nested = hasEnglish || hasLegacyChinese
            result.nestedStates = nested
            if hasEnglish {
                for category in stateCategories {
                    guard let enCat = ClassStateCatalog.luaCategoryKey(category),
                          let tbl = states.table(enCat) else { continue }
                    var target: [String] = []
                    for name in ClassStateCatalog.orderedNames(in: category) {
                        guard let enField = ClassStateCatalog.luaFieldKey(category: category, name: name) else { continue }
                        if tbl.bool(enField) == true {
                            target.append(name)
                        }
                    }
                    result.categorizedStates[category] = target
                }
                ClassStateCatalog.relocateRegionFields(&result.categorizedStates)
            } else if hasLegacyChinese {
                for category in stateCategories {
                    guard let list = states.table(category) else { continue }
                    var target = result.categorizedStates[category] ?? []
                    for item in list.ipairs() {
                        if case .string(let name) = item, !name.isBlank { target.append(ClassStateCatalog.normalizeName(name)) }
                    }
                    result.categorizedStates[category] = target
                }
                ClassStateCatalog.relocateRegionFields(&result.categorizedStates)
            } else {
                for item in states.ipairs() {
                    if case .string(let name) = item, !name.isBlank { result.flatStates.append(ClassStateCatalog.normalizeName(name)) }
                }
            }
        }

        if let auras = spec.table("auras") {
            let hasBoss = (1...5).contains { auras.table("boss\($0)") != nil }
            let nested = auras.table("player") != nil || auras.table("target") != nil || auras.table("focus") != nil || hasBoss
            if nested {
                if let player = auras.table("player") {
                    let helpful = player.table("helpful")
                    let harmful = player.table("harmful")
                    result.playerAuras = parseAuraList(helpful ?? (harmful == nil ? player : nil))
                    result.playerDebuffs = parsePlayerDebuffs(harmful)
                }
                if let target = auras.table("target") {
                    result.targetHarmfulAuras = parseAuraList(target.table("harmful"))
                    result.targetHelpfulAuras = parseAuraList(target.table("helpful"))
                }
                if let focus = auras.table("focus") {
                    result.focusHarmfulAuras = parseAuraList(focus.table("harmful"))
                    result.focusHelpfulAuras = parseAuraList(focus.table("helpful"))
                }
                for bossIdx in 1...5 {
                    if let boss = auras.table("boss\(bossIdx)") {
                        result.setBossHarmfulAuras(parseAuraList(boss.table("harmful")), index: bossIdx)
                    }
                }
            } else {
                result.playerAuras = parseAuraList(auras)
            }
        }

        if let spells = spec.table("spells") {
            for item in spells.ipairs() {
                guard case .table(let s) = item, let spellId = s.number("spellId") else { continue }
                result.spells.append(SpellEntry(
                    name: s.string("name")?.trimmed() ?? "",
                    spellId: Int64(spellId),
                    charge: s.bool("charge") == true,
                    showDuration: s.bool("showDuration") == true,
                    castCount: readEnabledCount(s, key: "castCount"),
                    forcedKnown: s.bool("forcedKnown") == true,
                    inSpellBook: s.bool("inSpellBook") == true,
                    useSpellName: s.bool("useSpellName") == true,
                    highPrecision: s.bool("highPrecision") == true
                ))
            }
        }

        if let talents = spec.table("talents") {
            for item in talents.ipairs() {
                guard case .table(let t) = item, let sid = t.number("spellId"), sid > 0 else { continue }
                result.talents.append(TalentEntry(spellId: Int64(sid), name: t.string("name")?.trimmed() ?? ""))
            }
        }

        if let overrides = spec.table("override") {
            result.overrides = try parseOverrides(overrides)
        }

        if let currentTable = spec.table("current") {
            result.current = try parseCurrentSpells(currentTable)
        }

        if let usable = spec.table("usable") {
            result.usable = try parseUsableSpells(usable)
        }

        if let tl = spec.bool("timeline") {
            result.timeline = tl
        }

        if let items = spec.table("items") {
            var parsedItems: [ItemEntry] = []
            for entry in items.entries {
                guard case .int(let itemId)? = entry.key, itemId > 0, case .table(let item) = entry.value else { continue }
                parsedItems.append(ItemEntry(
                    itemId: itemId,
                    name: item.string("name")?.trimmed() ?? "",
                    isEquipped: item.bool("isEquipped") == true,
                    highPrecision: item.bool("highPrecision") == true
                ))
            }
            parsedItems.sort { ($0.itemId ?? 0) < ($1.itemId ?? 0) }
            result.items = parsedItems
        }

        if let eq = spec.table("equippedItems") {
            result.equippedItems = parseEquippedItems(eq)
        }

        if let tt = spec.table("totems") {
            result.totems = parseTotems(tt)
        }

        if let st = spec.table("stats") {
            result.stats = parseStats(st)
        }

        if let tr = spec.table("traits") {
            let cfg = TraitsConfig(spent: tr.bool("spent") == true, ranks: tr.bool("ranks") == true)
            if cfg.hasAny { result.traits = cfg }
        }

        if let group = spec.table("group") {
            result.group = parseGroup(group)
        }

        if let np = spec.table("nameplates") {
            result.nameplates = NameplateBlocks(
                improvedGarrote: np.bool("improvedGarrote"),
                threat: np.bool("threat"),
                castSpell: np.bool("castSpell"),
                castCountdown: np.bool("castCountdown"),
                target: np.bool("target"),
                auras: parseAuraList(np.table("auras"))
            )
        } else {
            result.nameplates = NameplateBlocks()
        }

        return (result, true)
    }

    static func parseAuraList(_ table: LuaTable?) -> [AuraEntry] {
        guard let table else { return [] }
        var list: [AuraEntry] = []
        for item in table.ipairs() {
            guard case .table(let a) = item else { continue }
            var ids: [Int64] = []
            if let arr = a.table("spellIds") {
                for v in arr.ipairs() {
                    if case .number(let n) = v, n > 0 {
                        let id = Int64(n)
                        if !ids.contains(id) { ids.append(id) }
                    }
                }
            }
            let single = a.number("spellId").map { Int64($0) }
            list.append(AuraEntry(
                name: a.string("name")?.trimmed() ?? "",
                spellId: single,
                spellIds: ids,
                maxApps: readEnabledCount(a, key: "maxApps"),
                isPlayer: a.bool("isPlayer") == true,
                highPrecision: a.bool("highPrecision") == true
            ))
        }
        return list
    }

    static func parsePlayerDebuffs(_ table: LuaTable?) -> [Int: PlayerDebuffSlot] {
        guard let table else { return [:] }
        var slots: [Int: PlayerDebuffSlot] = [:]
        for rank in 1...PlayerDebuffLayout.slotCount {
            guard let entry = table.table(Int64(rank)) else { continue }
            let slot = PlayerDebuffSlot(
                remainingDuration: entry.bool(PlayerDebuffLayout.remainingDuration) == true,
                totalDurationTime: entry.bool(PlayerDebuffLayout.totalDuration) == true,
                isPlayer: entry.bool("isPlayer") == true
            )
            if !slot.isEmpty { slots[rank] = slot }
        }
        return slots
    }

    static func parseStats(_ table: LuaTable) -> Set<String> {
        var enabled = Set<String>()
        for def in PlayerStatLayout.allStats {
            if table.bool(def.key) == true {
                enabled.insert(def.key)
            }
        }
        return enabled
    }

    static func parseOverrides(_ table: LuaTable) throws -> [OverrideEntry] {
        var result: [OverrideEntry] = []
        for entry in table.entries {
            guard case .int(let originalId)? = entry.key, case .table(let cfg) = entry.value else {
                throw LuaStoreError("替换技必须以原始 ID 为键，值为配置表。")
            }
            var targets: [Int64?] = Array(repeating: nil, count: OverrideSpellLayout.targetCount)
            if let tTable = cfg.table("overrideSpellID") {
                for tEntry in tTable.entries {
                    guard case .int(let pos)? = tEntry.key,
                          (1...Int64(OverrideSpellLayout.targetCount)).contains(pos),
                          case .number(let n) = tEntry.value, n > 0, n == n.rounded(.towardZero) else {
                        throw LuaStoreError("替换技 \(originalId) 的目标 ID 或槽位无效。")
                    }
                    targets[Int(pos) - 1] = Int64(n)
                }
            }
            result.append(OverrideEntry(name: cfg.string("name")?.trimmed() ?? "", originalId: originalId, targetIds: targets))
        }
        result.sort { $0.originalId < $1.originalId }
        return result
    }

    static func parseCurrentSpells(_ table: LuaTable) throws -> [String] {
        var items: [String] = []
        for entry in table.entries {
            guard case .bool(true) = entry.value else { throw LuaStoreError("技能列队表的值必须为 true。") }
            switch entry.key {
            case .int(let id) where id > 0:
                items.append(String(id))
            case .string(let name) where !name.isBlank:
                items.append(name)
            default:
                throw LuaStoreError("技能列队键必须是正整数 ID 或非空技能名称。")
            }
        }
        return try CurrentSpellLayout.validate(items)
    }

    static func parseUsableSpells(_ table: LuaTable) throws -> [UsableSpellLayout.Entry] {
        var items: [UsableSpellLayout.Entry] = []
        for entry in table.entries {
            let insufficientPower: Bool
            switch entry.value {
            case .bool(true):
                insufficientPower = false
            case .table(let cfg):
                insufficientPower = cfg.bool("insufficientPower") == true
            default:
                throw LuaStoreError("技能可用表的值必须为 true 或包含 insufficientPower 的表。")
            }
            switch entry.key {
            case .int(let id) where id > 0:
                items.append(UsableSpellLayout.Entry(identifier: String(id), insufficientPower: insufficientPower))
            case .string(let name) where !name.isBlank:
                items.append(UsableSpellLayout.Entry(identifier: name, insufficientPower: insufficientPower))
            default:
                throw LuaStoreError("技能可用键必须是正整数 ID 或非空技能名称。")
            }
        }
        return try UsableSpellLayout.validate(items)
    }

    static func parseEquippedItems(_ table: LuaTable) -> [Int: EquippedItemSlot] {
        var slots: [Int: EquippedItemSlot] = [:]
        for slot in 1...EquippedItemLayout.slotCount {
            guard let entry = table.table(Int64(slot)) else { continue }
            let cfg = EquippedItemLayout.normalize(slot: slot, entry: EquippedItemSlot(
                itemId: entry.bool(EquippedItemLayout.itemId) == true,
                cooldown: entry.bool(EquippedItemLayout.cooldown) == true,
                itemType: entry.bool(EquippedItemLayout.itemType) == true,
                itemSubType: entry.bool(EquippedItemLayout.itemSubType) == true,
                setID: entry.bool(EquippedItemLayout.setId) == true,
                enchantInfo: entry.bool(EquippedItemLayout.enchantInfo) == true
            ))
            if !cfg.isEmpty { slots[slot] = cfg }
        }
        return slots
    }

    static func parseTotems(_ table: LuaTable) -> [Int: TotemSlot] {
        var slots: [Int: TotemSlot] = [:]
        for slot in 1...TotemLayout.slotCount {
            guard let entry = table.table(Int64(slot)) else { continue }
            let cfg = TotemSlot(
                haveTotem: entry.bool(TotemLayout.haveTotem) == true,
                spellID: entry.bool(TotemLayout.spellId) == true,
                duration: entry.bool(TotemLayout.duration) == true
            )
            if !cfg.isEmpty { slots[slot] = cfg }
        }
        return slots
    }

    static func parseGroup(_ group: LuaTable) -> GroupBlocks {
        let groupSwitch = group.bool("groupSwitch") ?? true
        var fields: [String] = []
        if let stateTable = group.table("state") {
            let legacyArray = stateTable.ipairs().compactMap { v -> String? in
                if case .string(let s) = v { return s }; return nil
            }
            if !legacyArray.isEmpty {
                fields = legacyArray
            } else {
                for f in GroupStateLayout.legacyFields where stateTable.bool(f) == true {
                    fields.append(f)
                }
            }
        } else {
            for f in GroupStateLayout.legacyFields where (group.number(f) ?? -1) >= 0 {
                fields.append(f)
            }
        }
        let normalizedState = GroupStateLayout.ensureRequired(fields)

        var auras: [GroupAuraEntry] = []
        if let auraTable = group.table("aura") {
            let sorted = auraTable.entries.sorted { a, b in
                let la = { () -> Int64 in if case .int(let n)? = a.key { return n }; return Int64.max }()
                let lb = { () -> Int64 in if case .int(let n)? = b.key { return n }; return Int64.max }()
                return la < lb
            }
            for entry in sorted {
                guard case .table(let a) = entry.value else { continue }
                var ids: [Int64] = []
                if let arr = a.table("spellIds") {
                    for v in arr.ipairs() {
                        if case .number(let n) = v, n > 0 {
                            let id = Int64(n)
                            if !ids.contains(id) { ids.append(id) }
                        }
                    }
                }
                auras.append(GroupAuraEntry(
                    name: a.string("name")?.trimmed() ?? "",
                    spellId: a.number("spellId").map { Int64($0) },
                    spellIds: ids,
                    maxApps: readEnabledCount(a, key: "maxApps"),
                    highPrecision: a.bool("highPrecision") == true
                ))
            }
        }

        var debuffs: [Int: GroupDebuffSlot] = [:]
        if let debuffsTable = group.table("debuffs") {
            for rank in 1...GroupStateLayout.debuffSlotCount {
                guard let entry = debuffsTable.table(Int64(rank)) else { continue }
                let slot = GroupDebuffSlot(
                    remainingDuration: entry.bool(PlayerDebuffLayout.remainingDuration) == true,
                    totalDurationTime: entry.bool(PlayerDebuffLayout.totalDuration) == true,
                    icon: entry.bool(PlayerDebuffLayout.icon) == true,
                    isPlayer: entry.bool("isPlayer") == true
                )
                if !slot.isEmpty { debuffs[rank] = slot }
            }
        } else if let stateTable = group.table("state") {
            let stateSet = Set(stateTable.ipairs().compactMap { v -> String? in
                if case .string(let s) = v { return s }; return nil
            })
            for rank in 1...GroupStateLayout.debuffSlotCount {
                if stateSet.contains(GroupStateLayout.legacyPlayerDebuffFields[rank - 1]) {
                    debuffs[rank] = GroupDebuffSlot(remainingDuration: false, totalDurationTime: true, icon: false, isPlayer: true)
                }
            }
        }

        return GroupBlocks(groupSwitch: groupSwitch, state: normalizedState, auras: auras, debuffs: debuffs)
    }

    private static func readEnabledCount(_ table: LuaTable, key: String) -> Int? {
        if table.bool(key) == true { return 1 }
        if let n = table.number(key), n > 0 { return Int(n) }
        return nil
    }

    // MARK: - Validation

    public static func validateTalents(_ entries: [TalentEntry]) throws {
        var ids = Set<Int64>()
        var names = Set<String>()
        for (idx, e) in entries.enumerated() {
            let label = "天赋第 \(idx + 1) 行"
            guard e.spellId > 0, ids.insert(e.spellId).inserted else {
                throw LuaStoreError("\(label)的法术 ID 必须是正整数且不能重复。")
            }
            let name = e.name.trimmed()
            guard !name.isEmpty else { throw LuaStoreError("\(label)的名称不能为空。") }
            guard names.insert(name).inserted else { throw LuaStoreError("\(label)的名称“\(name)”重复。") }
        }
    }

    public static func validateOverrides(_ entries: [OverrideEntry]) throws {
        var ids = Set<Int64>()
        var names = Set<String>()
        for (idx, e) in entries.enumerated() {
            let label = "替换技第 \(idx + 1) 行"
            guard e.originalId > 0, ids.insert(e.originalId).inserted else {
                throw LuaStoreError("\(label)的原始 ID 必须是正整数且不能重复。")
            }
            let name = e.name.trimmed()
            guard !name.isEmpty else { throw LuaStoreError("\(label)的名称不能为空。") }
            guard names.insert(name).inserted else { throw LuaStoreError("\(label)的名称“\(name)”重复。") }
            guard e.targetIds.count == OverrideSpellLayout.targetCount, e.targetIds.contains(where: { $0 != nil }) else {
                throw LuaStoreError("\(label)必须填写至少一个目标 ID。")
            }
            var targetSet = Set<Int64>()
            for t in e.targetIds {
                if let id = t, (id <= 0 || id == e.originalId || !targetSet.insert(id).inserted) {
                    throw LuaStoreError("\(label)的目标 ID 必须为正整数，不能重复或等于原始 ID。")
                }
            }
        }
    }

    // MARK: - Save & Serialization

    @discardableResult
    public static func save(_ document: Document) throws -> Document {
        guard document.isModernFormat else {
            throw LuaStoreError("当前文件仍是旧版稀疏索引 ClassBlocks，无法用图形编辑器保存。")
        }

        let isForever = AddonConventions.detectForever(fromFileName: document.fileURL.path) ?? false
        let classId = ClassNames.classId(forConfigFileName: document.fileURL.deletingPathExtension().lastPathComponent)
        for (specId, spec) in document.specs {
            try YonaguniConfigConverter.ensurePixelCapacity(
                spec: spec,
                label: "\(document.fileURL.lastPathComponent)[\(specId)]",
                supportsImprovedGarrote: NameplateStateLayout.supportsImprovedGarrote(isForever: isForever, classId: classId, specIndex: specId),
                supportsEncounterTimeline: EncounterTimelineStateLayout.isSupported(isForever: isForever),
                isForever: isForever
            )
        }

        var updated = try updateSpellsListEntries(document.sourceText, entries: document.spellsList, deleted: document.deletedSpellsListOriginalIds)
        updated = try updateItemsListEntries(updated, entries: document.itemsList, deleted: document.deletedItemsListOriginalIds)
        let blocksAssign = AddonLuaNames.assignment(in: updated, member: "ClassBlocks")
        guard let relocated = try LuaLiteParser.extract(updated, blocksAssign) else {
            throw LuaStoreError("保存前无法重新定位 \(blocksAssign) 表。")
        }
        let serialized = serializeClassBlocks(document.specs)
        updated = LuaLiteParser.replaceRange(in: updated, start: relocated.tableStart, endExclusive: relocated.tableEndExclusive, with: serialized)
        try AtomicFile.write(updated, to: document.fileURL, withBOM: false)

        var result = document
        result.sourceText = updated
        if let finalLoc = try LuaLiteParser.extract(updated, blocksAssign) {
            result.tableStart = finalLoc.tableStart
            result.tableEndExclusive = finalLoc.tableEndExclusive
        }
        result.spellsList = result.spellsList.map { e in
            var copy = e
            copy.originalSpellId = e.spellId; copy.originalIndex = e.index; copy.originalName = e.name; copy.originalRank = e.rank
            return copy
        }
        result.deletedSpellsListOriginalIds.removeAll()
        result.itemsList = result.itemsList.map { e in
            var copy = e
            copy.originalItemId = e.itemId; copy.originalIndex = e.index; copy.originalName = e.name
            return copy
        }
        result.deletedItemsListOriginalIds.removeAll()
        return result
    }

    public static func serializeClassBlocks(_ specs: [Int: SpecBlocks]) -> String {
        var sb = "{\n"
        for specId in specs.keys.sorted() {
            guard let spec = specs[specId] else { continue }
            sb += "    [\(specId)] = {\n"
            writeStates(&sb, spec)
            writeAuras(&sb, spec)
            writeSpells(&sb, spec.spells)
            writeTalents(&sb, spec.talents)
            writeOverrides(&sb, spec.overrides)
            writeCurrentSpells(&sb, spec.current)
            writeUsableSpells(&sb, spec.usable)
            if let tl = spec.timeline {
                sb += "        timeline = \(tl ? "true" : "false"),\n"
            }
            writeItems(&sb, spec.items)
            writeEquippedItems(&sb, spec.equippedItems)
            writeTotems(&sb, spec.totems)
            writeStats(&sb, spec.stats)
            writeTraits(&sb, spec.traits)
            if let group = spec.group { writeGroup(&sb, group) }
            writeNameplates(&sb, spec.nameplates ?? NameplateBlocks())
            sb += "    },\n"
        }
        sb += "}"
        return sb
    }

    private static func writeStates(_ sb: inout String, _ spec: SpecBlocks) {
        sb += "        states = {\n"
        if spec.nestedStates {
            for category in stateCategories {
                guard let enCat = ClassStateCatalog.luaCategoryKey(category) else { continue }
                let enabledSet = Set(spec.categorizedStates[category] ?? [])
                sb += "            \(enCat) = {\n"
                for name in ClassStateCatalog.orderedNames(in: category) {
                    guard let enField = ClassStateCatalog.luaFieldKey(category: category, name: name) else { continue }
                    let isOn = enabledSet.contains(name)
                    sb += "                \(enField) = \(isOn ? "true" : "false"),\n"
                }
                sb += "            },\n"
            }
        } else {
            for s in spec.flatStates {
                sb += "            \"\(escape(s))\",\n"
            }
        }
        sb += "        },\n"
    }

    private static func writeAuras(_ sb: inout String, _ spec: SpecBlocks) {
        let hasAny = !spec.playerAuras.isEmpty || !spec.playerDebuffs.isEmpty
            || !spec.targetHarmfulAuras.isEmpty || !spec.targetHelpfulAuras.isEmpty
            || !spec.focusHarmfulAuras.isEmpty || !spec.focusHelpfulAuras.isEmpty
            || (1...5).contains { !spec.bossHarmfulAuras(index: $0).isEmpty }
        guard hasAny else { return }
        sb += "        auras = {\n"
        if !spec.playerAuras.isEmpty || !spec.playerDebuffs.isEmpty {
            sb += "            player = {\n"
            if !spec.playerAuras.isEmpty {
                sb += "                helpful = {\n"
                writeAuraEntries(&sb, spec.playerAuras, indent: "                    ")
                sb += "                },\n"
            }
            if !spec.playerDebuffs.isEmpty {
                sb += "                harmful = {\n"
                let maxRank = spec.playerDebuffs.keys.max() ?? 0
                for rank in 1...maxRank {
                    let slot = spec.playerDebuffs[rank] ?? PlayerDebuffSlot()
                    var parts: [String] = []
                    if slot.remainingDuration { parts.append("remainingDuration = true") }
                    if slot.totalDurationTime { parts.append("totalDurationTime = true") }
                    if slot.isPlayer { parts.append("isPlayer = true") }
                    sb += parts.isEmpty ? "                    {},\n" : "                    { \(parts.joined(separator: ", ")) },\n"
                }
                sb += "                },\n"
            }
            sb += "            },\n"
        }
        if !spec.targetHarmfulAuras.isEmpty || !spec.targetHelpfulAuras.isEmpty {
            sb += "            target = {\n"
            if !spec.targetHarmfulAuras.isEmpty {
                sb += "                harmful = {\n"
                writeAuraEntries(&sb, spec.targetHarmfulAuras, indent: "                    ")
                sb += "                },\n"
            }
            if !spec.targetHelpfulAuras.isEmpty {
                sb += "                helpful = {\n"
                writeAuraEntries(&sb, spec.targetHelpfulAuras, indent: "                    ")
                sb += "                },\n"
            }
            sb += "            },\n"
        }
        if !spec.focusHarmfulAuras.isEmpty || !spec.focusHelpfulAuras.isEmpty {
            sb += "            focus = {\n"
            if !spec.focusHarmfulAuras.isEmpty {
                sb += "                harmful = {\n"
                writeAuraEntries(&sb, spec.focusHarmfulAuras, indent: "                    ")
                sb += "                },\n"
            }
            if !spec.focusHelpfulAuras.isEmpty {
                sb += "                helpful = {\n"
                writeAuraEntries(&sb, spec.focusHelpfulAuras, indent: "                    ")
                sb += "                },\n"
            }
            sb += "            },\n"
        }
        for bossIdx in 1...5 {
            let list = spec.bossHarmfulAuras(index: bossIdx)
            if !list.isEmpty {
                sb += "            boss\(bossIdx) = {\n                harmful = {\n"
                writeAuraEntries(&sb, list, indent: "                    ")
                sb += "                },\n            },\n"
            }
        }
        sb += "        },\n"
    }

    private static func writeAuraEntries(_ sb: inout String, _ list: [AuraEntry], indent: String) {
        for a in list {
            var parts: [String] = []
            if !a.name.isBlank { parts.append("name = \"\(escape(a.name.trimmed()))\"") }
            if let sid = a.spellId, sid > 0 { parts.append("spellId = \(sid)") }
            if !a.spellIds.isEmpty { parts.append("spellIds = { \(a.spellIds.map(String.init).joined(separator: ", ")) }") }
            if let m = a.maxApps, m > 0 { parts.append("maxApps = true") }
            if a.isPlayer { parts.append("isPlayer = true") }
            if a.highPrecision { parts.append("highPrecision = true") }
            sb += "\(indent){ \(parts.joined(separator: ", ")) },\n"
        }
    }

    private static func writeSpells(_ sb: inout String, _ spells: [SpellEntry]) {
        guard !spells.isEmpty else { return }
        sb += "        spells = {\n"
        for s in spells {
            var parts = ["name = \"\(escape(s.name.trimmed()))\"", "spellId = \(s.spellId)"]
            if s.charge { parts.append("charge = true") }
            if let cc = s.castCount, cc > 0 { parts.append("castCount = true") }
            if s.showDuration { parts.append("showDuration = true") }
            if s.forcedKnown { parts.append("forcedKnown = true") }
            if s.inSpellBook { parts.append("inSpellBook = true") }
            if s.useSpellName { parts.append("useSpellName = true") }
            if s.highPrecision { parts.append("highPrecision = true") }
            sb += "            { \(parts.joined(separator: ", ")) },\n"
        }
        sb += "        },\n"
    }

    private static func writeTalents(_ sb: inout String, _ talents: [TalentEntry]) {
        guard !talents.isEmpty else { return }
        sb += "        talents = {\n"
        for t in talents {
            sb += "            { spellId = \(t.spellId), name = \"\(escape(t.name.trimmed()))\" },\n"
        }
        sb += "        },\n"
    }

    private static func writeOverrides(_ sb: inout String, _ overrides: [OverrideEntry]) {
        guard !overrides.isEmpty else { return }
        sb += "        override = {\n"
        for o in overrides.sorted(by: { $0.originalId < $1.originalId }) {
            var targetParts: [String] = []
            for (idx, tid) in o.targetIds.enumerated() {
                if let tid { targetParts.append("[\(idx + 1)] = \(tid)") }
            }
            sb += "            [\(o.originalId)] = { name = \"\(escape(o.name.trimmed()))\", overrideSpellID = { \(targetParts.joined(separator: ", ")) } },\n"
        }
        sb += "        },\n"
    }

    private static func writeCurrentSpells(_ sb: inout String, _ current: [String]) {
        guard !current.isEmpty else { return }
        sb += "        current = {\n"
        for id in current {
            if CurrentSpellLayout.isId(id) {
                sb += "            [\(id)] = true,\n"
            } else {
                sb += "            [\"\(escape(id))\"] = true,\n"
            }
        }
        sb += "        },\n"
    }

    private static func writeUsableSpells(_ sb: inout String, _ usable: [UsableSpellLayout.Entry]) {
        guard !usable.isEmpty else { return }
        let sorted = (try? UsableSpellLayout.validate(usable)) ?? usable
        sb += "        usable = {\n"
        for entry in sorted {
            let key = UsableSpellLayout.isId(entry.identifier) ? entry.identifier : "\"\(escape(entry.identifier))\""
            if entry.insufficientPower {
                sb += "            [\(key)] = { insufficientPower = true },\n"
            } else {
                sb += "            [\(key)] = true,\n"
            }
        }
        sb += "        },\n"
    }

    private static func writeItems(_ sb: inout String, _ items: [ItemEntry]) {
        guard !items.isEmpty else { return }
        sb += "        items = {\n"
        for item in items.sorted(by: { ($0.itemId ?? 0) < ($1.itemId ?? 0) }) {
            guard let id = item.itemId, id > 0 else { continue }
            var parts = ["name = \"\(escape(item.name.trimmed()))\""]
            if item.isEquipped { parts.append("isEquipped = true") }
            if item.highPrecision { parts.append("highPrecision = true") }
            sb += "            [\(id)] = { \(parts.joined(separator: ", ")) },\n"
        }
        sb += "        },\n"
    }

    private static func writeEquippedItems(_ sb: inout String, _ slots: [Int: EquippedItemSlot]) {
        let ordered = slots.keys.filter { EquippedItemLayout.isValidSlot($0) }.sorted()
            .compactMap { slot -> (Int, EquippedItemSlot)? in
                let norm = EquippedItemLayout.normalize(slot: slot, entry: slots[slot]!)
                return norm.isEmpty ? nil : (slot, norm)
            }
        guard !ordered.isEmpty else { return }
        sb += "        equippedItems = {\n"
        for (slot, e) in ordered {
            var flags: [String] = []
            if e.itemId { flags.append("itemId = true") }
            if e.cooldown { flags.append("cooldown = true") }
            if e.itemType { flags.append("itemType = true") }
            if e.itemSubType { flags.append("itemSubType = true") }
            if e.setID { flags.append("setID = true") }
            if e.enchantInfo { flags.append("enchantInfo = true") }
            let pad = slot < 10 ? " " : ""
            sb += "            [\(slot)]\(pad) = { \(flags.joined(separator: ", ")) },\n"
        }
        sb += "        },\n"
    }

    private static func writeTotems(_ sb: inout String, _ slots: [Int: TotemSlot]) {
        let ordered = slots.keys.filter { TotemLayout.isValidSlot($0) }.sorted()
            .compactMap { slot -> (Int, TotemSlot)? in
                guard let entry = slots[slot], !entry.isEmpty else { return nil }
                return (slot, entry)
            }
        guard !ordered.isEmpty else { return }
        sb += "        totems = {\n"
        for (slot, e) in ordered {
            var flags: [String] = []
            if e.haveTotem { flags.append("haveTotem = true") }
            if e.spellID { flags.append("spellID = true") }
            if e.duration { flags.append("duration = true") }
            sb += "            [\(slot)] = { \(flags.joined(separator: ", ")) },\n"
        }
        sb += "        },\n"
    }

    private static func writeStats(_ sb: inout String, _ enabled: Set<String>) {
        let ordered = PlayerStatLayout.allStats.filter { enabled.contains($0.key) }
        guard !ordered.isEmpty else { return }
        sb += "        stats = {\n"
        for def in ordered {
            sb += "            \(def.key) = true,\n"
        }
        sb += "        },\n"
    }

    private static func writeTraits(_ sb: inout String, _ traits: TraitsConfig?) {
        guard let traits, traits.hasAny else { return }
        var flags: [String] = []
        if traits.spent { flags.append("spent = true") }
        if traits.ranks { flags.append("ranks = true") }
        sb += "        traits = { \(flags.joined(separator: ", ")) },\n"
    }

    private static func writeGroup(_ sb: inout String, _ group: GroupBlocks) {
        sb += "        group = {\n"
        sb += "            groupSwitch = \(group.groupSwitch ? "true" : "false"),\n"
        let enabledSet = Set(GroupStateLayout.ensureCurrentRequired(group.state))
        sb += "            state = {\n"
        for field in GroupStateLayout.supportedFields {
            sb += "                \(field) = \(enabledSet.contains(field) ? "true" : "false"),\n"
        }
        sb += "            },\n"
        if !group.auras.isEmpty {
            sb += "            aura = {\n"
            for (idx, a) in group.auras.enumerated() {
                var parts: [String] = []
                if !a.name.isBlank { parts.append("name = \"\(escape(a.name.trimmed()))\"") }
                if let sid = a.spellId, sid > 0 { parts.append("spellId = \(sid)") }
                if !a.spellIds.isEmpty { parts.append("spellIds = { \(a.spellIds.map(String.init).joined(separator: ", ")) }") }
                if let m = a.maxApps, m > 0 { parts.append("maxApps = true") }
                if a.highPrecision { parts.append("highPrecision = true") }
                sb += "                [\(idx + 1)] = { \(parts.joined(separator: ", ")) },\n"
            }
            sb += "            },\n"
        }
        if !group.debuffs.isEmpty {
            sb += "            debuffs = {\n"
            let maxRank = group.debuffs.keys.max() ?? 0
            for rank in 1...maxRank {
                let slot = group.debuffs[rank] ?? GroupDebuffSlot()
                var parts: [String] = []
                if slot.remainingDuration { parts.append("remainingDuration = true") }
                if slot.totalDurationTime { parts.append("totalDurationTime = true") }
                if slot.icon { parts.append("icon = true") }
                if slot.isPlayer { parts.append("isPlayer = true") }
                sb += parts.isEmpty ? "                {},\n" : "                { \(parts.joined(separator: ", ")) },\n"
            }
            sb += "            },\n"
        }
        sb += "        },\n"
    }

    private static func writeNameplates(_ sb: inout String, _ np: NameplateBlocks) {
        sb += "        nameplates = {\n"
        if let g = np.improvedGarrote { sb += "            improvedGarrote = \(g ? "true" : "false"),\n" }
        if let t = np.threat { sb += "            threat = \(t ? "true" : "false"),\n" }
        if let c = np.castSpell { sb += "            castSpell = \(c ? "true" : "false"),\n" }
        if let cd = np.castCountdown { sb += "            castCountdown = \(cd ? "true" : "false"),\n" }
        if let tgt = np.target { sb += "            target = \(tgt ? "true" : "false"),\n" }
        if !np.auras.isEmpty {
            sb += "            auras = {\n"
            writeAuraEntries(&sb, np.auras, indent: "                ")
            sb += "            },\n"
        }
        sb += "        },\n"
    }

    // MARK: - spellsList & itemsList 回写

    private static func updateSpellsListEntries(_ source: String, entries: [SpellsListEntry], deleted: Set<Int64>) throws -> String {
        let assign = AddonLuaNames.assignment(in: source, member: "spellsList")
        let hasChanges = !deleted.isEmpty || entries.contains { $0.isNew || $0.isChanged }
        guard hasChanges else { return source }
        guard let loc = try LuaLiteParser.extract(source, assign) else {
            throw LuaStoreError("当前文件中未找到 \(assign)，无法保存技能列表。")
        }
        let nl = source.contains("\r\n") ? "\r\n" : "\n"
        var sb = "{\(nl)"
        for e in entries.sorted(by: { ($0.index, $0.spellId) < ($1.index, $1.spellId) }) {
            var line = "    [\(e.spellId)] = { index = \(e.index), name = \"\(escape(e.name))\""
            if let r = e.rank { line += ", Rank = \(r)" }
            line += " },\(nl)"
            sb += line
        }
        sb += "}"
        return LuaLiteParser.replaceRange(in: source, start: loc.tableStart, endExclusive: loc.tableEndExclusive, with: sb)
    }

    private static func updateItemsListEntries(_ source: String, entries: [ItemsListEntry], deleted: Set<Int64>) throws -> String {
        let itemsAssign = AddonLuaNames.assignment(in: source, member: "itemsList")
        let spellsAssign = AddonLuaNames.assignment(in: source, member: "spellsList")
        let nl = source.contains("\r\n") ? "\r\n" : "\n"
        let hasChanges = !deleted.isEmpty || entries.contains { $0.isNew || $0.isChanged }
        if let loc = try LuaLiteParser.extract(source, itemsAssign) {
            guard hasChanges else { return source }
            return LuaLiteParser.replaceRange(in: source, start: loc.tableStart, endExclusive: loc.tableEndExclusive,
                                              with: serializeItemsListTable(entries, nl: nl))
        }
        guard !entries.isEmpty else { return source }
        guard let spellsLoc = try LuaLiteParser.extract(source, spellsAssign) else {
            throw LuaStoreError("当前文件中未找到 \(spellsAssign)，无法写入物品列表。")
        }
        let inserted = "\(nl)\(nl)\(itemsAssign) = \(serializeItemsListTable(entries, nl: nl))"
        return LuaLiteParser.replaceRange(in: source, start: spellsLoc.tableEndExclusive, endExclusive: spellsLoc.tableEndExclusive, with: inserted)
    }

    private static func serializeItemsListTable(_ entries: [ItemsListEntry], nl: String) -> String {
        var sb = "{\(nl)"
        for e in entries.sorted(by: { ($0.index, $0.itemId) < ($1.index, $1.itemId) }) {
            sb += "    [\(e.itemId)] = { index = \(e.index), name = \"\(escape(e.name))\" },\(nl)"
        }
        sb += "}"
        return sb
    }

    private static func escape(_ value: String) -> String {
        ClassMacrosStore.escape(value)
    }
}
