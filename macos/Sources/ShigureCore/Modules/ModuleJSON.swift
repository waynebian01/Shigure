import Foundation

/// 与 Windows Shigure-Forever (1.2.4.2) System.Text.Json 互认的 PascalCase 模块编解码。
/// 只读写当前格式（`Condition`、`Value`、单位号 `41–55`、`SubLogics`、`NumberArrays`、Schema v4 `Dependencies`），
/// 忽略未知历史字段，保存时不写出废弃字段。
public enum ModuleJSON {
    public static func decode(text: String, fileURL: URL? = nil) throws -> ModuleDefinition {
        try decode(text, fileURL: fileURL)
    }

    public static func encodeText(_ module: ModuleDefinition) -> String {
        encode(module)
    }

    public static func decode(_ text: String, fileURL: URL? = nil) throws -> ModuleDefinition {
        let obj = try JSONParser.parseObject(text)
        var m = ModuleDefinition()
        m.id = JSONHelpers.getString(obj["Id"]) ?? ""
        m.name = JSONHelpers.getString(obj["Name"]) ?? "新模块"
        m.author = JSONHelpers.getString(obj["Author"]) ?? ""
        m.recommendedTalent = JSONHelpers.getString(obj["RecommendedTalent"]) ?? ""
        m.version = JSONHelpers.getString(obj["Version"]) ?? ""
        m.fileURL = fileURL
        if let matchObj = obj.object("Match") { m.match = decodeMatch(matchObj) }
        if let arr = obj.array("Units") { m.units = arr.compactMap { if case .object(let o) = $0 { return decodeUnit(o) }; return nil } }
        if let arr = obj.array("Counts") { m.counts = arr.compactMap { if case .object(let o) = $0 { return decodeCount(o) }; return nil } }
        if let arr = obj.array("EnemyCounts") { m.enemyCounts = arr.compactMap { if case .object(let o) = $0 { return decodeEnemyCount(o) }; return nil } }
        if let arr = obj.array("AverageHealthFields") { m.averageHealthFields = arr.compactMap { if case .object(let o) = $0 { return decodeAverageHealth(o) }; return nil } }
        if let arr = obj.array("ValueAdjustments") { m.valueAdjustments = arr.compactMap { if case .object(let o) = $0 { return decodeAdjustment(o) }; return nil } }
        if let arr = obj.array("NumberArrays") { m.numberArrays = arr.compactMap { if case .object(let o) = $0 { return decodeNumberArray(o) }; return nil } }
        if let arr = obj.array("Rules") { m.rules = arr.compactMap { if case .object(let o) = $0 { return decodeRule(o) }; return nil } }
        if let arr = obj.array("SubLogics") { m.subLogics = arr.compactMap { if case .object(let o) = $0 { return decodeSubLogic(o) }; return nil } }
        if let dep = obj.object("Dependencies") { m.dependencies = decodeDependencies(dep) }
        ModuleNormalizer.normalize(&m)
        return m
    }

    public static func encode(_ module: ModuleDefinition) -> String {
        var obj = JSONObject()
        obj["Id"] = .string(module.id)
        obj["Name"] = .string(module.name)
        obj["Author"] = .string(module.author)
        obj["RecommendedTalent"] = .string(module.recommendedTalent)
        obj["Version"] = .string(module.version)
        obj["Match"] = .object(encodeMatch(module.match))
        obj["Units"] = .array(module.units.map { .object(encodeUnit($0)) })
        obj["Counts"] = .array(module.counts.map { .object(encodeCount($0)) })
        obj["EnemyCounts"] = .array(module.enemyCounts.map { .object(encodeEnemyCount($0)) })
        obj["AverageHealthFields"] = .array(module.averageHealthFields.map { .object(encodeAverageHealth($0)) })
        obj["ValueAdjustments"] = .array(module.valueAdjustments.map { .object(encodeAdjustment($0)) })
        obj["NumberArrays"] = .array(module.numberArrays.map { .object(encodeNumberArray($0)) })
        obj["Rules"] = .array(module.rules.map { .object(encodeRule($0)) })
        obj["SubLogics"] = .array(module.subLogics.map { .object(encodeSubLogic($0)) })
        if let dep = module.dependencies {
            obj["Dependencies"] = .object(encodeDependencies(dep))
        } else {
            obj["Dependencies"] = .null
        }
        return JSONWriter.indented(.object(obj))
    }

    // MARK: - Match

    private static func decodeMatch(_ obj: JSONObject) -> ModuleMatch {
        var m = ModuleMatch()
        m.classId = JSONHelpers.getInt(obj["ClassId"])
        m.specId = JSONHelpers.getInt(obj["SpecId"])
        m.partyType = JSONHelpers.getString(obj["PartyType"])
        m.heroTalent = JSONHelpers.getInt(obj["HeroTalent"])
        return m
    }

    private static func encodeMatch(_ m: ModuleMatch) -> JSONObject {
        var o = JSONObject()
        o["ClassId"] = m.classId.map { .int(Int64($0)) } ?? .null
        o["SpecId"] = m.specId.map { .int(Int64($0)) } ?? .null
        o["PartyType"] = m.partyType.map { .string($0) } ?? .null
        o["HeroTalent"] = m.heroTalent.map { .int(Int64($0)) } ?? .null
        return o
    }

