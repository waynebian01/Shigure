import Foundation

/// 随模块分发的职业配置与宏快照（Schema v4，对齐 Shigure-Forever 1.2.4.2）。
public struct ModuleDependencySnapshot: Sendable, Equatable {
    public static let currentSchemaVersion = 4

    public var schemaVersion = currentSchemaVersion
    public var classId = 0
    public var specId = 0
    public var config = ModuleConfigSnapshot()
    public var macros = ModuleMacrosSnapshot()

    public init() {}
}

public struct ModuleConfigSnapshot: Sendable, Equatable {
    public var spec = ModuleSpecSnapshot()
    public var spellsList: [ModuleSpellListEntrySnapshot] = []
    public var itemsList: [ModuleItemListEntrySnapshot] = []
    public init() {}
}

public struct ModuleSpecSnapshot: Sendable, Equatable {
    public var timeline: Bool?
    public var nestedStates = true
    public var flatStates: [String] = []
    public var categorizedStates: [String: [String]] = [:]
    public var items: [ModuleItemSnapshot] = []
    public var equippedItems: [Int: EquippedItemSlot] = [:]
    public var traits: TraitsConfig?
    public var playerAuras: [ModuleAuraSnapshot] = []
    public var playerDebuffs: [Int: PlayerDebuffSlot] = [:]
    public var targetHarmfulAuras: [ModuleAuraSnapshot] = []
    public var targetHelpfulAuras: [ModuleAuraSnapshot] = []
    public var focusHarmfulAuras: [ModuleAuraSnapshot] = []
    public var focusHelpfulAuras: [ModuleAuraSnapshot] = []
    public var boss1HarmfulAuras: [ModuleAuraSnapshot] = []
    public var boss2HarmfulAuras: [ModuleAuraSnapshot] = []
    public var boss3HarmfulAuras: [ModuleAuraSnapshot] = []
    public var boss4HarmfulAuras: [ModuleAuraSnapshot] = []
    public var boss5HarmfulAuras: [ModuleAuraSnapshot] = []
    public var spells: [ModuleSpellSnapshot] = []
    public var talents: [ModuleTalentSnapshot] = []
    public var overrides: [ModuleOverrideSnapshot] = []
    public var current: [String] = []
    public var usable: [UsableSpellLayout.Entry] = []
    public var group: ModuleGroupSnapshot?
    public var nameplates: ModuleNameplateSnapshot?

    public init() {}

    public func bossHarmfulAuras(index: Int) -> [ModuleAuraSnapshot] {
        switch index {
        case 1: return boss1HarmfulAuras
        case 2: return boss2HarmfulAuras
        case 3: return boss3HarmfulAuras
        case 4: return boss4HarmfulAuras
        case 5: return boss5HarmfulAuras
        default: return []
        }
    }

