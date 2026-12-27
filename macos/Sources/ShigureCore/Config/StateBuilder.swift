import Foundation

/// 双行 1530 格 + RGB24 + 合并队伍行 → GameState（完整对齐 Shigure-Forever StateBuilder.cs）。
public final class StateBuilder: @unchecked Sendable {
    private enum PixelRowKind {
        case main
        case nameplate
        case group
    }

    private struct FieldLayout {
        let name: String
        let step: Int?
        let isBar: Bool
        let type: String?
        let aliases: [String]
        let isAuraValue: Bool
        let existsKey: String?
        let aliasExistsKeys: [String]
        let row: PixelRowKind
    }

    private struct TraitsDecodeLayout {
        let start: Int
        let spent: Bool
        let ranks: Bool
        let treeCount: Int
        let hasClassCount: Bool

        var classCountStep: Int { start + TraitsLayout.countPixels + (spent ? treeCount : 0) }
        var ranksStart: Int { classCountStep + (hasClassCount && ranks ? TraitsLayout.classCountPixels : 0) }
    }

    private struct GroupHealthRowLayout {
        let health: Bool
        let healthMax: Bool
        let incomingHeals: Bool
        let healAbsorbs: Bool
        let type: String
    }

    private struct GroupLayout {
        let start: Int
        let stride: Int
        let fields: [FieldLayout]
        let healthRow: GroupHealthRowLayout?
        let row: PixelRowKind
    }

    private struct PlateAura {
        let key: String
        let existsKey: String
        let appsKey: String
        let offset: Int
        let appsOffset: Int?
        let type: String?
        let name: String?
        let nameExistsKey: String?
        let nameAppsKey: String?
        let valueAliases: [String]
        let appsAliases: [String]
        let existsAliases: [String]
    }

    private struct NameplateLayout {
        let start: Int
        let count: Int
        let garrote: Int?
        let threat: Int?
        let cast: Int?
        let countdown: Int?
        let target: Int?
        let auras: [PlateAura]
        let row: PixelRowKind
    }

    private struct DecodeLayout {
        let fields: [FieldLayout]
        let spells: [FieldLayout]
        let auras: [FieldLayout]
        let traits: TraitsDecodeLayout?
        let group: GroupLayout?
        let nameplates: NameplateLayout?
        let hasSpells: Bool
        let hasAuras: Bool
        let itemIds: [String: Int64]
        let overrideNames: [String: String]
        let spellTypes: [String: String]
        let auraIds: [String: [Int64]]
        let groupAliases: [String: [String]]
        let groupFieldNames: [String: String]
    }

    private struct LayoutKey: Hashable {
        let classId: Int
        let specId: Int
    }

    private let config: ConfigService
    private let lock = NSLock()
    private var cache: [LayoutKey: DecodeLayout] = [:]

    public init(config: ConfigService) {
        self.config = config
    }