    // MARK: - Filter Groups

    private static func decodeFilterGroups(_ arr: [JSONValue]?) -> [ModuleCountConditionGroup] {
        guard let arr else { return [] }
        return arr.compactMap { node -> ModuleCountConditionGroup? in
            guard case .object(let o) = node else { return nil }
            let mode = decodeGroupMode(o["Mode"])
            let conds: [ModuleCountCondition] = (o.array("Conditions") ?? []).compactMap { cNode -> ModuleCountCondition? in
                guard case .object(let c) = cNode else { return nil }
                return ModuleCountCondition(
                    enabled: c["Enabled"]?.boolValue ?? true,
                    field: decodeConditionField(c["Field"]),
                    auraSpellId: JSONHelpers.getLong(c["AuraSpellId"]),
                    comparison: decodeComparison(c["Comparison"]),
                    valueKind: decodeValueKind(c["ValueKind"]),
                    value: JSONHelpers.getDouble(c["Value"]) ?? 0,
                    valueField: JSONHelpers.getString(c["ValueField"])
                )
            }
            return ModuleCountConditionGroup(mode: mode, conditions: conds)
        }
    }

    private static func encodeFilterGroups(_ groups: [ModuleCountConditionGroup]) -> [JSONValue] {
        groups.map { g in
            var go = JSONObject()
            go["Mode"] = .int(g.mode == .all ? 0 : 1)
            go["Conditions"] = .array(g.conditions.map { c in
                var co = JSONObject()
                co["Enabled"] = .bool(c.enabled)
                co["Field"] = .int(Int64(c.field.rawValue))
                co["AuraSpellId"] = c.auraSpellId.map { .int($0) } ?? .null
                co["Comparison"] = .int(Int64(comparisonRawInt(c.comparison)))
                co["ValueKind"] = .int(Int64(valueKindRawInt(c.valueKind)))
                co["Value"] = c.value == c.value.rounded(.towardZero) ? .int(Int64(c.value)) : .double(c.value)
                co["ValueField"] = c.valueField.map { .string($0) } ?? .null
                return .object(co)
            })
            return .object(go)
        }
    }

    private static func decodeGroupMode(_ v: JSONValue?) -> CountConditionGroupMode {
        if let s = JSONHelpers.getString(v), let m = CountConditionGroupMode(rawValue: s) { return m }
        if let n = JSONHelpers.getInt(v) { return n == 1 ? .any : .all }
        return .all
    }

    private static func decodeConditionField(_ v: JSONValue?) -> CountConditionFieldKind {
        if let n = JSONHelpers.getInt(v), let f = CountConditionFieldKind(rawValue: n) { return f }
        if let s = JSONHelpers.getString(v) {
            switch s {
            case "Health": return .health
            case "HealingAbsorb": return .healingAbsorb
            case "Role": return .role
            case "Range": return .range
            case "Combat": return .combat
            case "Aura": return .aura
            case "Class": return .wowClass
            case "ImprovedGarrote": return .improvedGarrote
            case "Threat": return .threat
            case "CastSpell": return .castSpell
            case "CastCountdown": return .castCountdown
            case "DispelMagic": return .dispelMagic
            case "DispelCurse": return .dispelCurse
            case "DispelDisease": return .dispelDisease
            case "DispelPoison": return .dispelPoison
            case "DispelBleed": return .dispelBleed
            case "Target": return .target
            case "Assistable": return .assistable
            default: break
            }
        }
        return .health
    }

    private static func decodeComparison(_ v: JSONValue?) -> CountConditionComparisonKind {
        if let s = JSONHelpers.getString(v), let c = CountConditionComparisonKind(rawValue: s) { return c }
        switch JSONHelpers.getInt(v) ?? 0 {
        case 0: return .equal
        case 1: return .notEqual
        case 2: return .greaterThan
        case 3: return .lessThan
        case 4: return .greaterThanOrEqual
        case 5: return .lessThanOrEqual
        case 6: return .in
        case 7: return .notIn
        default: return .equal
        }
    }

    private static func comparisonRawInt(_ c: CountConditionComparisonKind) -> Int {
        switch c {
        case .equal: return 0
        case .notEqual: return 1
        case .greaterThan: return 2
        case .lessThan: return 3
        case .greaterThanOrEqual: return 4
        case .lessThanOrEqual: return 5
        case .in: return 6
        case .notIn: return 7
        }
    }

    private static func decodeValueKind(_ v: JSONValue?) -> CountConditionValueKind {
        if let s = JSONHelpers.getString(v), let k = CountConditionValueKind(rawValue: s) { return k }
        switch JSONHelpers.getInt(v) ?? 0 {
        case 1: return .stateField
        case 2: return .numberArray
        default: return .constant
        }
    }

    private static func valueKindRawInt(_ k: CountConditionValueKind) -> Int {
        switch k {
        case .constant: return 0
        case .stateField: return 1
        case .numberArray: return 2
        }
    }

    // MARK: - Units / Counts / EnemyCounts / AverageHealth / NumberArrays