    public mutating func setBossHarmfulAuras(_ list: [ModuleAuraSnapshot], index: Int) {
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

public struct ModuleNameplateSnapshot: Sendable, Equatable {
    public var improvedGarrote: Bool?
    public var threat: Bool?
    public var castSpell: Bool?
    public var castCountdown: Bool?
    public var target: Bool?
    public var auras: [ModuleAuraSnapshot] = []

    public init(improvedGarrote: Bool? = nil, threat: Bool? = nil, castSpell: Bool? = nil,
                castCountdown: Bool? = nil, target: Bool? = nil, auras: [ModuleAuraSnapshot] = []) {
        self.improvedGarrote = improvedGarrote
        self.threat = threat
        self.castSpell = castSpell
        self.castCountdown = castCountdown
        self.target = target
        self.auras = auras
    }
}

public struct ModuleItemSnapshot: Sendable, Equatable {
    public var highPrecision = false
    public var itemId: Int64 = 0
    public var name = ""
    public var isEquipped = false

    public init(itemId: Int64 = 0, name: String = "", isEquipped: Bool = false, highPrecision: Bool = false) {
        self.itemId = itemId; self.name = name; self.isEquipped = isEquipped; self.highPrecision = highPrecision
    }
}

public struct ModuleAuraSnapshot: Sendable, Equatable {
    public var highPrecision = false
    public var name = ""
    public var spellId: Int64?
    public var spellIds: [Int64] = []
    public var maxApps: Int? {
        didSet { if let v = maxApps { maxApps = v > 0 ? 1 : nil } }
    }
    public var isPlayer = false

    public init(name: String = "", spellId: Int64? = nil, spellIds: [Int64] = [],
                maxApps: Int? = nil, isPlayer: Bool = false, highPrecision: Bool = false) {
        self.name = name; self.spellId = spellId; self.spellIds = spellIds
        self.maxApps = (maxApps ?? 0) > 0 ? 1 : nil
        self.isPlayer = isPlayer; self.highPrecision = highPrecision
    }
}

public struct ModuleTalentSnapshot: Sendable, Equatable {
    public var spellId: Int64 = 0
    public var name = ""
    public init(spellId: Int64 = 0, name: String = "") {
        self.spellId = spellId; self.name = name
    }
}

public struct ModuleOverrideSnapshot: Sendable, Equatable {
    public var name = ""
    public var originalId: Int64 = 0
    public var targetIds: [Int64?] = Array(repeating: nil, count: OverrideSpellLayout.targetCount)

    public init(name: String = "", originalId: Int64 = 0,
                targetIds: [Int64?] = Array(repeating: nil, count: OverrideSpellLayout.targetCount)) {
        self.name = name
        self.originalId = originalId
        var padded = targetIds
        while padded.count < OverrideSpellLayout.targetCount { padded.append(nil) }
        self.targetIds = Array(padded.prefix(OverrideSpellLayout.targetCount))
    }
}

public struct ModuleSpellSnapshot: Sendable, Equatable {
    public var highPrecision = false
    public var name = ""
    public var spellId: Int64 = 0
    public var charge = false
    public var showDuration = false
    public var castCount: Int? {
        didSet { if let v = castCount { castCount = v > 0 ? 1 : nil } }
    }
    public var forcedKnown = false
    public var inSpellBook = false
    public var useSpellName = false

    public init(name: String = "", spellId: Int64 = 0, charge: Bool = false, showDuration: Bool = false,
                castCount: Int? = nil, forcedKnown: Bool = false, inSpellBook: Bool = false,
                useSpellName: Bool = false, highPrecision: Bool = false) {
        self.name = name; self.spellId = spellId; self.charge = charge; self.showDuration = showDuration
        self.castCount = (castCount ?? 0) > 0 ? 1 : nil
        self.forcedKnown = forcedKnown; self.inSpellBook = inSpellBook
        self.useSpellName = useSpellName; self.highPrecision = highPrecision
    }
}

public struct ModuleSpellListEntrySnapshot: Sendable, Equatable {
    public var spellId: Int64 = 0
    public var index = 0
    public var rank: Int?
    public var name = ""
    public init(spellId: Int64 = 0, index: Int = 0, name: String = "", rank: Int? = nil) {
        self.spellId = spellId; self.index = index; self.name = name; self.rank = rank
    }
}

public struct ModuleItemListEntrySnapshot: Sendable, Equatable {
    public var itemId: Int64 = 0
    public var index = 0
    public var name = ""
    public init(itemId: Int64 = 0, index: Int = 0, name: String = "") {
        self.itemId = itemId; self.index = index; self.name = name
    }
}

public struct ModuleGroupSnapshot: Sendable, Equatable {
    public var state: [String] = []
    public var auras: [ModuleGroupAuraSnapshot] = []
    public var debuffs: [Int: GroupDebuffSlot] = [:]
    public init(state: [String] = [], auras: [ModuleGroupAuraSnapshot] = [], debuffs: [Int: GroupDebuffSlot] = [:]) {
        self.state = state; self.auras = auras; self.debuffs = debuffs
    }
}

public struct ModuleGroupAuraSnapshot: Sendable, Equatable {
    public var highPrecision = false
    public var name = ""
    public var spellId: Int64?
    public var spellIds: [Int64] = []
    public var maxApps: Int? {
        didSet { if let v = maxApps { maxApps = v > 0 ? 1 : nil } }
    }

    public init(name: String = "", spellId: Int64? = nil, spellIds: [Int64] = [],
                maxApps: Int? = nil, highPrecision: Bool = false) {
        self.name = name; self.spellId = spellId; self.spellIds = spellIds
        self.maxApps = (maxApps ?? 0) > 0 ? 1 : nil; self.highPrecision = highPrecision
    }
}

public struct ModuleMacrosSnapshot: Sendable, Equatable {
    public var dynamicCommon: [String] = []
    public var staticSpells: [ModuleMacroEntrySnapshot] = []
    public var specialSpells: [ModuleMacroEntrySnapshot] = []
    public init() {}
}

public struct ModuleMacroEntrySnapshot: Sendable, Equatable {
    public var text = ""
    public var comment: String?
    public init(text: String = "", comment: String? = nil) {
        self.text = text; self.comment = comment
    }
}
