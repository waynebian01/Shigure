import Foundation

public struct ConvertError: Error, CustomStringConvertible, Sendable {
    public let message: String
    public var description: String { message }
    public init(_ message: String) { self.message = message }
}

/// 像素容量估算摘要（供配置编辑器底部实时显示）。
public struct PixelBudgetSummary: Sendable, Equatable {
    public let mainRowUsed: Int
    public let mainRowMax: Int
    public let groupRowUsed: Int
    public let groupRowMax: Int
    public let nameplatesPixels: Int
    public let equippedItemsPixels: Int
    public let groupPixels: Int

    public var isMainOverflow: Bool { mainRowUsed > mainRowMax }
    public var isGroupOverflow: Bool { groupRowUsed > groupRowMax }
}

/// 将 Yonaguni `class/{retail|forever}_*.lua` 编译为 `{Retail|Forever}/config/*.json`（对齐 Shigure-Forever YonaguniConfigConverter）。
public enum YonaguniConfigConverter {
    public struct UpdateResult: Sendable {
        public let sourceDirectory: URL
        public let configDirectory: URL
        public let updatedFiles: [URL]
        public let warnings: [String]
    }

    private static let commonStateNames: Set<String> = ["锚点", "职业", "专精"]
    private static let boolFieldNames: Set<String> = [
        "锚点", "死亡", "骑乘", "聊天输入", "饮水", "上马读条", "移动", "自动射击", "自动攻击"
    ]

    public static func updateFromClassDirectory(
        _ classDirectory: URL,
        configDirectory: URL,
        isForever: Bool = false,
        selectedClassId: Int? = nil
    ) throws -> UpdateResult {
        let fm = FileManager.default
        var isDir: ObjCBool = false
        guard fm.fileExists(atPath: classDirectory.path, isDirectory: &isDir), isDir.boolValue else {
            throw ConvertError("找不到职业配置目录: \(classDirectory.path)")
        }
        try fm.createDirectory(at: configDirectory, withIntermediateDirectories: true)

        var updated: [URL] = []
        var warnings: [String] = []

        // 确保 common.json 存在
        let commonURL = configDirectory.appendingPathComponent("common.json")
        if !fm.fileExists(atPath: commonURL.path) {
            try AtomicFile.write(buildCommonJSON(), to: commonURL, withBOM: false)
            updated.append(commonURL)
        }

        let prefix = AddonConventions.filePrefix(isForever: isForever)
        let files = (try fm.contentsOfDirectory(at: classDirectory, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles]))
            .filter { $0.pathExtension.equalsIgnoringCase("lua") && $0.lastPathComponent.lowercased().hasPrefix(prefix) }
            .sorted { $0.lastPathComponent < $1.lastPathComponent }