    public func build(
        rowData: [Int: Int],
        barData: [Int: Int] = [:],
        healAbsorbData: [Int: Int] = [:],
        nameplateRowData: [Int: Int] = [:],
        groupRowData: [Int: Int] = [:],
        groupHealthData: [Int: GroupMemberHealthRaw] = [:]
    ) -> GameState {
        let classId = rowData[2] ?? 0
        let specId = rowData[3] ?? 0
        let layout = cachedLayout(classId: classId, specId: specId)

        var dynamicOffset = 0
        var dynamicThreshold = Int.max
        var traitRanks: [Int64: Int] = [:]
        var traitTrees: [Int64: Int] = [:]

        if let traits = layout.traits {
            let traitCount = min(max(rowData[traits.start] ?? 0, 0), TraitsLayout.maxCount)
            if traits.ranks {
                dynamicThreshold = traits.ranksStart
                dynamicOffset = traitCount * TraitsLayout.pixelsPerRank
                var classCount = 0
                if traits.hasClassCount {
                    classCount = min(max(rowData[traits.classCountStep] ?? 0, 0), traitCount)
                }
                for i in 0..<traitCount {
                    let baseStep = traits.ranksStart + i * TraitsLayout.pixelsPerRank
                    let spellId = Int64(rowData[baseStep] ?? 0)
                    let rank = rowData[baseStep + TraitsLayout.rankValueOffset] ?? 0
                    if spellId > 0 {
                        traitRanks[spellId] = rank
                        if traits.hasClassCount {
                            traitTrees[spellId] = i < classCount ? 1 : 2
                        }
                    }
                }
            }
        }

        var state = GameState()
        decodeFields(layout.fields, rowData: rowData, barData: barData, offset: 0,
                     dynamicThreshold: dynamicThreshold, dynamicOffset: dynamicOffset,
                     groupRowData: groupRowData, nameplateRowData: nameplateRowData) { key, value in
            state.setValue(key, value)
        }

        if !traitRanks.isEmpty {
            state.traitRanks = traitRanks
            state.traitTrees = traitTrees
            for (spellId, rank) in traitRanks {
                state.values[TraitsLayout.rankField(spellId: spellId)] = .int(rank)
            }
        }

        state.overrideDisplayNames = layout.overrideNames
        state.itemIds = layout.itemIds

        if case .int(let seconds)? = state.values["战斗计时(秒)"] ?? nil {
            state.setValue("战斗总时间", .int(seconds))
        }

        if layout.hasSpells {
            decodeFields(layout.spells, rowData: rowData, barData: barData) { key, value in
                state.setSpell(key, value)
            }
            state.spellDisplayTypes = layout.spellTypes
        }

        if layout.hasAuras {
            decodeFields(layout.auras, rowData: rowData, barData: barData) { key, value in
                state.setAura(key, value)
            }
            state.auraDisplayIds = layout.auraIds
        }

        if let group = layout.group {
            let groupSource = group.row == .group ? groupRowData : rowData
            let groupDynOffset = group.row == .main ? dynamicOffset : 0
            state.group = buildGroup(group, rowData: groupSource, barData: barData,
                                     groupHealthData: groupHealthData, legacyHealAbsorbData: healAbsorbData,
                                     dynamicOffset: groupDynOffset)
            state.groupFieldAliases = layout.groupAliases
            state.groupFieldNames = layout.groupFieldNames
        }

        if let nameplates = layout.nameplates {
            let nameplateSource = nameplates.row == .nameplate ? nameplateRowData : rowData
            let nameplateDynOffset = nameplates.row == .main ? dynamicOffset : 0
            state.nameplates = buildNameplates(nameplates, rowData: nameplateSource, dynamicOffset: nameplateDynOffset)
        }

        return state
    }

    // MARK: - 布局构建与缓存

    private func cachedLayout(classId: Int, specId: Int) -> DecodeLayout {
        let key = LayoutKey(classId: classId, specId: specId)
        if let existing = lock.withLock({ cache[key] }) { return existing }
        let created = createLayout(classId: classId, specId: specId)
        lock.withLock {
            if cache.count >= 64 { cache.removeAll() }
            cache[key] = created
        }
        return created
    }

    private static func parseRowKind(_ rowName: String?) -> PixelRowKind {
        switch rowName {
        case MainPixelLayout.nameplateRowName: return .nameplate
        case MainPixelLayout.groupRowName: return .group
        default: return .main
        }
    }