    private static func decodeUnit(_ o: JSONObject) -> ModuleUnit {
        let targetField: UnitTargetFieldKind = {
            if let n = JSONHelpers.getInt(o["TargetField"]), let f = UnitTargetFieldKind(rawValue: n) { return f }
            if let s = JSONHelpers.getString(o["TargetField"]) {
                switch s {
                case "Health": return .health
                case "HealingAbsorb": return .healingAbsorb
                case "Role": return .role
                case "Aura": return .aura
                case "DispelMagic": return .dispelMagic
                case "DispelCurse": return .dispelCurse
                case "DispelDisease": return .dispelDisease
                case "DispelPoison": return .dispelPoison
                case "DispelBleed": return .dispelBleed
                default: break
                }
            }
            return .health
        }()
        let selMode: UnitSelectionMode = {
            if let s = JSONHelpers.getString(o["SelectionMode"]), let m = UnitSelectionMode(rawValue: s) { return m }
            switch JSONHelpers.getInt(o["SelectionMode"]) ?? 0 {
            case 1: return .highest
            case 2: return .ascending
            case 3: return .descending
            case 4: return .longest
            case 5: return .shortest
            default: return .lowest
            }
        }()
        return ModuleUnit(
            name: JSONHelpers.getString(o["Name"]) ?? "",
            valueName: JSONHelpers.getString(o["ValueName"]),
            filterGroups: decodeFilterGroups(o.array("FilterGroups")),
            targetField: targetField,
            selectionMode: selMode,
            targetAuraSpellId: JSONHelpers.getLong(o["TargetAuraSpellId"])
        )
    }

    private static func encodeUnit(_ u: ModuleUnit) -> JSONObject {
        var o = JSONObject()
        o["Name"] = .string(u.name)
        o["ValueName"] = u.valueName.map { .string($0) } ?? .null
        o["FilterGroups"] = .array(encodeFilterGroups(u.filterGroups))
        o["TargetField"] = .int(Int64(u.targetField.rawValue))
        let modeInt: Int = switch u.selectionMode {
        case .lowest: 0; case .highest: 1; case .ascending: 2; case .descending: 3; case .longest: 4; case .shortest: 5
        }
        o["SelectionMode"] = .int(Int64(modeInt))
        o["TargetAuraSpellId"] = u.targetAuraSpellId.map { .int($0) } ?? .null
        return o
    }

    private static func decodeCount(_ o: JSONObject) -> ModuleCountField {
        ModuleCountField(name: JSONHelpers.getString(o["Name"]) ?? "", filterGroups: decodeFilterGroups(o.array("FilterGroups")))
    }

    private static func encodeCount(_ c: ModuleCountField) -> JSONObject {
        var o = JSONObject()
        o["Name"] = .string(c.name)
        o["FilterGroups"] = .array(encodeFilterGroups(c.filterGroups))
        return o
    }

    private static func decodeEnemyCount(_ o: JSONObject) -> ModuleEnemyCountField {
        ModuleEnemyCountField(name: JSONHelpers.getString(o["Name"]) ?? "", filterGroups: decodeFilterGroups(o.array("FilterGroups")))
    }

    private static func encodeEnemyCount(_ c: ModuleEnemyCountField) -> JSONObject {
        var o = JSONObject()
        o["Name"] = .string(c.name)
        o["FilterGroups"] = .array(encodeFilterGroups(c.filterGroups))
        return o
    }

    private static func decodeAverageHealth(_ o: JSONObject) -> ModuleAverageHealthField {
        let target: AverageHealthTargetKind = {
            if let s = JSONHelpers.getString(o["Target"]), let t = AverageHealthTargetKind(rawValue: s) { return t }
            return (JSONHelpers.getInt(o["Target"]) ?? 0) == 1 ? .enemies : .allies
        }()
        return ModuleAverageHealthField(name: JSONHelpers.getString(o["Name"]) ?? "", target: target,
                                        filterGroups: decodeFilterGroups(o.array("FilterGroups")))
    }

    private static func encodeAverageHealth(_ f: ModuleAverageHealthField) -> JSONObject {
        var o = JSONObject()
        o["Name"] = .string(f.name)
        o["Target"] = .int(f.target == .enemies ? 1 : 0)
        o["FilterGroups"] = .array(encodeFilterGroups(f.filterGroups))
        return o
    }

    private static func decodeNumberArray(_ o: JSONObject) -> ModuleNumberArray {
        let kind: ModuleNumberArrayKind = {
            if let s = JSONHelpers.getString(o["Kind"]), let k = ModuleNumberArrayKind(rawValue: s.lowercased()) { return k }
            switch JSONHelpers.getInt(o["Kind"]) ?? 0 {
            case 1: return .boss
            case 2: return .map
            case 3: return .other
            case 4: return .raid
            default: return .spell
            }
        }()
        let numbers = (o.array("Numbers") ?? []).compactMap { JSONHelpers.getLong($0) }
        return ModuleNumberArray(name: JSONHelpers.getString(o["Name"]) ?? "", numbers: numbers, kind: kind)
    }

    private static func encodeNumberArray(_ a: ModuleNumberArray) -> JSONObject {
        var o = JSONObject()
        o["Name"] = .string(a.name)
        o["Numbers"] = .array(a.numbers.map { .int($0) })
        if a.kind != .spell { o["Kind"] = .string(a.kind.rawValue) }
        return o
    }

    // MARK: - ValueAdjustments