        var convertedCount = 0
        for file in files {
            let stem = AddonConventions.stripVersionPrefix(file.deletingPathExtension().lastPathComponent)
            guard let classId = ClassNames.classId(forConfigFileName: stem) else { continue }
            if let selectedClassId, selectedClassId != classId { continue }
            let classConfigName = ClassNames.configFileName(classId)
            let source = try TextFile.read(file)
            let assign = AddonLuaNames.assignment(in: source, member: "ClassBlocks")
            guard let blocks = LuaLiteParser.extractAssignedTable(source, assign) else {
                warnings.append("跳过 \(file.lastPathComponent): 未找到 \(assign)")
                continue
            }
            let outURL = configDirectory.appendingPathComponent("\(classConfigName).json")
            let existingText = try? TextFile.read(outURL)
            let existingObj = existingText.flatMap { try? JSONParser.parseObject($0) }

            var root = JSONObject()
            preserveMeta(existing: existingObj, into: &root)
            if root["keymap"] == nil {
                root["keymap"] = .string(classConfigName.lowercased() + ".json")
            }

            let spellsAssign = AddonLuaNames.assignment(in: source, member: "spellsList")
            if let spellsTable = LuaLiteParser.extractAssignedTable(source, spellsAssign) {
                compileSpellMaps(spellsTable, into: &root, warnings: &warnings, label: classConfigName, supportsRankGroups: isForever)
            } else {
                warnings.append("\(classConfigName): 未找到 \(AddonConventions.addonName).spellsList，已保留现有一键法术")
            }

            let itemsAssign = AddonLuaNames.assignment(in: source, member: "itemsList")
            if let itemsTable = LuaLiteParser.extractAssignedTable(source, itemsAssign) {
                compileItemMaps(itemsTable, into: &root, warnings: &warnings, label: classConfigName)
            } else {
                warnings.append("\(classConfigName): 未找到 \(AddonConventions.addonName).itemsList，已保留现有一键物品")
            }

            let (specsObj, fileWarnings) = try compileClassBlocks(
                blocks,
                classId: classId,
                fileName: file.lastPathComponent,
                isForever: isForever,
                rejectPixelOverflow: false
            )
            warnings.append(contentsOf: fileWarnings)
            for (specKey, specValue) in specsObj.entries {
                root[specKey] = specValue
            }

            let serialized = JSONWriter.indented(.object(root)) + "\n"
            if existingText != serialized {
                try AtomicFile.write(serialized, to: outURL, withBOM: false)
                updated.append(outURL)
            }
            convertedCount += 1
        }
        guard convertedCount > 0 else {
            throw ConvertError("未在 \(classDirectory.path) 中找到可转换的 \(prefix)*.lua 职业配置。")
        }
        return UpdateResult(sourceDirectory: classDirectory, configDirectory: configDirectory, updatedFiles: updated, warnings: warnings)
    }

    private static func preserveMeta(existing: JSONObject?, into target: inout JSONObject) {
        guard let existing else { return }
        for key in ["keymap", ModuleSpecialActions.oneKeySpell, ModuleSpecialActions.oneKeyItem] {
            if let node = existing[key] {
                target[key] = node
            }
        }
    }

    private static func compileSpellMaps(
        _ spellsList: LuaTable,
        into target: inout JSONObject,
        warnings: inout [String],
        label: String,
        supportsRankGroups: Bool
    ) {
        var oneKeySpells: [Int: Int64] = [:]
        var representatives: [Int: (spellId: Int64, rank: Int?, name: String?)] = [:]

        for entry in spellsList.entries {
            guard case .table(let spell) = entry.value else { continue }
            let indexValue = spell.number("index")
            let spellIdValue: Double? = switch entry.key {
            case .int(let n): Double(n)
            default: spell.number("spellId")
            }
            guard let indexValue, indexValue > 0, indexValue <= Double(Int32.max),
                  indexValue == indexValue.rounded(.towardZero),
                  let spellIdValue, spellIdValue > 0,
                  spellIdValue == spellIdValue.rounded(.towardZero) else {
                warnings.append("\(label): spellsList 条目缺少有效 index/spellId，已跳过")
                continue
            }
            let index = Int(indexValue)
            let spellId = Int64(spellIdValue)
            let rank = spell.number("Rank").flatMap { r -> Int? in
                r > 0 && r <= Double(Int32.max) && r == r.rounded(.towardZero) ? Int(r) : nil
            }
            let name = spell.string("name")
            if let existing = representatives[index],
               (supportsRankGroups || (rank != nil && existing.rank != nil)),
               name == existing.name {
                let candidateRank = rank ?? Int.max
                let existingRank = existing.rank ?? Int.max
                if candidateRank < existingRank || (candidateRank == existingRank && spellId < existing.spellId) {
                    oneKeySpells[index] = spellId
                    representatives[index] = (spellId, rank, name)
                }
                continue
            }
            addSpellMapEntry(&oneKeySpells, index: index, spellId: spellId, mapName: ModuleSpecialActions.oneKeySpell, warnings: &warnings, label: label)
            if representatives[index] == nil {
                representatives[index] = (spellId, rank, name)
            }
        }

        target[ModuleSpecialActions.oneKeySpell] = .object(toSpellMap(oneKeySpells))
    }

    private static func compileItemMaps(
        _ itemsList: LuaTable,
        into target: inout JSONObject,
        warnings: inout [String],
        label: String
    ) {
        var oneKeyItems: [Int: Int64] = [:]
        for entry in itemsList.entries {
            guard case .table(let item) = entry.value else { continue }
            let indexValue = item.number("index")
            let itemIdValue: Double? = switch entry.key {
            case .int(let n): Double(n)
            default: item.number("itemId")
            }
            guard let indexValue, indexValue > 0, indexValue <= Double(Int32.max),
                  indexValue == indexValue.rounded(.towardZero),
                  let itemIdValue, itemIdValue > 0,
                  itemIdValue == itemIdValue.rounded(.towardZero) else {
                warnings.append("\(label): itemsList 条目缺少有效 index/itemId，已跳过")
                continue
            }
            addSpellMapEntry(&oneKeyItems, index: Int(indexValue), spellId: Int64(itemIdValue), mapName: ModuleSpecialActions.oneKeyItem, warnings: &warnings, label: label)
        }
        target[ModuleSpecialActions.oneKeyItem] = .object(toSpellMap(oneKeyItems))
    }

    private static func addSpellMapEntry(
        _ target: inout [Int: Int64],
        index: Int,
        spellId: Int64,
        mapName: String,
        warnings: inout [String],
        label: String
    ) {
        if let existing = target[index] {
            if existing != spellId {
                warnings.append("\(label): \(mapName) index \(index) 同时对应 id \(existing) 和 \(spellId)，已保留前者")
            }
            return
        }
        target[index] = spellId
    }

    private static func toSpellMap(_ map: [Int: Int64]) -> JSONObject {
        var result = JSONObject()
        for index in map.keys.sorted() {
            if let value = map[index] {
                result[String(index)] = .int(value)
            }
        }
        return result
    }

    public static func buildCommonJSON() -> String {
        var root = JSONObject()
        root["锚点"] = .object(field(step: 1, type: "bool"))
        root["职业"] = .object(field(step: 2, type: "int"))
        root["专精"] = .object(field(step: 3, type: "int"))
        return JSONWriter.indented(.object(root)) + "\n"
    }

    /// 校验单个专精的完整主行与队伍行像素容量，超限时抛出 ConvertError。
    public static func ensurePixelCapacity(
        spec: ClassBlocksStore.SpecBlocks,
        label: String,
        supportsImprovedGarrote: Bool,
        supportsEncounterTimeline: Bool,
        isForever: Bool = false
    ) throws {
        let luaText = "Yonaguni.ClassBlocks = " + ClassBlocksStore.serializeClassBlocks([1: spec])
        guard let blocks = LuaLiteParser.extractAssignedTable(luaText, "Yonaguni.ClassBlocks"),
              let specTable = blocks.table(1) else {
            throw ConvertError("\(label): 无法序列化专精配置以校验像素容量")
        }
        _ = try compileSpec(
            specTable,
            label: label,
            supportsImprovedGarrote: supportsImprovedGarrote,
            supportsEncounterTimeline: supportsEncounterTimeline,
            rejectPixelOverflow: true,
            isForever: isForever
        )
    }

    /// 计算单个专精的像素占用明细（不抛出错误，供编辑器实时展示）。
    public static func estimatePixelBudget(
        spec: ClassBlocksStore.SpecBlocks,
        classId: Int?,
        specId: Int?,
        isForever: Bool
    ) -> PixelBudgetSummary {
        let supportsGarrote = NameplateStateLayout.supportsImprovedGarrote(isForever: isForever, classId: classId, specIndex: specId)
        let supportsTimeline = EncounterTimelineStateLayout.isSupported(isForever: isForever)

        var mainUsed = 0
        // States
        if spec.nestedStates {
            for cat in ClassStateCatalog.topCategories {
                for raw in spec.categorizedStates[cat] ?? [] {
                    let name = normalizeStateName(raw)
                    mainUsed += isRgbState(category: cat, stateName: name) ? 2 : 1
                }
            }
        } else {
            for raw in spec.flatStates {
                let name = normalizeStateName(raw)
                let rgb = name == "目标NPCID" || name == "地图" || name == "首领战"
                    || name == "失控技能ID" || name == "战斗时间"
                    || name == "大秘境时间(秒)" || name == "首领战时间(秒)"
                    || name == "计时器" || name == "循环计时器" || name == "战斗计时(秒)"
                    || isPowerRegenState(name) || isWeaponEnchantState(name)
                mainUsed += rgb ? 2 : 1
            }
        }
        // Auras
        func auraPixels(_ list: [ClassBlocksStore.AuraEntry]) -> Int {
            list.reduce(0) { $0 + 1 + (($1.maxApps ?? 0) > 0 ? 1 : 0) }
        }
        mainUsed += auraPixels(spec.playerAuras)
        for slot in spec.playerDebuffs.values {
            if slot.remainingDuration { mainUsed += 1 }
            if slot.totalDurationTime { mainUsed += 1 }
            if slot.hasEnabledDuration { mainUsed += 2 }
        }
        mainUsed += auraPixels(spec.targetHarmfulAuras) + auraPixels(spec.targetHelpfulAuras)
        mainUsed += auraPixels(spec.focusHarmfulAuras) + auraPixels(spec.focusHelpfulAuras)
        for i in 1...5 { mainUsed += auraPixels(spec.bossHarmfulAuras(index: i)) }
        // Spells
        for s in spec.spells {
            mainUsed += 1
            if s.charge { mainUsed += 2 } // chargeCooldown + count
            else if (s.castCount ?? 0) > 0 { mainUsed += 1 }
            if s.showDuration { mainUsed += 1 }
        }
        // Talents / Overrides / Current / Timeline / Items / Equipped / Traits
        mainUsed += spec.talents.count
        mainUsed += spec.overrides.count
        mainUsed += spec.current.count
        mainUsed += spec.usable.count
        if supportsTimeline && spec.timeline == true { mainUsed += EncounterTimelineStateLayout.pixelCount }
        mainUsed += spec.items.count
        let eqPixels = EquippedItemLayout.totalPixelCount(spec.equippedItems)
        mainUsed += eqPixels
        mainUsed += TotemLayout.totalPixelCount(spec.totems)
        mainUsed += PlayerStatLayout.totalPixelCount(spec.stats, isForever: isForever)
        if let tr = spec.traits, tr.hasAny {
            mainUsed += TraitsLayout.countPixels
            if tr.spent { mainUsed += TraitsLayout.treeCount(isForever: isForever) }
            if !isForever && tr.ranks { mainUsed += TraitsLayout.classCountPixels }
        }
        // Nameplates (independent Row 1, always enabled)
        let np = spec.nameplates ?? ClassBlocksStore.NameplateBlocks()
        var perSlot = NameplateStateLayout.fixedFieldCount
        for a in np.auras { perSlot += 1 + ((a.maxApps ?? 0) > 0 ? 1 : 0) }
        if supportsGarrote && np.improvedGarrote != false { perSlot += 1 }
        if np.threat == true { perSlot += 1 }
        if np.castSpell == true { perSlot += 2 }
        if np.castCountdown == true { perSlot += 1 }
        if np.target == true { perSlot += 1 }
        let npPixels = NameplateStateLayout.totalPixelCount(perSlotFieldCount: perSlot)
        // Group row (independent Row 2)
        var groupPixels = 0
        if let g = spec.group {
            var perMember = 0
            for f in GroupStateLayout.ensureCurrentRequired(g.state) where !GroupStateLayout.isHealthRowField(f) {
                perMember += 1
            }
            for a in g.auras { perMember += 1 + ((a.maxApps ?? 0) > 0 ? 1 : 0) }
            for d in g.debuffs.values {
                if d.remainingDuration { perMember += 1 }
                if d.totalDurationTime { perMember += 1 }
                if d.icon { perMember += 2 }
            }
            groupPixels = GroupStateLayout.slotCount * perMember
        }
        return PixelBudgetSummary(
            mainRowUsed: mainUsed,
            mainRowMax: MainPixelLayout.maxCapacity,
            groupRowUsed: groupPixels,
            groupRowMax: MainPixelLayout.maxCapacity,
            nameplatesPixels: npPixels,
            equippedItemsPixels: eqPixels,
            groupPixels: groupPixels
        )
    }

    // MARK: - Class & Spec Compilation

    public static func compileClassBlocks(
        _ blocks: LuaTable,
        classId: Int,
        fileName: String,
        isForever: Bool = false,
        rejectPixelOverflow: Bool = false
    ) throws -> (JSONObject, [String]) {
        var root = JSONObject()
        var warnings: [String] = []
        let sortedEntries = blocks.entries.compactMap { entry -> (Int, LuaTable)? in
            guard case .int(let sid)? = entry.key, case .table(let tbl) = entry.value else { return nil }
            return (Int(sid), tbl)
        }.sorted { $0.0 < $1.0 }

        for (specId, specTable) in sortedEntries {
            let label = "\(fileName)[\(specId)]"
            let (specJson, specWarnings) = try compileSpec(
                specTable,
                label: label,
                supportsImprovedGarrote: NameplateStateLayout.supportsImprovedGarrote(isForever: isForever, classId: classId, specIndex: specId),
                supportsEncounterTimeline: EncounterTimelineStateLayout.isSupported(isForever: isForever),
                rejectPixelOverflow: rejectPixelOverflow,
                isForever: isForever
            )
            root[String(specId)] = .object(specJson)
            warnings.append(contentsOf: specWarnings)
        }
        return (root, warnings)
    }

    static func compileSpec(
        _ spec: LuaTable,
        label: String,
        supportsImprovedGarrote: Bool,
        supportsEncounterTimeline: Bool,
        rejectPixelOverflow: Bool,
        isForever: Bool
    ) throws -> (JSONObject, [String]) {
        var warnings: [String] = []
        var result = JSONObject()
        var index = 1

        compileStates(spec, into: &result, index: &index, isForever: isForever)
        let aurasObj = compileAuras(spec, index: &index, warnings: &warnings, label: label)
        let spellsObj = compileSpells(spec, index: &index, warnings: &warnings, label: label)
        try compileTalents(spec, into: &result, index: &index, label: label)
        try compileOverrides(spec, into: &result, index: &index)
        try compileCurrentSpells(spec, into: &result, index: &index, label: label)
        try compileUsableSpells(spec, into: &result, index: &index, label: label)
        compileEncounterTimeline(spec, into: &result, index: &index, supported: supportsEncounterTimeline)
        compileItems(spec, into: &result, index: &index, warnings: &warnings, label: label)
        compileEquippedItems(spec, into: &result, index: &index)
        compileTotems(spec, into: &result, index: &index)
        compileStats(spec, into: &result, index: &index, isForever: isForever)
        compileTraits(spec, into: &result, index: &index, isForever: isForever)

        if !aurasObj.isEmpty { result["auras"] = .object(aurasObj) }
        if !spellsObj.isEmpty { result["spells"] = .object(spellsObj) }

        if rejectPixelOverflow && index - 1 > MainPixelLayout.maxCapacity {
            throw ConvertError("\(label): 状态、光环、冷却、天赋、替换技、时间轴和装备需要 \(index - 1) 格，超过单像素行 \(MainPixelLayout.maxCapacity) 格上限。")
        }

        try compileNameplates(spec, into: &result, warnings: &warnings, label: label,
                              supportsImprovedGarrote: supportsImprovedGarrote, rejectPixelOverflow: rejectPixelOverflow)
        try compileGroup(spec, into: &result, warnings: &warnings, label: label, rejectPixelOverflow: rejectPixelOverflow, isForever: isForever)

        return (result, warnings)
    }

    private static func compileStates(_ spec: LuaTable, into result: inout JSONObject, index: inout Int, isForever: Bool) {
        guard let states = spec.table("states") else { return }
        let hasEnglish = ClassStateCatalog.topCategories.contains { cat in
            guard let enCat = ClassStateCatalog.luaCategoryKey(cat) else { return false }
            return states.table(enCat) != nil
        }
        let hasLegacyChinese = ClassStateCatalog.topCategories.contains { states.table($0) != nil }
        if hasEnglish {
            for category in ClassStateCatalog.topCategories {
                guard let enCat = ClassStateCatalog.luaCategoryKey(category),
                      let tbl = states.table(enCat) else { continue }
                for stateName in ClassStateCatalog.orderedNames(in: category) {
                    guard let enField = ClassStateCatalog.luaFieldKey(category: category, name: stateName),
                          tbl.bool(enField) == true else { continue }
                    let key = ClassStateCatalog.isUnitPrefixCategory(category) ? (category + stateName) : stateName
                    addStateField(&result, name: key, step: index, skipCommon: true, classification: category)
                    if isRgbState(category: category, stateName: stateName), case .object(var rgbField) = result[key] {
                        if !isForever && isHealthRgbState(category: category, stateName: stateName) {
                            rgbField["type"] = .string(TimeValueEncoding.health256ToThousands)
                        }
                        rgbField["pixelFormat"] = .string("rgb24")
                        rgbField["payloadStep"] = .int(Int64(index + 1))
                        result[key] = .object(rgbField)
                        index += 2
                    } else {
                        index += 1
                    }
                }
            }
        } else if hasLegacyChinese {
            for category in ClassStateCatalog.topCategories {
                guard let list = states.table(category) else { continue }
                for item in list.ipairs() {
                    guard case .string(let raw) = item, !raw.isBlank else { continue }
                    let stateName = normalizeStateName(raw)
                    let key = ClassStateCatalog.isUnitPrefixCategory(category) ? (category + stateName) : stateName
                    addStateField(&result, name: key, step: index, skipCommon: true, classification: category)
                    if isRgbState(category: category, stateName: stateName), case .object(var rgbField) = result[key] {
                        if !isForever && isHealthRgbState(category: category, stateName: stateName) {
                            rgbField["type"] = .string(TimeValueEncoding.health256ToThousands)
                        }
                        rgbField["pixelFormat"] = .string("rgb24")
                        rgbField["payloadStep"] = .int(Int64(index + 1))
                        result[key] = .object(rgbField)
                        index += 2
                    } else {
                        index += 1
                    }
                }
            }
        } else {
            for item in states.ipairs() {
                guard case .string(let raw) = item, !raw.isBlank else { continue }
                let stateName = normalizeStateName(raw)
                let cat = ClassStateCatalog.findCategory(of: stateName) ?? ClassStateCatalog.categoryState
                addStateField(&result, name: stateName, step: index, skipCommon: true, classification: cat)
                if (stateName == "目标NPCID" || stateName == "地图" || stateName == "首领战"
                    || stateName == "失控技能ID" || stateName == "战斗时间"
                    || stateName == "大秘境时间(秒)" || stateName == "首领战时间(秒)"
                    || stateName == "计时器" || stateName == "循环计时器" || stateName == "战斗计时(秒)"
                    || isPowerRegenState(stateName) || isWeaponEnchantState(stateName)),
                   case .object(var rgbField) = result[stateName] {
                    if stateName == "目标NPCID" { rgbField["category"] = .string(ClassStateCatalog.categoryTarget) }
                    rgbField["pixelFormat"] = .string("rgb24")
                    rgbField["payloadStep"] = .int(Int64(index + 1))
                    result[stateName] = .object(rgbField)
                    index += 2
                } else {
                    index += 1
                }
            }
        }
    }

    private static func compileAuras(_ spec: LuaTable, index: inout Int, warnings: inout [String], label: String) -> JSONObject {
        var aurasObj = JSONObject()
        guard let auras = spec.table("auras") else { return aurasObj }
        let hasBoss = (1...5).contains { auras.table("boss\($0)") != nil }
        let nested = auras.table("player") != nil || auras.table("target") != nil || auras.table("focus") != nil || hasBoss
        if nested {
            if let player = auras.table("player") {
                let helpful = player.table("helpful")
                let harmful = player.table("harmful")
                appendAuraList(helpful ?? (harmful == nil ? player : nil), classification: "玩家", into: &aurasObj, index: &index, warnings: &warnings, label: label)
                let debuffs = ClassBlocksStore.parsePlayerDebuffs(harmful)
                for rank in debuffs.keys.sorted() {
                    guard let slot = debuffs[rank] else { continue }
                    if slot.remainingDuration {
                        aurasObj[PlayerDebuffLayout.fieldKey(rank: rank, metric: PlayerDebuffLayout.remainingDuration)] =
                            .object(field(step: index, type: "int", classification: PlayerDebuffLayout.harmfulCategory))
                        index += 1
                    }
                    if slot.totalDurationTime {
                        aurasObj[PlayerDebuffLayout.fieldKey(rank: rank, metric: PlayerDebuffLayout.totalDuration)] =
                            .object(field(step: index, type: "int", classification: PlayerDebuffLayout.harmfulCategory))
                        index += 1
                    }
                    if slot.hasEnabledDuration {
                        var iconField = field(step: index, type: "int", classification: PlayerDebuffLayout.harmfulCategory)
                        iconField["pixelFormat"] = .string("rgb24")
                        iconField["payloadStep"] = .int(Int64(index + 1))
                        aurasObj[PlayerDebuffLayout.fieldKey(rank: rank, metric: PlayerDebuffLayout.icon)] = .object(iconField)
                        index += 2
                    }
                }
            }
            if let target = auras.table("target") {
                appendAuraList(target.table("harmful"), classification: "目标减益", into: &aurasObj, index: &index, warnings: &warnings, label: label)
                appendAuraList(target.table("helpful"), classification: "目标增益", into: &aurasObj, index: &index, warnings: &warnings, label: label)
            }
            if let focus = auras.table("focus") {
                appendAuraList(focus.table("harmful"), classification: "焦点减益", into: &aurasObj, index: &index, warnings: &warnings, label: label)
                appendAuraList(focus.table("helpful"), classification: "焦点增益", into: &aurasObj, index: &index, warnings: &warnings, label: label)
            }
            for bossIdx in 1...5 {
                if let boss = auras.table("boss\(bossIdx)") {
                    appendAuraList(boss.table("harmful"), classification: "首领\(bossIdx)减益", into: &aurasObj, index: &index, warnings: &warnings, label: label)
                }
            }
        } else {
            appendAuraList(auras, classification: "玩家", into: &aurasObj, index: &index, warnings: &warnings, label: label)
        }
        return aurasObj
    }

    private static func appendAuraList(_ list: LuaTable?, classification: String, into aurasObj: inout JSONObject, index: inout Int, warnings: inout [String], label: String) {
        guard let list else { return }
        let scope: String = switch classification {
        case "目标减益": "target.harmful"
        case "目标增益": "target.helpful"
        case "焦点减益": "focus.harmful"
        case "焦点增益": "focus.helpful"
        case "首领1减益": "boss1.harmful"
        case "首领2减益": "boss2.harmful"
        case "首领3减益": "boss3.harmful"
        case "首领4减益": "boss4.harmful"
        case "首领5减益": "boss5.harmful"
        default: "player"
        }
        for item in list.ipairs() {
            guard case .table(let aura) = item else { continue }
            if aura.number("spellId") == nil && aura.table("spellIds") == nil {
                warnings.append("\(label): aura 缺少 spellId/spellIds，已跳过")
                continue
            }
            let rawName = aura.string("name")?.trimmed() ?? ""
            let name = rawName.isEmpty ? "未命名光环" : rawName
            let ids = readAuraIds(aura)
            guard let canonicalId = SpellFieldKey.canonicalAuraId(spellId: aura.number("spellId").map { Int64($0) }, spellIds: ids) else {
                warnings.append("\(label): aura“\(name)”缺少有效 spellId，已跳过")
                continue
            }
            let hp = aura.bool("highPrecision") == true
            aurasObj["\(scope).\(canonicalId).\(SpellFieldKey.auraValue)"] = .object(
                auraField(step: index, displayName: name, spellId: canonicalId, scope: scope, metric: SpellFieldKey.auraValue, aliases: ids, classification: classification, highPrecision: hp)
            )
            index += 1
            if readEnabledFlag(aura, key: "maxApps") {
                aurasObj["\(scope).\(canonicalId).\(SpellFieldKey.auraApplications)"] = .object(
                    auraField(step: index, displayName: ensureSuffix(name, "层数"), spellId: canonicalId, scope: scope, metric: SpellFieldKey.auraApplications, aliases: ids, classification: classification, highPrecision: false)
                )
                index += 1
            }
        }
    }

    private static func compileSpells(_ spec: LuaTable, index: inout Int, warnings: inout [String], label: String) -> JSONObject {
        var spellsObj = JSONObject()
        var countIds = Set<Int64>()
        guard let spells = spec.table("spells") else { return spellsObj }
        for item in spells.ipairs() {
            guard case .table(let s) = item else { continue }
            guard let rawId = s.number("spellId") else {
                warnings.append("\(label): spell 缺少 spellId，已跳过")
                continue
            }
            let id = Int64(rawId)
            let rawName = s.string("name")?.trimmed() ?? ""
            let name = rawName.isEmpty ? String(id) : rawName
            let hp = s.bool("highPrecision") == true

            spellsObj["\(id).\(SpellFieldKey.spellCooldown)"] = .object(
                spellField(step: index, displayName: name, spellId: id, metric: SpellFieldKey.spellCooldown, displayType: "冷却", highPrecision: hp)
            )
            index += 1

            let charge = s.bool("charge") == true
            if charge {
                spellsObj["\(id).\(SpellFieldKey.spellChargeCooldown)"] = .object(
                    spellField(step: index, displayName: ensureSuffix(name, "充能"), spellId: id, metric: SpellFieldKey.spellChargeCooldown, displayType: "充能", highPrecision: hp)
                )
                index += 1
            }

            let castCount = readEnabledFlag(s, key: "castCount")
            if charge {
                if countIds.insert(id).inserted {
                    spellsObj["\(id).\(SpellFieldKey.spellCount)"] = .object(
                        spellField(step: index, displayName: ensureSuffix(name, "层数"), spellId: id, metric: SpellFieldKey.spellCount, displayType: "充能层数")
                    )
                    index += 1
                }
            } else if castCount {
                if countIds.insert(id).inserted {
                    spellsObj["\(id).\(SpellFieldKey.spellCount)"] = .object(
                        spellField(step: index, displayName: ensureSuffix(name, "层数"), spellId: id, metric: SpellFieldKey.spellCount, displayType: "施法次数")
                    )
                    index += 1
                }
            }

            if s.bool("showDuration") == true {
                spellsObj["\(id).\(SpellFieldKey.spellDuration)"] = .object(
                    spellField(step: index, displayName: ensureSuffix(name, "总冷却"), spellId: id, metric: SpellFieldKey.spellDuration, displayType: "总冷却", highPrecision: hp)
                )
                index += 1
            }
        }
        return spellsObj
    }

    private static func compileTalents(_ spec: LuaTable, into result: inout JSONObject, index: inout Int, label: String) throws {
        guard let talents = spec.table("talents") else { return }
        var entries: [ClassBlocksStore.TalentEntry] = []
        for item in talents.ipairs() {
            guard case .table(let t) = item, let sid = t.number("spellId"), sid > 0, sid == sid.rounded(.towardZero) else {
                throw ConvertError("\(label): 天赋的法术 ID 必须是正整数。")
            }
            entries.append(ClassBlocksStore.TalentEntry(spellId: Int64(sid), name: t.string("name")?.trimmed() ?? ""))
        }
        try ClassBlocksStore.validateTalents(entries)
        for e in entries {
            var f = field(step: index, type: "int", classification: "天赋")
            f["displayName"] = .string(e.name)
            f["spellId"] = .int(e.spellId)
            result["talent.\(e.spellId)"] = .object(f)
            index += 1
        }
    }

    private static func compileOverrides(_ spec: LuaTable, into result: inout JSONObject, index: inout Int) throws {
        guard let table = spec.table("override") else { return }
        let entries = try ClassBlocksStore.parseOverrides(table)
        try ClassBlocksStore.validateOverrides(entries)
        for e in entries {
            var f = field(step: index, type: "int", classification: OverrideSpellLayout.category)
            f["displayName"] = .string(e.name)
            f["spellId"] = .int(e.originalId)
            result[OverrideSpellLayout.fieldKey(originalId: e.originalId)] = .object(f)
            index += 1
        }
    }

    private static func compileCurrentSpells(_ spec: LuaTable, into result: inout JSONObject, index: inout Int, label: String) throws {
        guard let table = spec.table("current") else { return }
        let items = try ClassBlocksStore.parseCurrentSpells(table)
        for id in items {
            let key = CurrentSpellLayout.prefix + id
            if result.contains(key) { throw ConvertError("\(label): 技能列队字段“\(key)”与已有状态重复。") }
            result[key] = .object(field(step: index, type: "bool", classification: CurrentSpellLayout.category))
            index += 1
        }
    }

    private static func compileUsableSpells(_ spec: LuaTable, into result: inout JSONObject, index: inout Int, label: String) throws {
        guard let table = spec.table("usable") else { return }
        let items = try ClassBlocksStore.parseUsableSpells(table)
        for entry in items {
            let key = UsableSpellLayout.prefix + entry.identifier
            if result.contains(key) { throw ConvertError("\(label): 技能可用字段“\(key)”与已有状态重复。") }
            result[key] = .object(field(step: index, type: "bool", classification: UsableSpellLayout.category))
            index += 1
        }
    }

    private static func compileEncounterTimeline(_ spec: LuaTable, into result: inout JSONObject, index: inout Int, supported: Bool) {
        guard supported, spec.bool("timeline") == true else { return }
        for slot in 1...EncounterTimelineStateLayout.slotCount {
            var spell = field(step: index, type: "int", classification: EncounterTimelineStateLayout.category)
            spell["pixelFormat"] = .string("rgb24")
            spell["payloadStep"] = .int(Int64(index + 1))
            result[EncounterTimelineStateLayout.spellIdField(slot: slot)] = .object(spell)
            result[EncounterTimelineStateLayout.remainingField(slot: slot)] = .object(
                field(step: index + 2, type: TimeValueEncoding.deciseconds, classification: EncounterTimelineStateLayout.category)
            )
            index += EncounterTimelineStateLayout.pixelsPerSlot
        }
    }

    private static func compileItems(_ spec: LuaTable, into result: inout JSONObject, index: inout Int, warnings: inout [String], label: String) {
        guard let items = spec.table("items") else { return }
        var list: [(id: Int64, name: String, isEquipped: Bool, highPrecision: Bool)] = []
        var seen = Set<Int64>()
        for entry in items.entries {
            guard case .int(let itemId)? = entry.key, itemId > 0, case .table(let tbl) = entry.value, seen.insert(itemId).inserted else { continue }
            let name = tbl.string("name")?.trimmed() ?? ""
            if name.isEmpty {
                warnings.append("\(label): itemId \(itemId) 缺少名称，已跳过")
                continue
            }
            list.append((itemId, name, tbl.bool("isEquipped") == true, tbl.bool("highPrecision") == true))
        }
        list.sort { $0.id < $1.id }
        for item in list {
            if result.contains(item.name) {
                warnings.append("\(label): 物品名称“\(item.name)”与已有状态字段重复，已跳过")
            } else {
                var f = field(step: index, type: item.highPrecision ? TimeValueEncoding.deciseconds : "int", classification: ClassStateCatalog.categoryItem)
                f["itemId"] = .int(item.id)
                f["isEquipped"] = .bool(item.isEquipped)
                result[item.name] = .object(f)
                index += 1
            }
        }
    }

    private static func compileEquippedItems(_ spec: LuaTable, into result: inout JSONObject, index: inout Int) {
        guard let table = spec.table("equippedItems") else { return }
        let slots = ClassBlocksStore.parseEquippedItems(table)
        for slot in slots.keys.sorted() {
            guard let cfg = slots[slot] else { continue }
            for (metric, isRgb) in EquippedItemLayout.enabledMetrics(slot: slot, entry: cfg) {
                let key = EquippedItemLayout.fieldKey(slot: slot, metric: metric)
                var f = field(step: index, type: "int", classification: EquippedItemLayout.category)
                f["displayName"] = .string(EquippedItemLayout.displayName(slot: slot, metric: metric))
                if isRgb {
                    f["pixelFormat"] = .string("rgb24")
                    f["payloadStep"] = .int(Int64(index + 1))
                    index += 2
                } else {
                    index += 1
                }
                result[key] = .object(f)
            }
        }
    }

    private static func compileTotems(_ spec: LuaTable, into result: inout JSONObject, index: inout Int) {
        guard let table = spec.table("totems") else { return }
        let slots = ClassBlocksStore.parseTotems(table)
        for slot in slots.keys.sorted() {
            guard let cfg = slots[slot] else { continue }
            for (metric, type, isRgb) in TotemLayout.enabledMetrics(cfg) {
                let key = TotemLayout.fieldKey(slot: slot, metric: metric)
                var f = field(step: index, type: type, classification: TotemLayout.category)
                f["displayName"] = .string(TotemLayout.displayName(slot: slot, metric: metric))
                if isRgb {
                    f["pixelFormat"] = .string("rgb24")
                    f["payloadStep"] = .int(Int64(index + 1))
                    index += 2
                } else {
                    index += 1
                }
                result[key] = .object(f)
            }
        }
    }

    private static func compileStats(_ spec: LuaTable, into result: inout JSONObject, index: inout Int, isForever: Bool) {
        guard let table = spec.table("stats") else { return }
        let enabled = ClassBlocksStore.parseStats(table)
        for def in PlayerStatLayout.supportedStats(isForever: isForever) {
            guard enabled.contains(def.key) else { continue }
            let key = PlayerStatLayout.fieldKey(def.key)
            var f = field(step: index, type: def.valueType, classification: PlayerStatLayout.category)
            f["displayName"] = .string(def.label)
            f["pixelFormat"] = .string("rgb24")
            f["payloadStep"] = .int(Int64(index + 1))
            index += PlayerStatLayout.pixelsPerStat
            result[key] = .object(f)
        }
    }

    private static func compileTraits(_ spec: LuaTable, into result: inout JSONObject, index: inout Int, isForever: Bool) {
        guard let table = spec.table("traits") else { return }
        let traits = TraitsConfig(spent: table.bool("spent") == true, ranks: table.bool("ranks") == true)
        guard traits.hasAny else { return }
        let start = index
        let treeCount = TraitsLayout.treeCount(isForever: isForever)
        var countField = field(step: index, type: "int", classification: TraitsLayout.category)
        countField["displayName"] = .string(TraitsLayout.countDisplayName)
        result[TraitsLayout.countField] = .object(countField)
        index += 1

        if traits.spent {
            for treeIndex in 1...treeCount {
                var sf = field(step: index, type: "int", classification: TraitsLayout.category)
                sf["displayName"] = .string(TraitsLayout.spentDisplayName(treeIndex: treeIndex, isForever: isForever))
                result[TraitsLayout.spentField(treeIndex: treeIndex)] = .object(sf)
                index += 1
            }
        }
        let hasClassCount = !isForever && traits.ranks
        if hasClassCount { index += 1 }

        var tJson = JSONObject()
        tJson["start"] = .int(Int64(start))
        tJson["spent"] = .bool(traits.spent)
        tJson["ranks"] = .bool(traits.ranks)
        if !isForever {
            tJson["treeCount"] = .int(Int64(treeCount))
            if hasClassCount { tJson["hasClassCount"] = .bool(true) }
        }
        result["traits"] = .object(tJson)
    }

    private static func compileGroup(
        _ spec: LuaTable,
        into result: inout JSONObject,
        warnings: inout [String],
        label: String,
        rejectPixelOverflow: Bool,
        isForever: Bool
    ) throws {
        guard let group = spec.table("group") else { return }
        let parsed = ClassBlocksStore.parseGroup(group)
        guard parsed.groupSwitch else { return }
        var groupJson = JSONObject()
        groupJson["start"] = .int(0)
        groupJson["row"] = .string(MainPixelLayout.groupRowName)

        var fieldCount = 0
        var healthRowFields = Set<String>()
        for f in parsed.state {
            if GroupStateLayout.isHealthRowField(f) {
                healthRowFields.insert(f)
                continue
            }
            fieldCount += 1
            groupJson[GroupStateLayout.displayName(f)] = .object(field(step: fieldCount, type: GroupStateLayout.fieldType(f)))
        }
        if !healthRowFields.isEmpty {
            var hr = JSONObject()
            hr["health"] = .bool(healthRowFields.contains("health"))
            hr["healthMax"] = .bool(healthRowFields.contains("healthMax"))
            hr["incomingHeals"] = .bool(healthRowFields.contains("incomingHeals"))
            hr["healAbsorbs"] = .bool(healthRowFields.contains("healAbsorbs"))
            hr["type"] = .string(isForever ? "int" : TimeValueEncoding.health256ToThousands)
            groupJson["healthRow"] = .object(hr)
        }

        for (idx, a) in parsed.auras.enumerated() {
            let auraName = a.name.isBlank ? "光环\(idx + 1)" : a.name.trimmed()
            let ids = ([a.spellId].compactMap { $0 } + a.spellIds).filter { $0 > 0 }
            guard let canonical = SpellFieldKey.canonicalAuraId(spellId: a.spellId, spellIds: ids) else {
                warnings.append("\(label): group aura“\(auraName)”缺少有效 spellId，已跳过")
                continue
            }
            fieldCount += 1
            groupJson["auras.\(canonical).\(SpellFieldKey.auraValue)"] = .object(
                auraField(step: fieldCount, displayName: auraName, spellId: canonical, scope: "group", metric: SpellFieldKey.auraValue, aliases: ids, highPrecision: a.highPrecision)
            )
            if (a.maxApps ?? 0) > 0 {
                fieldCount += 1
                groupJson["auras.\(canonical).\(SpellFieldKey.auraApplications)"] = .object(
                    auraField(step: fieldCount, displayName: ensureSuffix(auraName, "层数"), spellId: canonical, scope: "group", metric: SpellFieldKey.auraApplications, aliases: ids)
                )
            }
        }

        for rank in parsed.debuffs.keys.sorted() {
            guard let slot = parsed.debuffs[rank] else { continue }
            if slot.remainingDuration {
                fieldCount += 1
                groupJson[GroupStateLayout.debuffFieldName(rank: rank, metric: PlayerDebuffLayout.remainingDuration)] = .object(field(step: fieldCount, type: "int"))
            }
            if slot.totalDurationTime {
                fieldCount += 1
                groupJson[GroupStateLayout.debuffFieldName(rank: rank, metric: PlayerDebuffLayout.totalDuration)] = .object(field(step: fieldCount, type: "int"))
            }
            if slot.icon {
                fieldCount += 1
                var iconField = field(step: fieldCount, type: "int")
                iconField["pixelFormat"] = .string("rgb24")
                fieldCount += 1
                iconField["payloadStep"] = .int(Int64(fieldCount))
                groupJson[GroupStateLayout.debuffFieldName(rank: rank, metric: PlayerDebuffLayout.icon)] = .object(iconField)
            }
        }

        if fieldCount > 0 {
            groupJson["num"] = .int(Int64(fieldCount))
            let required = GroupStateLayout.slotCount * fieldCount
            if required > MainPixelLayout.maxCapacity {
                if rejectPixelOverflow {
                    throw ConvertError("\(label): 队伍需要 \(required) 格，超过单像素行 \(MainPixelLayout.maxCapacity) 格上限。")
                }
                warnings.append("\(label): 队伍像素需要 \(required) 格，超过上限，已停用队伍")
            } else {
                result["group"] = .object(groupJson)
            }
        }
    }

    private static func compileNameplates(
        _ spec: LuaTable,
        into result: inout JSONObject,
        warnings: inout [String],
        label: String,
        supportsImprovedGarrote: Bool,
        rejectPixelOverflow: Bool
    ) throws {
        let np = spec.table("nameplates")
        let regionStart = 1
        var npJson = JSONObject()
        npJson["start"] = .int(Int64(regionStart))
        npJson["row"] = .string(MainPixelLayout.nameplateRowName)
        npJson["mappingCount"] = .int(Int64(NameplateStateLayout.mappingFieldCount))
        npJson["healthPercent"] = .int(Int64(NameplateStateLayout.healthPercentOffset))
        npJson["range"] = .int(Int64(NameplateStateLayout.rangeOffset))
        npJson["combat"] = .int(Int64(NameplateStateLayout.combatOffset))
        npJson["auraStart"] = .int(Int64(NameplateStateLayout.auraStartOffset))

        var fieldCount = NameplateStateLayout.fixedFieldCount
        if let auraTable = np?.table("auras") {
            var arr: [JSONValue] = []
            for item in auraTable.ipairs() {
                guard case .table(let a) = item else { continue }
                let ids = readAuraIds(a)
                guard !ids.isEmpty else {
                    warnings.append("\(label): nameplates aura 缺少有效 spellId，已跳过")
                    continue
                }
                var aj = JSONObject()
                aj["name"] = .string(a.string("name")?.trimmed() ?? "")
                aj["spellId"] = .int(ids[0])
                aj["type"] = .string(a.bool("highPrecision") == true ? TimeValueEncoding.deciseconds : "int")
                fieldCount += 1
                aj["valueOffset"] = .int(Int64(fieldCount))
                if readEnabledFlag(a, key: "maxApps") {
                    fieldCount += 1
                    aj["appsOffset"] = .int(Int64(fieldCount))
                }
                if ids.count > 1 {
                    aj["spellIds"] = .array(ids.dropFirst().map { .int($0) })
                }
                arr.append(.object(aj))
            }
            npJson["auras"] = .array(arr)
        }

        if supportsImprovedGarrote && np?.bool("improvedGarrote") != false {
            fieldCount += 1
            npJson["improvedGarroteOffset"] = .int(Int64(fieldCount))
        }
        if np?.bool("threat") == true {
            fieldCount += 1
            npJson["threatOffset"] = .int(Int64(fieldCount))
        }
        if np?.bool("castSpell") == true {
            fieldCount += 1
            npJson["castSpellOffset"] = .int(Int64(fieldCount))
            fieldCount += 1
            npJson["castSpellPayloadOffset"] = .int(Int64(fieldCount))
        }
        if np?.bool("castCountdown") == true {
            fieldCount += 1
            npJson["castCountdownOffset"] = .int(Int64(fieldCount))
        }
        if np?.bool("target") == true {
            fieldCount += 1
            npJson["targetOffset"] = .int(Int64(fieldCount))
        }
        npJson["num"] = .int(Int64(fieldCount))

        let totalPixels = NameplateStateLayout.totalPixelCount(perSlotFieldCount: fieldCount)
        if totalPixels > MainPixelLayout.maxCapacity {
            if rejectPixelOverflow {
                throw ConvertError("\(label): 姓名板需要总计 \(totalPixels) 格，超过单像素行 \(MainPixelLayout.maxCapacity) 格上限。")
            }
            warnings.append("\(label): 姓名板需要 \(totalPixels) 格，超过上限，已停用姓名板")
        } else {
            for (idx, mappingName) in NameplateStateLayout.mappingFieldNames.enumerated() {
                var mf = field(step: NameplateStateLayout.mappingPixelIndex(regionStart: regionStart, mappingIndex1Based: idx + 1),
                               type: "int", classification: NameplateStateLayout.mappingClassification)
                mf["row"] = .string(MainPixelLayout.nameplateRowName)
                result[mappingName] = .object(mf)
            }
            result["nameplates"] = .object(npJson)
        }
    }

    // MARK: - Helpers

    private static func readAuraIds(_ aura: LuaTable) -> [Int64] {
        var result: [Int64] = []
        if let sid = aura.number("spellId"), sid > 0 { result.append(Int64(sid)) }
        if let arr = aura.table("spellIds") {
            for item in arr.ipairs() {
                if case .number(let n) = item, n > 0 {
                    let id = Int64(n)
                    if !result.contains(id) { result.append(id) }
                }
            }
        }
        return result
    }

    private static func readEnabledFlag(_ table: LuaTable, key: String) -> Bool {
        table.bool(key) == true || (table.number(key) ?? 0) > 0
    }

    private static func isHealthRgbState(category: String, stateName: String) -> Bool {
        ["当前生命值", "最大生命值", "治疗预估", "治疗吸收"].contains(stateName)
            && (category == ClassStateCatalog.categoryState || ClassStateCatalog.isUnitPrefixCategory(category))
    }

    private static func isWeaponEnchantState(_ name: String) -> Bool {
        name == "主手临时附魔" || name == "副手临时附魔"
    }

    private static func isPowerRegenState(_ name: String) -> Bool {
        name.hasSuffix("基础恢复") || name.hasSuffix("施法恢复")
    }

    private static func isRgbState(category: String, stateName: String) -> Bool {
        if isHealthRgbState(category: category, stateName: stateName) { return true }
        if (stateName == "战斗时间" || stateName == "失控技能ID") && category == ClassStateCatalog.categoryState { return true }
        if (stateName == "当前法力值" || stateName == "最大法力值") && category == ClassStateCatalog.categoryResource { return true }
        if category == ClassStateCatalog.categorySpecial && (isWeaponEnchantState(stateName)
            || stateName == "计时器" || stateName == "循环计时器" || stateName == "战斗计时(秒)") { return true }
        if category == ClassStateCatalog.categoryResource && isPowerRegenState(stateName) { return true }
        if (stateName == "地图" || stateName == "首领战" || stateName == "大秘境时间(秒)" || stateName == "首领战时间(秒)")
            && category == ClassStateCatalog.categoryRegion { return true }
        if stateName == "NPCID" && category == ClassStateCatalog.categoryTarget { return true }
        if stateName == "施法技能" && [
            ClassStateCatalog.categoryTarget, ClassStateCatalog.categoryFocus,
            ClassStateCatalog.categoryBoss1, ClassStateCatalog.categoryBoss2,
            ClassStateCatalog.categoryBoss3, ClassStateCatalog.categoryBoss4,
            ClassStateCatalog.categoryBoss5
        ].contains(category) { return true }
        return false
    }

    private static func addStateField(_ result: inout JSONObject, name: String, step: Int, skipCommon: Bool, classification: String) {
        if skipCommon && commonStateNames.contains(name) { return }
        let isUnitBool = ClassStateCatalog.isUnitPrefixCategory(classification)
            && (name == classification + "可攻击" || name == classification + "可协助" || name == classification + "存活")
        let type = (boolFieldNames.contains(name) || isUnitBool) ? "bool" : (TimeValueEncoding.stateType(name) ?? "int")
        result[name] = .object(field(step: step, type: type, classification: classification))
    }

    private static func field(step: Int, type: String, classification: String? = nil) -> JSONObject {
        var obj = JSONObject()
        obj["step"] = .int(Int64(step))
        obj["type"] = .string(type)
        if let classification, !classification.isBlank { obj["category"] = .string(classification) }
        return obj
    }

    private static func spellField(step: Int, displayName: String, spellId: Int64, metric: String, displayType: String, highPrecision: Bool = false) -> JSONObject {
        var obj = field(step: step, type: highPrecision ? TimeValueEncoding.deciseconds : "int")
        obj["displayName"] = .string(displayName)
        obj["spellId"] = .int(spellId)
        obj["metric"] = .string(metric)
        obj["displayType"] = .string(displayType)
        return obj
    }

    private static func auraField(step: Int, displayName: String, spellId: Int64, scope: String, metric: String, aliases: [Int64], classification: String? = nil, highPrecision: Bool = false) -> JSONObject {
        var obj = field(step: step, type: highPrecision ? TimeValueEncoding.deciseconds : "int", classification: classification)
        obj["displayName"] = .string(displayName)
        obj["spellId"] = .int(spellId)
        obj["scope"] = .string(scope)
        obj["metric"] = .string(metric)
        var dedup: [Int64] = []
        for id in aliases where id > 0 && !dedup.contains(id) { dedup.append(id) }
        obj["spellIds"] = .array(dedup.map { .int($0) })
        return obj
    }

    private static func ensureSuffix(_ name: String, _ suffix: String) -> String {
        name.hasSuffix(suffix) ? name : (name + suffix)
    }

    private static func normalizeStateName(_ name: String) -> String {
        if name == "法术失败" { return ModuleSpecialActions.insertSpellState }
        return ClassStateCatalog.normalizeName(name)
    }
}

public typealias ShigureConfigConverter = YonaguniConfigConverter
