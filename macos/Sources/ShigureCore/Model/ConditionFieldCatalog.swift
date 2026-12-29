import Foundation

public enum ConditionFieldType: Sendable, Equatable {
    case int, bool, string
}

public enum ConditionFieldCategory: String, Sendable, Equatable, CaseIterable {
    case state = "状态"
    case shigure = "Shigure"
    case aura = "光环"
    case spell = "冷却"
    case timeline = "时间轴"
    case equipped = "装备"
    case talent = "天赋"
    case nameplate = "姓名板"
    case dynamicUnit = "动态单位"
    case dynamicValue = "动态数值"
    case ruleRef = "规则"
}

public struct ConditionField: Sendable, Equatable, Identifiable, Hashable {
    public let name: String
    public let displayName: String
    public let type: ConditionFieldType
    public let category: ConditionFieldCategory
    public let classification: String?
    public let itemId: Int64?
    public let spellId: Int64?
    public var isCustom = false

    public var id: String { name }

    public init(name: String, displayName: String, type: ConditionFieldType, category: ConditionFieldCategory = .state,
                classification: String? = nil, itemId: Int64? = nil, spellId: Int64? = nil, isCustom: Bool = false) {
        self.name = name
        self.displayName = displayName
        self.type = type
        self.category = category
        self.classification = classification
        self.itemId = itemId
        self.spellId = spellId
        self.isCustom = isCustom
    }

    public static func == (lhs: ConditionField, rhs: ConditionField) -> Bool { lhs.name == rhs.name }
    public func hash(into hasher: inout Hasher) { hasher.combine(name) }
}

public struct ConditionSpell: Sendable, Identifiable, Hashable {
    public let spellId: Int64
    public let index: Int
    public let name: String
    public let rank: Int?
    public var id: Int64 { spellId }
    public var displayName: String {
        if let rank { return "\(name) (等级\(rank)) / \(spellId)" }
        return "\(name) / \(spellId)"
    }
}

public struct ConditionItem: Sendable, Identifiable, Hashable {
    public let itemId: Int64
    public let index: Int
    public let name: String
    public var id: Int64 { itemId }
    public var displayName: String { "\(name) / \(itemId)" }
}

public enum CooldownConditionClassifications {
    public static let spell = "技能"
    public static let item = "物品"
}

/// 从指定版本的 config 目录构建条件编辑器可选择的字段目录（支持 Retail / Forever 隔离）。
public struct ConditionFieldCatalog: Sendable {
    static let removedCastFields: Set<String> = ["施法", "目标施法", "焦点施法", "首领1施法", "首领2施法", "首领3施法", "首领4施法", "首领5施法"]
    static let nonAuraGroupFields: Set<String> = [
        "生命值", "当前生命值", "最大生命值", "治疗预估", "治疗吸收", "职责", "职业", "驱散",
        "魔法", "诅咒", "疾病", "中毒", "流血"
    ]

    public let config: ConfigService?
    public let paths: AppPaths
    public let version: GameVersion

    public init(paths: AppPaths, version: GameVersion = .retail) {
        self.init(paths: paths, version: version,
                  config: try? ConfigService.load(configDirectory: paths.configDirectory(for: version)))
    }

    public init(paths: AppPaths, version: GameVersion = .retail, config: ConfigService?) {
        self.paths = paths
        self.version = version
        self.config = config
    }