    private func createLayout(classId: Int, specId: Int) -> DecodeLayout {
        let stateConfig = config.buildStateConfig(classId: classId, specId: specId)
        let spells = stateConfig.object("spells")
        let auras = stateConfig.object("auras")
        let group = stateConfig.object("group")
        let rootFields = Self.extractFields(stateConfig, includeScope: true)

        var items: [String: Int64] = [:]
        var overrideNames: [String: String] = [:]
        for field in rootFields {
            guard let def = stateConfig.object(field.name) else { continue }
            if let itemId = JSONHelpers.getLong(def["itemId"]), itemId > 0 {
                items[field.name] = itemId
            }
            if field.name.hasPrefix(OverrideSpellLayout.prefix) || field.name.hasPrefix("talent.") {
                let disp = JSONHelpers.getString(def["displayName"]) ?? field.name
                let sid = JSONHelpers.getLong(def["spellId"]) ?? 0
                overrideNames[field.name] = "\(disp) / \(sid)"
            }
        }

        var traitsLayout: TraitsDecodeLayout?
        if let tObj = stateConfig.object("traits"), let start = JSONHelpers.getInt(tObj["start"]), start > 0 {
            let spent = tObj["spent"]?.boolValue == true
            let ranks = tObj["ranks"]?.boolValue == true
            let treeCount = JSONHelpers.getInt(tObj["treeCount"]).flatMap { $0 > 0 ? $0 : nil } ?? TraitsLayout.foreverTreeCount
            let hasClassCount = tObj["hasClassCount"]?.boolValue == true
            if spent || ranks {
                traitsLayout = TraitsDecodeLayout(start: start, spent: spent, ranks: ranks, treeCount: treeCount, hasClassCount: hasClassCount)
            }
        }

        var groupLayout: GroupLayout?
        if let group {
            var hrLayout: GroupHealthRowLayout?
            if let hr = group.object("healthRow") {
                hrLayout = GroupHealthRowLayout(
                    health: hr["health"]?.boolValue == true,
                    healthMax: hr["healthMax"]?.boolValue == true,
                    incomingHeals: hr["incomingHeals"]?.boolValue == true,
                    healAbsorbs: hr["healAbsorbs"]?.boolValue == true,
                    type: JSONHelpers.getString(hr["type"]) ?? "int"
                )
            }
            let gFields = Self.extractFields(group, includeScope: false)
            let gStride = JSONHelpers.getInt(group["num"]) ?? gFields.count
            groupLayout = GroupLayout(
                start: JSONHelpers.getInt(group["start"]) ?? 26,
                stride: gStride,
                fields: gFields,
                healthRow: hrLayout,
                row: Self.parseRowKind(JSONHelpers.getString(group["row"]))
            )
        }

        return DecodeLayout(
            fields: rootFields,
            spells: Self.extractFields(spells, includeScope: true),
            auras: Self.extractFields(auras, includeScope: true),
            traits: traitsLayout,
            group: groupLayout,
            nameplates: Self.extractNameplateLayout(stateConfig.object("nameplates")),
            hasSpells: spells != nil,
            hasAuras: auras != nil,
            itemIds: items,
            overrideNames: overrideNames,
            spellTypes: Self.buildSpellDisplayTypes(spells),
            auraIds: Self.buildAuraDisplayIds(auras),
            groupAliases: Self.buildGroupFieldAliases(group),
            groupFieldNames: Self.buildGroupFieldNames(group)
        )
    }

    private static func extractFields(_ obj: JSONObject?, includeScope: Bool) -> [FieldLayout] {
        guard let obj else { return [] }
        var out: [FieldLayout] = []
        for (rawKey, node) in obj.entries {
            guard case .object(let field) = node, field.contains("step") else { continue }
            let isBar = JSONHelpers.getString(field["step"]) == "bar"
            let step = JSONHelpers.getInt(field[isBar ? "bar" : "step"])
            let type = JSONHelpers.getString(field["type"])
            let name = includeScope ? rawKey : GroupDispelCatalog.normalizeFieldName(rawKey)
            let aliases = auraAliasKeys(field, includeScope: includeScope)
            let isAuraValue = JSONHelpers.getString(field["metric"]) == SpellFieldKey.auraValue
                && rawKey.hasSuffix(".\(SpellFieldKey.auraValue)")
            let existsKey: String? = isAuraValue
                ? String(name.dropLast(SpellFieldKey.auraValue.count)) + SpellFieldKey.auraExists
                : nil
            let aliasExistsKeys: [String] = isAuraValue
                ? aliases.map { String($0.dropLast(SpellFieldKey.auraValue.count)) + SpellFieldKey.auraExists }
                : []
            out.append(FieldLayout(
                name: name, step: step, isBar: isBar, type: type,
                aliases: aliases, isAuraValue: isAuraValue,
                existsKey: existsKey, aliasExistsKeys: aliasExistsKeys,
                row: parseRowKind(JSONHelpers.getString(field["row"]))
            ))
        }
        return out
    }