    private static func decodeAdjustment(_ o: JSONObject) -> ModuleValueAdjustment {
        var target: ModuleTeammateTarget?
        if let tObj = o.object("TeammateTarget") {
            let kind: ModuleTeammateTargetKind = {
                if let s = JSONHelpers.getString(tObj["Kind"]), let k = ModuleTeammateTargetKind(rawValue: s) { return k }
                switch JSONHelpers.getInt(tObj["Kind"]) ?? 0 {
                case 1: return .stateField
                case 2: return .dynamicUnit
                default: return .slot
                }
            }()
            target = ModuleTeammateTarget(kind: kind, slot: JSONHelpers.getInt(tObj["Slot"]),
                                          field: JSONHelpers.getString(tObj["Field"]),
                                          unitName: JSONHelpers.getString(tObj["UnitName"]))
        }
        return ModuleValueAdjustment(
            enabled: o["Enabled"]?.boolValue ?? true,
            condition: JSONHelpers.getString(o["Condition"]) ?? "",
            field: JSONHelpers.getString(o["Field"]) ?? "",
            operation: JSONHelpers.getString(o["Operation"]) ?? "+",
            value: JSONHelpers.getString(o["Value"]) ?? "0",
            isCustom: o["IsCustom"]?.boolValue ?? false,
            isCustomNumeric: o["IsCustomNumeric"]?.boolValue ?? false,
            isPostAdjustment: o["IsPostAdjustment"]?.boolValue ?? false,
            teammateTarget: target,
            formula: JSONHelpers.getString(o["Formula"]) ?? ""
        )
    }

    private static func encodeAdjustment(_ a: ModuleValueAdjustment) -> JSONObject {
        var o = JSONObject()
        o["Enabled"] = .bool(a.enabled)
        o["Condition"] = .string(a.condition)
        o["Field"] = .string(a.field)
        o["Operation"] = .string(a.operation)
        o["Value"] = .string(a.value)
        o["IsCustom"] = .bool(a.isCustom)
        if a.isCustomNumeric { o["IsCustomNumeric"] = .bool(true) }
        if a.isPostAdjustment { o["IsPostAdjustment"] = .bool(true) }
        if let t = a.teammateTarget {
            var to = JSONObject()
            let ki: Int = switch t.kind { case .slot: 0; case .stateField: 1; case .dynamicUnit: 2 }
            to["Kind"] = .int(Int64(ki))
            to["Slot"] = t.slot.map { .int(Int64($0)) } ?? .null
            to["Field"] = t.field.map { .string($0) } ?? .null
            to["UnitName"] = t.unitName.map { .string($0) } ?? .null
            o["TeammateTarget"] = .object(to)
        } else {
            o["TeammateTarget"] = .null
        }
        o["Formula"] = .string(a.formula)
        return o
    }

    // MARK: - Rules & SubLogics

    private static func decodeRule(_ o: JSONObject) -> ModuleRule {
        ModuleRule(
            id: JSONHelpers.getString(o["Id"]) ?? UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased(),
            enabled: o["Enabled"]?.boolValue ?? true,
            condition: JSONHelpers.getString(o["Condition"]) ?? "",
            comment: JSONHelpers.getString(o["Comment"]) ?? "",
            delayMs: JSONHelpers.getInt(o["DelayMs"]),
            logicDelayMs: JSONHelpers.getInt(o["LogicDelayMs"]),
            hitDelayMs: JSONHelpers.getInt(o["HitDelayMs"]),
            matchDelayMs: JSONHelpers.getInt(o["MatchDelayMs"]),
            continueLogic: o["ContinueLogic"]?.boolValue,
            unit: JSONHelpers.getInt(o["Unit"]),
            unitName: JSONHelpers.getString(o["UnitName"]),
            spell: JSONHelpers.getString(o["Spell"]) ?? "",
            callTargetId: JSONHelpers.getString(o["CallTargetId"]),
            callTargetName: JSONHelpers.getString(o["CallTargetName"]),
            macroCondition: JSONHelpers.getString(o["MacroCondition"]) ?? "",
            hotkey: JSONHelpers.getString(o["Hotkey"]) ?? ""
        )
    }

    private static func encodeRule(_ r: ModuleRule) -> JSONObject {
        var o = JSONObject()
        o["Id"] = .string(r.id)
        o["Enabled"] = .bool(r.enabled)
        o["Condition"] = .string(r.condition)
        o["Comment"] = .string(r.comment)
        o["DelayMs"] = r.delayMs.map { .int(Int64($0)) } ?? .null
        o["LogicDelayMs"] = r.logicDelayMs.map { .int(Int64($0)) } ?? .null
        o["HitDelayMs"] = r.hitDelayMs.map { .int(Int64($0)) } ?? .null
        o["MatchDelayMs"] = r.matchDelayMs.map { .int(Int64($0)) } ?? .null
        o["ContinueLogic"] = r.continueLogic.map { .bool($0) } ?? .null
        o["Unit"] = r.unit.map { .int(Int64($0)) } ?? .null
        o["UnitName"] = r.unitName.map { .string($0) } ?? .null
        o["Spell"] = .string(r.spell)
        o["CallTargetId"] = r.callTargetId.map { .string($0) } ?? .null
        o["CallTargetName"] = r.callTargetName.map { .string($0) } ?? .null
        o["MacroCondition"] = .string(r.macroCondition)
        o["Hotkey"] = .string(r.hotkey)
        return o
    }