    public func fields(classId: Int?, specId: Int?) -> [ConditionField] {
        guard let config else { return [] }
        let effectiveSpecId = version.isForever ? (classId != nil ? 1 : nil) : specId
        var fields: [ConditionField] = []
        var seen = Set<String>()
        let stateConfig = config.buildStateConfig(classId: classId, specId: effectiveSpecId)

        func add(_ field: ConditionField) {
            if seen.insert(field.name).inserted { fields.append(field) }
        }

        // 内置公共字段
        add(ConditionField(name: BuiltinConditionFields.alwaysMatch, displayName: BuiltinConditionFields.alwaysMatch, type: .bool, category: .shigure))
        add(ConditionField(name: BuiltinConditionFields.volumeRecognition, displayName: BuiltinConditionFields.volumeRecognition, type: .int, category: .shigure))

        for (key, node) in stateConfig.entries {
            if key == "group" || key == "spells" || key == "auras" || key == "nameplates" || key == "traits" || key == "锚点" || (version.isForever && key == "专精") || Self.removedCastFields.contains(key) {
                continue
            }
            guard case .object(let field) = node, field.contains("step") else { continue }
            let classification = Self.readClassification(field) ?? ClassStateCatalog.classifyField(key)
            let itemId = JSONHelpers.getLong(field["itemId"]).flatMap { $0 > 0 ? $0 : nil }
            let spellId = JSONHelpers.getLong(field["spellId"]).flatMap { $0 > 0 ? $0 : nil }

            if itemId != nil || classification == ClassStateCatalog.categoryItem {
                let display = Self.readDisplayName(field) ?? key
                add(ConditionField(name: key, displayName: itemId.map { "\(display) / \($0)" } ?? display,
                                   type: Self.readType(field), category: .spell,
                                   classification: CooldownConditionClassifications.item, itemId: itemId))
                continue
            }
            if EncounterTimelineStateLayout.isField(key) {
                let slot = EncounterTimelineStateLayout.parseField(key)?.slot ?? 1
                add(ConditionField(name: key, displayName: key, type: .int, category: .timeline,
                                   classification: "时间轴\(slot)"))
                continue
            }
            if EquippedItemLayout.parseField(key) != nil {
                add(ConditionField(name: key, displayName: Self.readDisplayName(field) ?? key, type: .int,
                                   category: .equipped, classification: EquippedItemLayout.category))
                continue
            }
            if let parsedTotem = TotemLayout.parseField(key) {
                add(ConditionField(name: key, displayName: Self.readDisplayName(field) ?? key,
                                   type: parsedTotem.metric == TotemLayout.haveTotem ? .bool : .int,
                                   category: .state, classification: TotemLayout.category))
                continue
            }
            if let statDef = PlayerStatLayout.parseField(key) {
                add(ConditionField(name: key, displayName: Self.readDisplayName(field) ?? statDef.label,
                                   type: .int,
                                   category: .state, classification: PlayerStatLayout.category))
                continue
            }
            if key.hasPrefix("talent.") || TraitsLayout.isField(key) {
                let display = Self.readDisplayName(field) ?? key
                add(ConditionField(name: key, displayName: spellId.map { "\(display) / \($0)" } ?? display,
                                   type: .int, category: .talent, classification: "天赋", spellId: spellId))
                continue
            }
            if key.hasPrefix(OverrideSpellLayout.prefix) {
                let display = Self.readDisplayName(field) ?? key
                add(ConditionField(name: key, displayName: spellId.map { "\(display) / \($0)" } ?? display,
                                   type: .int, category: .state, classification: OverrideSpellLayout.category, spellId: spellId))
                continue
            }
            if key.hasPrefix(CurrentSpellLayout.prefix) {
                add(ConditionField(name: key, displayName: key, type: .bool, category: .state, classification: CurrentSpellLayout.category))
                continue
            }
            if key.hasPrefix(UsableSpellLayout.prefix) {
                add(ConditionField(name: key, displayName: key, type: .bool, category: .state, classification: UsableSpellLayout.category))
                continue
            }
            add(ConditionField(name: key, displayName: key, type: Self.readType(field), category: .state, classification: classification, itemId: itemId))
        }

        // 战斗总时间派生字段
        if seen.contains("战斗计时(秒)") {
            add(ConditionField(name: BuiltinConditionFields.totalCombatTimeSeconds, displayName: BuiltinConditionFields.totalCombatTimeSeconds,
                               type: .int, category: .state, classification: ClassStateCatalog.categorySpecial))
        }

        // 任意时间轴（Retail 时间轴启用时）
        if EncounterTimelineStateLayout.isSupported(isForever: version.isForever), seen.contains(EncounterTimelineStateLayout.spellIdField(slot: 1)) {
            add(ConditionField(name: EncounterTimelineStateLayout.anySpellIdField, displayName: "任意时间轴 技能ID",
                               type: .int, category: .timeline, classification: EncounterTimelineStateLayout.anyClassification))
            add(ConditionField(name: EncounterTimelineStateLayout.anyRemainingField, displayName: "任意时间轴 剩余时间",
                               type: .int, category: .timeline, classification: EncounterTimelineStateLayout.anyClassification))
        }

        // 姓名板映射 TTD 别名
        if stateConfig.object("nameplates") != nil {
            for alias in NameplateStateLayout.unitTtdAliases {
                add(ConditionField(name: alias.ttdField, displayName: alias.ttdField, type: .int,
                                   category: .state, classification: alias.classification))
            }
        }

        // 光环 + 自动派生 .exists
        if let auras = stateConfig.object("auras") {
            for (auraName, node) in auras.entries {
                guard case .object(let field) = node, field.contains("step") else { continue }
                let display = Self.readDisplayName(field) ?? auraName
                let spellId = JSONHelpers.getLong(field["spellId"])
                let cls = Self.readClassification(field) ?? Self.inferAuraClassification(auraName)
                add(ConditionField(name: "auras.\(auraName)",
                                   displayName: spellId.map { "\(display) / \($0)" } ?? display,
                                   type: Self.readType(field), category: .aura, classification: cls, spellId: spellId))
                if auraName.hasSuffix(".\(SpellFieldKey.auraValue)") {
                    let existsName = String(auraName.dropLast(SpellFieldKey.auraValue.count)) + SpellFieldKey.auraExists
                    add(ConditionField(name: "auras.\(existsName)",
                                       displayName: spellId.map { "\(display)存在 / \($0)" } ?? "\(display)存在",
                                       type: .int, category: .aura, classification: cls, spellId: spellId))
                }
            }
        }

        // 技能冷却
        if let spells = stateConfig.object("spells") {
            for (spellName, node) in spells.entries {
                guard case .object(let field) = node, field.contains("step") else { continue }
                let display = Self.readDisplayName(field) ?? spellName
                let spellId = JSONHelpers.getLong(field["spellId"])
                add(ConditionField(name: "spells.\(spellName)",
                                   displayName: spellId.map { "\(display) / \($0)" } ?? display,
                                   type: Self.readType(field), category: .spell,
                                   classification: CooldownConditionClassifications.spell, spellId: spellId))
            }
        }

        return fields
    }