    private static func extractNameplateLayout(_ obj: JSONObject?) -> NameplateLayout? {
        guard let obj else { return nil }
        var auras: [PlateAura] = []
        if let arr = obj.array("auras") {
            for (idx, node) in arr.enumerated() {
                guard case .object(let aura) = node else { continue }
                let key = "光环\(idx + 1)"
                let rawName = JSONHelpers.getString(aura["name"])?.trimmed() ?? ""
                let name = rawName.isEmpty ? nil : rawName
                auras.append(PlateAura(
                    key: key,
                    existsKey: key + "存在",
                    appsKey: key + "层数",
                    offset: JSONHelpers.getInt(aura["valueOffset"]) ?? (NameplateStateLayout.auraStartOffset + idx),
                    appsOffset: JSONHelpers.getInt(aura["appsOffset"]),
                    type: JSONHelpers.getString(aura["type"]),
                    name: name,
                    nameExistsKey: name.map { $0 + "存在" },
                    nameAppsKey: name.map { $0 + "层数" },
                    valueAliases: nameplateAuraKeys(aura, metric: SpellFieldKey.auraValue),
                    appsAliases: nameplateAuraKeys(aura, metric: SpellFieldKey.auraApplications),
                    existsAliases: nameplateAuraKeys(aura, metric: SpellFieldKey.auraExists)
                ))
            }
        }
        return NameplateLayout(
            start: JSONHelpers.getInt(obj["start"]) ?? 0,
            count: JSONHelpers.getInt(obj["num"]) ?? 0,
            garrote: JSONHelpers.getInt(obj["improvedGarroteOffset"]),
            threat: JSONHelpers.getInt(obj["threatOffset"]),
            cast: JSONHelpers.getInt(obj["castSpellOffset"]),
            countdown: JSONHelpers.getInt(obj["castCountdownOffset"]),
            target: JSONHelpers.getInt(obj["targetOffset"]),
            auras: auras,
            row: parseRowKind(JSONHelpers.getString(obj["row"]))
        )
    }

    // MARK: - 解码辅助

    private func decodeFields(
        _ fields: [FieldLayout],
        rowData: [Int: Int],
        barData: [Int: Int],
        offset: Int = 0,
        dynamicThreshold: Int = Int.max,
        dynamicOffset: Int = 0,
        groupRowData: [Int: Int] = [:],
        nameplateRowData: [Int: Int] = [:],
        write: (String, StateValue?) -> Void
    ) {
        for field in fields {
            let source: [Int: Int]
            if field.isBar {
                source = barData
            } else {
                switch field.row {
                case .group: source = groupRowData
                case .nameplate: source = nameplateRowData
                case .main: source = rowData
                }
            }
            let applyDyn = !field.isBar && field.row == .main && dynamicOffset > 0
            let raw: Int?
            if let step = field.step {
                let targetStep = step + (field.isBar ? 0 : offset + (applyDyn && step >= dynamicThreshold ? dynamicOffset : 0))
                raw = source[targetStep]
            } else {
                raw = nil
            }
            let value: StateValue?
            if raw == nil && (field.isAuraValue || field.type == TimeValueEncoding.powerRegenTenths) {
                value = nil
            } else {
                value = Self.convert(raw, type: field.type)
            }
            write(field.name, value)
            for alias in field.aliases { write(alias, value) }
            if let existsKey = field.existsKey {
                let exists: StateValue = .int(raw != nil ? 1 : 0)
                write(existsKey, exists)
                for ae in field.aliasExistsKeys { write(ae, exists) }
            }
        }
    }

    private func buildGroup(
        _ layout: GroupLayout,
        rowData: [Int: Int],
        barData: [Int: Int],
        groupHealthData: [Int: GroupMemberHealthRaw],
        legacyHealAbsorbData: [Int: Int],
        dynamicOffset: Int
    ) -> [String: [String: StateValue?]] {
        var group: [String: [String: StateValue?]] = [:]
        group.reserveCapacity(GroupStateLayout.slotCount)
        for slot in 1...GroupStateLayout.slotCount {
            let baseStep = layout.start + dynamicOffset + (slot - 1) * layout.stride
            var sub: [String: StateValue?] = [:]
            decodeFields(layout.fields, rowData: rowData, barData: barData, offset: baseStep) { k, v in
                sub[k] = .some(v)
            }
            if let hr = layout.healthRow {
                let raw = groupHealthData[slot] ?? GroupMemberHealthRaw()
                let hpPercent: Int
                if raw.healthMax > 0 {
                    let ratio = (Double(raw.health) + Double(raw.incomingHeals) - Double(raw.healAbsorbs)) * 100.0 / Double(raw.healthMax)
                    hpPercent = Int(ratio.rounded(.toNearestOrEven))
                } else {
                    hpPercent = 0
                }
                sub["生命值"] = .some(.int(hpPercent))
                if hr.health { sub["当前生命值"] = .some(Self.convert(raw.health, type: hr.type)) }
                if hr.healthMax { sub["最大生命值"] = .some(Self.convert(raw.healthMax, type: hr.type)) }
                if hr.incomingHeals { sub["治疗预估"] = .some(Self.convert(raw.incomingHeals, type: hr.type)) }
                if hr.healAbsorbs { sub["治疗吸收"] = .some(Self.convert(raw.healAbsorbs, type: hr.type)) }
            } else if let absorb = legacyHealAbsorbData[slot] {
                // 兼容旧版 30 人治疗吸收网格测试
                sub["治疗吸收"] = .some(.int(absorb))
                if absorb != 0, case .int(let hp)? = sub["生命值"] ?? nil {
                    sub["生命值"] = .some(.int(hp - absorb))
                }
            }
            group[String(slot)] = sub
        }
        return group
    }