    private static func decodeSubLogic(_ o: JSONObject) -> ModuleSubLogic {
        let rules = (o.array("Rules") ?? []).compactMap { node -> ModuleRule? in
            if case .object(let ro) = node { return decodeRule(ro) }
            return nil
        }
        return ModuleSubLogic(
            id: JSONHelpers.getString(o["Id"]) ?? UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased(),
            name: JSONHelpers.getString(o["Name"]) ?? "",
            rules: rules
        )
    }

    private static func encodeSubLogic(_ s: ModuleSubLogic) -> JSONObject {
        var o = JSONObject()
        o["Id"] = .string(s.id)
        o["Name"] = .string(s.name)
        o["Rules"] = .array(s.rules.map { .object(encodeRule($0)) })
        return o
    }

    // MARK: - Dependencies (Schema v4)

    private static func decodeDependencies(_ o: JSONObject) -> ModuleDependencySnapshot {
        var d = ModuleDependencySnapshot()
        d.schemaVersion = JSONHelpers.getInt(o["SchemaVersion"]) ?? 0
        d.classId = JSONHelpers.getInt(o["ClassId"]) ?? 0
        d.specId = JSONHelpers.getInt(o["SpecId"]) ?? 0
        if let c = o.object("Config") {
            if let s = c.object("Spec") { d.config.spec = decodeSpecSnapshot(s) }
            d.config.spellsList = (c.array("SpellsList") ?? []).compactMap { node in
                guard case .object(let e) = node else { return nil }
                return ModuleSpellListEntrySnapshot(spellId: JSONHelpers.getLong(e["SpellId"]) ?? 0,
                                                    index: JSONHelpers.getInt(e["Index"]) ?? 0,
                                                    name: JSONHelpers.getString(e["Name"]) ?? "",
                                                    rank: JSONHelpers.getInt(e["Rank"]))
            }
            d.config.itemsList = (c.array("ItemsList") ?? []).compactMap { node in
                guard case .object(let e) = node else { return nil }
                return ModuleItemListEntrySnapshot(itemId: JSONHelpers.getLong(e["ItemId"]) ?? 0,
                                                   index: JSONHelpers.getInt(e["Index"]) ?? 0,
                                                   name: JSONHelpers.getString(e["Name"]) ?? "")
            }
        }
        if let m = o.object("Macros") {
            d.macros.dynamicCommon = (m.array("DynamicCommon") ?? []).compactMap { JSONHelpers.getString($0) }
            d.macros.staticSpells = decodeMacroEntries(m.array("StaticSpells"))
            d.macros.specialSpells = decodeMacroEntries(m.array("SpecialSpells"))
        }
        return d
    }