    public func groupFields(classId: Int?, specId: Int?) -> [ConditionField] {
        guard let config else { return [] }
        let effectiveSpecId = version.isForever ? (classId != nil ? 1 : nil) : specId
        let stateConfig = config.buildStateConfig(classId: classId, specId: effectiveSpecId)
        guard let group = stateConfig.object("group") else { return [] }
        var fields: [ConditionField] = []
        var seen = Set<String>()
        func add(_ f: ConditionField) { if seen.insert(f.name).inserted { fields.append(f) } }

        if let hr = group.object("healthRow") {
            add(ConditionField(name: "生命值", displayName: "生命值", type: .int))
            if JSONHelpers.getBool(hr["health"]) == true { add(ConditionField(name: "当前生命值", displayName: "当前生命值", type: .int)) }
            if JSONHelpers.getBool(hr["healthMax"]) == true { add(ConditionField(name: "最大生命值", displayName: "最大生命值", type: .int)) }
            if JSONHelpers.getBool(hr["incomingHeals"]) == true { add(ConditionField(name: "治疗预估", displayName: "治疗预估", type: .int)) }
            if JSONHelpers.getBool(hr["healAbsorbs"]) == true { add(ConditionField(name: "治疗吸收", displayName: "治疗吸收", type: .int)) }
        }
        for (rawKey, node) in group.entries {
            if rawKey == "start" || rawKey == "num" || rawKey == "row" || rawKey == "healthRow" { continue }
            guard case .object(let field) = node, field.contains("step") else { continue }
            let key = GroupDispelCatalog.normalizeFieldName(rawKey)
            let display = Self.readDisplayName(field) ?? key
            let spellId = JSONHelpers.getLong(field["spellId"])
            add(ConditionField(name: key, displayName: spellId.map { "\(display) / \($0)" } ?? display,
                               type: Self.readType(field), spellId: spellId))
        }
        return fields
    }

    public func groupAuraFields(classId: Int?, specId: Int?) -> [ConditionField] {
        groupFields(classId: classId, specId: specId).filter { $0.name.hasPrefix("auras.") && $0.name.hasSuffix(".\(SpellFieldKey.auraValue)") }
    }

    public func nameplateAuraFields(classId: Int?, specId: Int?) -> [ConditionField] {
        guard let config else { return [] }
        let effectiveSpecId = version.isForever ? (classId != nil ? 1 : nil) : specId
        let stateConfig = config.buildStateConfig(classId: classId, specId: effectiveSpecId)
        guard let np = stateConfig.object("nameplates"), let arr = np.array("auras") else { return [] }
        var out: [ConditionField] = []
        for node in arr {
            guard case .object(let a) = node, let sid = JSONHelpers.getLong(a["spellId"]), sid > 0 else { continue }
            let name = JSONHelpers.getString(a["name"]) ?? "光环 \(sid)"
            out.append(ConditionField(name: SpellFieldKey.auraMember(spellId: sid, metric: SpellFieldKey.auraValue),
                                      displayName: "\(name) / \(sid)", type: .int, category: .nameplate, spellId: sid))
        }
        return out
    }