    private func buildNameplates(
        _ layout: NameplateLayout,
        rowData: [Int: Int],
        dynamicOffset: Int
    ) -> [String: [String: StateValue?]] {
        let regionStart = layout.start + dynamicOffset
        var result: [String: [String: StateValue?]] = [:]
        result.reserveCapacity(NameplateStateLayout.slotCount)

        func readField(_ present: Bool, _ slot: Int, _ offset: Int) -> Int {
            guard present, offset > 0, offset <= layout.count else { return 0 }
            return rowData[NameplateStateLayout.slotPixelIndex(regionStart: regionStart, fieldCount: layout.count, slot: slot, offset: offset)] ?? 0
        }

        for slot in 1...NameplateStateLayout.slotCount {
            let firstPixel = NameplateStateLayout.slotPixelIndex(regionStart: regionStart, fieldCount: layout.count, slot: slot, offset: 1)
            let present = regionStart > 0 && layout.count > 0 && rowData[firstPixel] != nil
            var values: [String: StateValue?] = [
                "存在": .some(.bool(present)),
                "生命值": .some(.int(readField(present, slot, NameplateStateLayout.healthPercentOffset))),
                "距离": .some(.int(readField(present, slot, NameplateStateLayout.rangeOffset))),
                "战斗": .some(.bool(readField(present, slot, NameplateStateLayout.combatOffset) != 0))
            ]
            if let g = layout.garrote, g > 0, g <= layout.count {
                values[NameplateStateLayout.improvedGarroteField] = .some(.int(readField(present, slot, g)))
            }
            if let t = layout.threat, t > 0, t <= layout.count {
                values[NameplateStateLayout.threatField] = .some(.int(readField(present, slot, t)))
            }
            if let c = layout.cast, c > 0, c <= layout.count {
                values[NameplateStateLayout.castSpellField] = .some(.int(readField(present, slot, c)))
            }
            if let cd = layout.countdown, cd > 0, cd <= layout.count {
                let raw = readField(present, slot, cd)
                values[NameplateStateLayout.castCountdownField] = .some(TimeValueEncoding.decode(raw: raw, type: TimeValueEncoding.deciseconds))
            }
            if let tgt = layout.target, tgt > 0, tgt <= layout.count {
                values[NameplateStateLayout.targetField] = .some(.int(readField(present, slot, tgt)))
            }
            for aura in layout.auras {
                let rawAura: Int?
                if present, aura.offset > 0, aura.offset <= layout.count {
                    rawAura = rowData[NameplateStateLayout.slotPixelIndex(regionStart: regionStart, fieldCount: layout.count, slot: slot, offset: aura.offset)]
                } else {
                    rawAura = nil
                }
                let val: StateValue? = rawAura.map { TimeValueEncoding.decode(raw: $0, type: aura.type) }
                values[aura.key] = .some(val)
                if let n = aura.name, values[n] == nil { values[n] = .some(val) }
                for alias in aura.valueAliases { values[alias] = .some(val) }
                let exists: StateValue = .int(rawAura != nil ? 1 : 0)
                values[aura.existsKey] = .some(exists)
                if let ne = aura.nameExistsKey, values[ne] == nil { values[ne] = .some(exists) }
                for alias in aura.existsAliases { values[alias] = .some(exists) }
                if let appsOff = aura.appsOffset, appsOff > 0, appsOff <= layout.count {
                    let apps: StateValue = .int(readField(present, slot, appsOff))
                    values[aura.appsKey] = .some(apps)
                    if let na = aura.nameAppsKey, values[na] == nil { values[na] = .some(apps) }
                    for alias in aura.appsAliases { values[alias] = .some(apps) }
                }
            }
            result[String(slot)] = values
        }
        return result
    }