    private static func decodeSpecSnapshot(_ s: JSONObject) -> ModuleSpecSnapshot {
        var spec = ModuleSpecSnapshot()
        spec.timeline = s["Timeline"]?.boolValue
        spec.nestedStates = s["NestedStates"]?.boolValue ?? true
        spec.flatStates = (s.array("FlatStates") ?? []).compactMap { JSONHelpers.getString($0) }
        if let cat = s.object("CategorizedStates") {
            for (k, v) in cat.entries {
                if case .array(let arr) = v { spec.categorizedStates[k] = arr.compactMap { JSONHelpers.getString($0) } }
            }
        }
        spec.items = (s.array("Items") ?? []).compactMap { node in
            guard case .object(let o) = node else { return nil }
            return ModuleItemSnapshot(itemId: JSONHelpers.getLong(o["ItemId"]) ?? 0,
                                      name: JSONHelpers.getString(o["Name"]) ?? "",
                                      isEquipped: o["IsEquipped"]?.boolValue ?? false,
                                      highPrecision: o["HighPrecision"]?.boolValue ?? false)
        }
        if let eq = s.object("EquippedItems") {
            for (k, v) in eq.entries {
                guard let slot = Int(k), case .object(let o) = v else { continue }
                spec.equippedItems[slot] = EquippedItemSlot(
                    itemId: o["ItemId"]?.boolValue ?? false,
                    cooldown: o["Cooldown"]?.boolValue ?? false,
                    itemType: o["ItemType"]?.boolValue ?? false,
                    itemSubType: o["ItemSubType"]?.boolValue ?? false,
                    setID: o["SetId"]?.boolValue ?? false,
                    enchantInfo: o["EnchantInfo"]?.boolValue ?? false
                )
            }
        }
        if let tr = s.object("Traits") {
            let cfg = TraitsConfig(spent: tr["Spent"]?.boolValue ?? false, ranks: tr["Ranks"]?.boolValue ?? false)
            if cfg.hasAny { spec.traits = cfg }
        }
        spec.playerAuras = decodeAuraSnapshots(s.array("PlayerAuras"))
        if let pd = s.object("PlayerDebuffs") {
            for (k, v) in pd.entries {
                guard let rank = Int(k), case .object(let o) = v else { continue }
                spec.playerDebuffs[rank] = PlayerDebuffSlot(
                    remainingDuration: o["RemainingDuration"]?.boolValue ?? false,
                    totalDurationTime: o["TotalDurationTime"]?.boolValue ?? false,
                    isPlayer: o["IsPlayer"]?.boolValue ?? false
                )
            }
        }
        spec.targetHarmfulAuras = decodeAuraSnapshots(s.array("TargetHarmfulAuras"))
        spec.targetHelpfulAuras = decodeAuraSnapshots(s.array("TargetHelpfulAuras"))
        spec.focusHarmfulAuras = decodeAuraSnapshots(s.array("FocusHarmfulAuras"))
        spec.focusHelpfulAuras = decodeAuraSnapshots(s.array("FocusHelpfulAuras"))
        spec.boss1HarmfulAuras = decodeAuraSnapshots(s.array("Boss1HarmfulAuras"))
        spec.boss2HarmfulAuras = decodeAuraSnapshots(s.array("Boss2HarmfulAuras"))
        spec.boss3HarmfulAuras = decodeAuraSnapshots(s.array("Boss3HarmfulAuras"))
        spec.boss4HarmfulAuras = decodeAuraSnapshots(s.array("Boss4HarmfulAuras"))
        spec.boss5HarmfulAuras = decodeAuraSnapshots(s.array("Boss5HarmfulAuras"))
        spec.spells = (s.array("Spells") ?? []).compactMap { node in
            guard case .object(let o) = node else { return nil }
            return ModuleSpellSnapshot(
                name: JSONHelpers.getString(o["Name"]) ?? "",
                spellId: JSONHelpers.getLong(o["SpellId"]) ?? 0,
                charge: o["Charge"]?.boolValue ?? false,
                showDuration: o["ShowDuration"]?.boolValue ?? false,
                castCount: JSONHelpers.getInt(o["CastCount"]),
                forcedKnown: o["ForcedKnown"]?.boolValue ?? false,
                inSpellBook: o["InSpellBook"]?.boolValue ?? false,
                useSpellName: o["UseSpellName"]?.boolValue ?? false,
                highPrecision: o["HighPrecision"]?.boolValue ?? false
            )
        }
        spec.talents = (s.array("Talents") ?? []).compactMap { node in
            guard case .object(let o) = node else { return nil }
            return ModuleTalentSnapshot(spellId: JSONHelpers.getLong(o["SpellId"]) ?? 0,
                                        name: JSONHelpers.getString(o["Name"]) ?? "")
        }
        spec.overrides = (s.array("Overrides") ?? []).compactMap { node in
            guard case .object(let o) = node else { return nil }
            let targets: [Int64?] = (o.array("TargetIds") ?? []).map { JSONHelpers.getLong($0) }
            return ModuleOverrideSnapshot(name: JSONHelpers.getString(o["Name"]) ?? "",
                                          originalId: JSONHelpers.getLong(o["OriginalId"]) ?? 0,
                                          targetIds: targets)
        }
        spec.current = (s.array("Current") ?? []).compactMap { JSONHelpers.getString($0) }
        spec.usable = (s.array("Usable") ?? []).compactMap { node -> UsableSpellLayout.Entry? in
            guard case .object(let u) = node, let id = JSONHelpers.getString(u["Identifier"]), !id.isEmpty else { return nil }
            return UsableSpellLayout.Entry(identifier: id, insufficientPower: u["InsufficientPower"]?.boolValue ?? false)
        }
        if let g = s.object("Group") {
            let state = (g.array("State") ?? []).compactMap { JSONHelpers.getString($0) }
            let auras = (g.array("Auras") ?? []).compactMap { node -> ModuleGroupAuraSnapshot? in
                guard case .object(let o) = node else { return nil }
                return ModuleGroupAuraSnapshot(
                    name: JSONHelpers.getString(o["Name"]) ?? "",
                    spellId: JSONHelpers.getLong(o["SpellId"]),
                    spellIds: (o.array("SpellIds") ?? []).compactMap { JSONHelpers.getLong($0) },
                    maxApps: JSONHelpers.getInt(o["MaxApps"]),
                    highPrecision: o["HighPrecision"]?.boolValue ?? false
                )
            }
            var debuffs: [Int: GroupDebuffSlot] = [:]
            if let gd = g.object("Debuffs") {
                for (k, v) in gd.entries {
                    guard let rank = Int(k), case .object(let o) = v else { continue }
                    debuffs[rank] = GroupDebuffSlot(
                        remainingDuration: o["RemainingDuration"]?.boolValue ?? false,
                        totalDurationTime: o["TotalDurationTime"]?.boolValue ?? false,
                        icon: o["Icon"]?.boolValue ?? false,
                        isPlayer: o["IsPlayer"]?.boolValue ?? false
                    )
                }
            }
            spec.group = ModuleGroupSnapshot(state: state, auras: auras, debuffs: debuffs)
        }
        if let np = s.object("Nameplates") {
            spec.nameplates = ModuleNameplateSnapshot(
                improvedGarrote: np["ImprovedGarrote"]?.boolValue,
                threat: np["Threat"]?.boolValue,
                castSpell: np["CastSpell"]?.boolValue,
                castCountdown: np["CastCountdown"]?.boolValue,
                target: np["Target"]?.boolValue,
                auras: decodeAuraSnapshots(np.array("Auras"))
            )
        }
        return spec
    }