    public func hasNameplateTarget(classId: Int?, specId: Int?) -> Bool {
        guard let config else { return false }
        let effectiveSpecId = version.isForever ? (classId != nil ? 1 : nil) : specId
        let stateConfig = config.buildStateConfig(classId: classId, specId: effectiveSpecId)
        guard let np = stateConfig.object("nameplates"), let offset = JSONHelpers.getInt(np["targetOffset"]) else { return false }
        return offset > 0
    }

    public func auraAliasFieldNames(classId: Int?, specId: Int?, groupOnly: Bool) -> Set<String> {
        guard let config else { return [] }
        let effectiveSpecId = version.isForever ? (classId != nil ? 1 : nil) : specId
        var aliases = Set<String>()
        let stateConfig = config.buildStateConfig(classId: classId, specId: effectiveSpecId)
        func add(_ field: JSONObject, includeScope: Bool) {
            guard let canonical = JSONHelpers.getLong(field["spellId"]),
                  let metric = JSONHelpers.getString(field["metric"]), !metric.isBlank,
                  let ids = field.array("spellIds") else { return }
            let scope = JSONHelpers.getString(field["scope"]) ?? ""
            for node in ids {
                guard let alias = JSONHelpers.getLong(node), alias > 0, alias != canonical else { continue }
                let key = includeScope ? "auras.\(scope).\(alias).\(metric)" : "auras.\(alias).\(metric)"
                aliases.insert(key)
                if metric == SpellFieldKey.auraValue {
                    aliases.insert(includeScope ? "auras.\(scope).\(alias).\(SpellFieldKey.auraExists)" : "auras.\(alias).\(SpellFieldKey.auraExists)")
                }
            }
        }
        if !groupOnly, let auras = stateConfig.object("auras") {
            for (_, node) in auras.entries { if case .object(let f) = node { add(f, includeScope: true) } }
        }
        if groupOnly, let group = stateConfig.object("group") {
            for (name, node) in group.entries where name.hasPrefix("auras.") { if case .object(let f) = node { add(f, includeScope: false) } }
        }
        return aliases
    }

    public func conditionSpells(classId: Int?) -> [ConditionSpell] {
        guard let classId, let doc = try? ClassBlocksStore.load(paths.classLuaFile(classId: classId, isForever: version.isForever)) else { return [] }
        return doc.spellsList.filter { $0.spellId > 0 }.sorted { ($0.index, $0.spellId) < ($1.index, $1.spellId) }
            .map { ConditionSpell(spellId: $0.spellId, index: $0.index, name: $0.name, rank: $0.rank) }
    }

    public func conditionItems(classId: Int?) -> [ConditionItem] {
        guard let classId, let doc = try? ClassBlocksStore.load(paths.classLuaFile(classId: classId, isForever: version.isForever)) else { return [] }
        return doc.itemsList.filter { $0.itemId > 0 }.sorted { ($0.index, $0.itemId) < ($1.index, $1.itemId) }
            .map { ConditionItem(itemId: $0.itemId, index: $0.index, name: $0.name) }
    }

    static func readClassification(_ field: JSONObject) -> String? {
        guard let value = JSONHelpers.getString(field["category"])?.trimmed(), !value.isEmpty else { return nil }
        return value
    }

    static func readDisplayName(_ field: JSONObject) -> String? {
        guard let value = JSONHelpers.getString(field["displayName"])?.trimmed(), !value.isEmpty else { return nil }
        return value
    }

    static func inferAuraClassification(_ name: String) -> String {
        if name.hasPrefix("target.harmful") { return "目标减益" }
        if name.hasPrefix("target.helpful") { return "目标增益" }
        if name.hasPrefix("focus.harmful") { return "焦点减益" }
        if name.hasPrefix("focus.helpful") { return "焦点增益" }
        if name.hasPrefix("player.harmful") { return PlayerDebuffLayout.harmfulCategory }
        for i in 1...5 where name.hasPrefix("boss\(i).") { return "首领\(i)减益" }
        return "玩家"
    }

    static func readType(_ field: JSONObject) -> ConditionFieldType {
        switch JSONHelpers.getString(field["type"]) {
        case "bool": return .bool
        case "string": return .string
        default: return .int
        }
    }
}