    private static func auraAliasKeys(_ field: JSONObject, includeScope: Bool) -> [String] {
        guard let canonical = JSONHelpers.getLong(field["spellId"]),
              let metric = JSONHelpers.getString(field["metric"]), !metric.isBlank,
              let aliases = field.array("spellIds") else { return [] }
        let scope = JSONHelpers.getString(field["scope"]) ?? ""
        var out: [String] = []
        for node in aliases {
            guard let id = JSONHelpers.getLong(node), id > 0, id != canonical else { continue }
            out.append(includeScope ? "\(scope).\(id).\(metric)" : "auras.\(id).\(metric)")
        }
        return out
    }

    private static func nameplateAuraKeys(_ aura: JSONObject, metric: String) -> [String] {
        var out: [String] = []
        let canonical = JSONHelpers.getLong(aura["spellId"])
        if let canonical, canonical > 0 {
            out.append(SpellFieldKey.auraMember(spellId: canonical, metric: metric))
        }
        if let aliases = aura.array("spellIds") {
            for node in aliases {
                guard let id = JSONHelpers.getLong(node), id > 0, id != canonical else { continue }
                out.append(SpellFieldKey.auraMember(spellId: id, metric: metric))
            }
        }
        return out
    }

    private static func buildAuraDisplayIds(_ obj: JSONObject?) -> [String: [Int64]] {
        guard let obj else { return [:] }
        var out: [String: [Int64]] = [:]
        for (key, node) in obj.entries {
            guard case .object(let field) = node, field.contains("step") else { continue }
            var ids: [Int64] = []
            if let parsed = SpellFieldKey.parseAura("auras.\(key)") {
                ids.append(parsed.spellId)
            }
            if let arr = field.array("spellIds") {
                for item in arr {
                    if let id = JSONHelpers.getLong(item), id > 0, !ids.contains(id) { ids.append(id) }
                }
            }
            out[key] = ids
        }
        return out
    }

    private static func buildSpellDisplayTypes(_ obj: JSONObject?) -> [String: String] {
        guard let obj else { return [:] }
        var out: [String: String] = [:]
        for (key, node) in obj.entries {
            guard case .object(let field) = node,
                  let dt = JSONHelpers.getString(field["displayType"]), !dt.isBlank else { continue }
            out[key] = dt
        }
        return out
    }

    private static func buildGroupFieldAliases(_ obj: JSONObject?) -> [String: [String]] {
        guard let obj else { return [:] }
        var out: [String: [String]] = [:]
        for (key, node) in obj.entries {
            guard case .object(let field) = node, field.contains("step"),
                  let id = JSONHelpers.getLong(field["spellId"]), id > 0,
                  let metric = JSONHelpers.getString(field["metric"]), !metric.isBlank,
                  let arr = field.array("spellIds") else { continue }
            out[key] = arr.compactMap { JSONHelpers.getLong($0) }
                .filter { $0 > 0 && $0 != id }
                .map { SpellFieldKey.auraMember(spellId: $0, metric: metric) }
        }
        return out
    }

    private static func buildGroupFieldNames(_ obj: JSONObject?) -> [String: String] {
        guard let obj else { return [:] }
        var out: [String: String] = [:]
        for (key, node) in obj.entries {
            guard case .object(let field) = node, field.contains("step"),
                  let name = JSONHelpers.getString(field["displayName"])?.trimmed(),
                  !name.isEmpty else { continue }
            out[key] = name
        }
        return out
    }

    static func convert(_ raw: Int?, type: String?) -> StateValue {
        switch type {
        case "bool":
            return .bool((raw ?? 0) != 0)
        case "string":
            return .string(raw.map(String.init) ?? "")
        case TimeValueEncoding.deciseconds, TimeValueEncoding.centiseconds,
             TimeValueEncoding.powerRegenTenths, TimeValueEncoding.health256ToThousands:
            return TimeValueEncoding.decode(raw: raw ?? 0, type: type)
        default:
            return .int(raw ?? 0)
        }
    }
}