    private static func decodeAuraSnapshots(_ arr: [JSONValue]?) -> [ModuleAuraSnapshot] {
        (arr ?? []).compactMap { node in
            guard case .object(let o) = node else { return nil }
            return ModuleAuraSnapshot(
                name: JSONHelpers.getString(o["Name"]) ?? "",
                spellId: JSONHelpers.getLong(o["SpellId"]),
                spellIds: (o.array("SpellIds") ?? []).compactMap { JSONHelpers.getLong($0) },
                maxApps: JSONHelpers.getInt(o["MaxApps"]),
                isPlayer: o["IsPlayer"]?.boolValue ?? false,
                highPrecision: o["HighPrecision"]?.boolValue ?? false
            )
        }
    }

    private static func decodeMacroEntries(_ arr: [JSONValue]?) -> [ModuleMacroEntrySnapshot] {
        (arr ?? []).compactMap { node in
            guard case .object(let o) = node else { return nil }
            return ModuleMacroEntrySnapshot(text: JSONHelpers.getString(o["Text"]) ?? "", comment: JSONHelpers.getString(o["Comment"]))
        }
    }

    private static func encodeDependencies(_ d: ModuleDependencySnapshot) -> JSONObject {
        var o = JSONObject()
        o["SchemaVersion"] = .int(Int64(d.schemaVersion))
        o["ClassId"] = .int(Int64(d.classId))
        o["SpecId"] = .int(Int64(d.specId))

        var cfg = JSONObject()
        cfg["Spec"] = .object(encodeSpecSnapshot(d.config.spec))
        cfg["SpellsList"] = .array(d.config.spellsList.map { s in
            var so = JSONObject()
            so["SpellId"] = .int(s.spellId); so["Index"] = .int(Int64(s.index))
            so["Rank"] = s.rank.map { .int(Int64($0)) } ?? .null
            so["Name"] = .string(s.name)
            return .object(so)
        })
        cfg["ItemsList"] = .array(d.config.itemsList.map { i in
            var io = JSONObject()
            io["ItemId"] = .int(i.itemId); io["Index"] = .int(Int64(i.index)); io["Name"] = .string(i.name)
            return .object(io)
        })
        o["Config"] = .object(cfg)

        var mac = JSONObject()
        mac["DynamicCommon"] = .array(d.macros.dynamicCommon.map { .string($0) })
        mac["StaticSpells"] = .array(encodeMacroEntries(d.macros.staticSpells))
        mac["SpecialSpells"] = .array(encodeMacroEntries(d.macros.specialSpells))
        o["Macros"] = .object(mac)
        return o
    }

    private static func encodeSpecSnapshot(_ s: ModuleSpecSnapshot) -> JSONObject {
        var o = JSONObject()
        o["Timeline"] = s.timeline.map { .bool($0) } ?? .null
        o["NestedStates"] = .bool(s.nestedStates)
        o["FlatStates"] = .array(s.flatStates.map { .string($0) })
        var cats = JSONObject()
        for k in ClassStateCatalog.topCategories {
            if let list = s.categorizedStates[k] { cats[k] = .array(list.map { .string($0) }) }
        }
        for k in s.categorizedStates.keys.sorted() where !cats.contains(k) {
            cats[k] = .array((s.categorizedStates[k] ?? []).map { .string($0) })
        }
        o["CategorizedStates"] = .object(cats)
        o["Items"] = .array(s.items.map { i in
            var io = JSONObject()
            io["HighPrecision"] = .bool(i.highPrecision); io["ItemId"] = .int(i.itemId)
            io["Name"] = .string(i.name); io["IsEquipped"] = .bool(i.isEquipped)
            return .object(io)
        })
        var eq = JSONObject()
        for slot in s.equippedItems.keys.sorted() {
            let e = s.equippedItems[slot]!
            var eo = JSONObject()
            eo["ItemId"] = .bool(e.itemId); eo["Cooldown"] = .bool(e.cooldown)
            eo["ItemType"] = .bool(e.itemType); eo["ItemSubType"] = .bool(e.itemSubType)
            eo["SetId"] = .bool(e.setID); eo["EnchantInfo"] = .bool(e.enchantInfo)
            eq[String(slot)] = .object(eo)
        }
        o["EquippedItems"] = .object(eq)
        if let tr = s.traits {
            var to = JSONObject(); to["Spent"] = .bool(tr.spent); to["Ranks"] = .bool(tr.ranks)
            o["Traits"] = .object(to)
        } else { o["Traits"] = .null }
        o["PlayerAuras"] = .array(encodeAuraSnapshots(s.playerAuras))
        var pd = JSONObject()
        for rank in s.playerDebuffs.keys.sorted() {
            let d = s.playerDebuffs[rank]!
            var po = JSONObject()
            po["RemainingDuration"] = .bool(d.remainingDuration)
            po["TotalDurationTime"] = .bool(d.totalDurationTime)
            po["IsPlayer"] = .bool(d.isPlayer)
            pd[String(rank)] = .object(po)
        }
        o["PlayerDebuffs"] = .object(pd)
        o["TargetHarmfulAuras"] = .array(encodeAuraSnapshots(s.targetHarmfulAuras))
        o["TargetHelpfulAuras"] = .array(encodeAuraSnapshots(s.targetHelpfulAuras))
        o["FocusHarmfulAuras"] = .array(encodeAuraSnapshots(s.focusHarmfulAuras))
        o["FocusHelpfulAuras"] = .array(encodeAuraSnapshots(s.focusHelpfulAuras))
        o["Boss1HarmfulAuras"] = .array(encodeAuraSnapshots(s.boss1HarmfulAuras))
        o["Boss2HarmfulAuras"] = .array(encodeAuraSnapshots(s.boss2HarmfulAuras))
        o["Boss3HarmfulAuras"] = .array(encodeAuraSnapshots(s.boss3HarmfulAuras))
        o["Boss4HarmfulAuras"] = .array(encodeAuraSnapshots(s.boss4HarmfulAuras))
        o["Boss5HarmfulAuras"] = .array(encodeAuraSnapshots(s.boss5HarmfulAuras))
        o["Spells"] = .array(s.spells.map { sp in
            var so = JSONObject()
            so["HighPrecision"] = .bool(sp.highPrecision); so["Name"] = .string(sp.name)
            so["SpellId"] = .int(sp.spellId); so["Charge"] = .bool(sp.charge)
            so["ShowDuration"] = .bool(sp.showDuration)
            so["CastCount"] = sp.castCount.map { .int(Int64($0)) } ?? .null
            so["ForcedKnown"] = .bool(sp.forcedKnown); so["InSpellBook"] = .bool(sp.inSpellBook)
            so["UseSpellName"] = .bool(sp.useSpellName)
            return .object(so)
        })
        o["Talents"] = .array(s.talents.map { t in
            var to = JSONObject(); to["SpellId"] = .int(t.spellId); to["Name"] = .string(t.name)
            return .object(to)
        })
        o["Overrides"] = .array(s.overrides.map { ov in
            var oo = JSONObject()
            oo["Name"] = .string(ov.name); oo["OriginalId"] = .int(ov.originalId)
            oo["TargetIds"] = .array(ov.targetIds.map { $0.map { .int($0) } ?? .null })
            return .object(oo)
        })
        o["Current"] = .array(s.current.map { .string($0) })
        if !s.usable.isEmpty {
            o["Usable"] = .array(s.usable.map { entry in
                var uo = JSONObject()
                uo["Identifier"] = .string(entry.identifier)
                uo["InsufficientPower"] = .bool(entry.insufficientPower)
                return .object(uo)
            })
        }
        if let g = s.group {
            var go = JSONObject()
            go["State"] = .array(g.state.map { .string($0) })
            go["Auras"] = .array(g.auras.map { a in
                var ao = JSONObject()
                ao["HighPrecision"] = .bool(a.highPrecision); ao["Name"] = .string(a.name)
                ao["SpellId"] = a.spellId.map { .int($0) } ?? .null
                ao["SpellIds"] = .array(a.spellIds.map { .int($0) })
                ao["MaxApps"] = a.maxApps.map { .int(Int64($0)) } ?? .null
                return .object(ao)
            })
            var gd = JSONObject()
            for rank in g.debuffs.keys.sorted() {
                let d = g.debuffs[rank]!
                var doObj = JSONObject()
                doObj["RemainingDuration"] = .bool(d.remainingDuration)
                doObj["TotalDurationTime"] = .bool(d.totalDurationTime)
                doObj["Icon"] = .bool(d.icon); doObj["IsPlayer"] = .bool(d.isPlayer)
                gd[String(rank)] = .object(doObj)
            }
            go["Debuffs"] = .object(gd)
            o["Group"] = .object(go)
        } else { o["Group"] = .null }
        if let np = s.nameplates {
            var no = JSONObject()
            no["ImprovedGarrote"] = np.improvedGarrote.map { .bool($0) } ?? .null
            no["Threat"] = np.threat.map { .bool($0) } ?? .null
            no["CastSpell"] = np.castSpell.map { .bool($0) } ?? .null
            no["CastCountdown"] = np.castCountdown.map { .bool($0) } ?? .null
            no["Target"] = np.target.map { .bool($0) } ?? .null
            no["Auras"] = .array(encodeAuraSnapshots(np.auras))
            o["Nameplates"] = .object(no)
        } else { o["Nameplates"] = .null }
        return o
    }

    private static func encodeAuraSnapshots(_ list: [ModuleAuraSnapshot]) -> [JSONValue] {
        list.map { a in
            var ao = JSONObject()
            ao["HighPrecision"] = .bool(a.highPrecision); ao["Name"] = .string(a.name)
            ao["SpellId"] = a.spellId.map { .int($0) } ?? .null
            ao["SpellIds"] = .array(a.spellIds.map { .int($0) })
            ao["MaxApps"] = a.maxApps.map { .int(Int64($0)) } ?? .null
            ao["IsPlayer"] = .bool(a.isPlayer)
            return .object(ao)
        }
    }

    private static func encodeMacroEntries(_ list: [ModuleMacroEntrySnapshot]) -> [JSONValue] {
        list.map { e in
            var eo = JSONObject()
            eo["Text"] = .string(e.text)
            eo["Comment"] = e.comment.map { .string($0) } ?? .null
            return .object(eo)
        }
    }
}
