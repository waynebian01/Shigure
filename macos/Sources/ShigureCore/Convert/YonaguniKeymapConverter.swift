import Foundation

/// 将 Yonaguni `core/{retail|forever}_classmacros.lua` 的 ClassMacros 展开为 `{Retail|Forever}/keymap/*.json`。
/// 使用 macOS 专属 1,146 槽热键池（对齐 Yonaguni `core/macro.lua` 的 `IsMacClient()` 分支），
/// 每组动态宏占 40 槽，`UnitMappingVersion = 4`。
public enum YonaguniKeymapConverter {
    public static let currentMappingVersion = 4
    public static let mappingVersionPropertyName = "UnitMappingVersion"

    public struct UpdateResult: Sendable {
        public let classMacrosPath: URL
        public let updatedFiles: [URL]
        public let warnings: [String]
    }

    public struct ParsedMacro: Sendable, Equatable {
        public let unit: Int
        public let spell: String
        public let condition: String
    }

    public struct MacroEntry: Sendable, Equatable {
        public let body: String
        public let comment: String?
        public init(body: String, comment: String?) {
            self.body = body
            self.comment = comment
        }
    }

    public static let classFileToId: [(String, Int)] = [
        ("WARRIOR", 1), ("PALADIN", 2), ("HUNTER", 3), ("ROGUE", 4), ("PRIEST", 5), ("DEATHKNIGHT", 6),
        ("SHAMAN", 7), ("MAGE", 8), ("WARLOCK", 9), ("MONK", 10), ("DRUID", 11), ("DEMONHUNTER", 12), ("EVOKER", 13)
    ]

    public static func updateFromClassMacros(
        _ classMacrosURL: URL,
        keymapDirectory: URL,
        isForever: Bool = false,
        selectedClassId: Int? = nil
    ) throws -> UpdateResult {
        let fm = FileManager.default
        guard fm.fileExists(atPath: classMacrosURL.path) else {
            throw ConvertError("找不到职业宏文件: \(classMacrosURL.path)")
        }
        try fm.createDirectory(at: keymapDirectory, withIntermediateDirectories: true)
        let lua = try TextFile.read(classMacrosURL)
        let assign = AddonLuaNames.assignment(in: lua, member: "ClassMacros")
        guard let classMacros = LuaLiteParser.extractAssignedTable(lua, assign) else {
            throw ConvertError("\(classMacrosURL.lastPathComponent) 中未找到 \(assign)")
        }

        var updated: [URL] = []
        var warnings: [String] = []
        var converted = 0

        for (classFile, classId) in classFileToId {
            if let selectedClassId, selectedClassId != classId { continue }
            guard let classTable = classMacros.table(classFile) else {
                if isForever {
                    let stale = keymapDirectory.appendingPathComponent(ClassNames.configFileName(classId).lowercased() + ".json")
                    try? fm.removeItem(at: stale)
                } else {
                    warnings.append("跳过 \(classFile): ClassMacros 中无此职业表")
                }
                continue
            }
            let fileName = ClassNames.configFileName(classId).lowercased() + ".json"
            let jsonURL = keymapDirectory.appendingPathComponent(fileName)
            let existing = loadExistingSpellNames(jsonURL)
            let (root, classWarnings) = try compileClassKeymap(classTable, existing: existing, classFile: classFile)
            warnings.append(contentsOf: classWarnings)
            let serialized = JSONWriter.indented(.object(root)) + "\n"
            if (try? TextFile.read(jsonURL)) != serialized {
                try AtomicFile.write(serialized, to: jsonURL, withBOM: false)
                updated.append(jsonURL)
            }
            converted += 1
        }
        guard converted > 0 else {
            throw ConvertError("未成功转换任何职业 keymap。")
        }
        return UpdateResult(classMacrosPath: classMacrosURL, updatedFiles: updated, warnings: warnings)
    }

    public static func compileClassKeymap(
        _ classTable: LuaTable,
        existing: ExistingSpellNames,
        classFile: String
    ) throws -> (JSONObject, [String]) {
        var warnings: [String] = []
        let dynamicTable = classTable.table("dynamicSpells")
        let staticSpells = readArrayEntries(classTable.table("staticSpells"))
        let specialSpells = readArrayEntries(classTable.table("specialSpells"))
        let dynamicSpells: [String]
        if let dynamicTable, dynamicTable.table("common") != nil {
            dynamicSpells = readArrayStrings(dynamicTable.table("common"))
        } else {
            dynamicSpells = readArrayStrings(dynamicTable)
        }
        let root = compileSlotMap(dynamicSpells, staticSpells, specialSpells, existing, context: classFile, warnings: &warnings)
        return (root, warnings)
    }

    static func compileSlotMap(
        _ dynamicSpells: [String],
        _ staticSpells: [MacroEntry],
        _ specialSpells: [MacroEntry],
        _ existing: ExistingSpellNames,
        context: String,
        warnings: inout [String]
    ) -> JSONObject {
        let macroKind = KeymapCatalog.macroKind
        let groupSize = GroupStateLayout.slotCount // 40
        let dynamicSlots = dynamicSpells.count * groupSize
        let requiredSlots = dynamicSlots + staticSpells.count + specialSpells.count
        if requiredSlots > macroKind.count {
            warnings.append("\(context): 槽位容量溢出，需要 \(requiredSlots) 个，最多 \(macroKind.count) 个；末尾 \(requiredSlots - macroKind.count) 个槽位不会写入 keymap")
        }

        var root = JSONObject()
        root[mappingVersionPropertyName] = .int(Int64(currentMappingVersion))
        for i in 1...macroKind.count {
            let hotkey = macroKind[i - 1]
            var unit = 0
            var spell = ""
            var macroCondition = ""

            if i <= dynamicSlots {
                let groupIndex = (i - 1) / groupSize
                let raidIdx = ((i - 1) % groupSize) + 1
                if groupIndex < dynamicSpells.count, !dynamicSpells[groupIndex].isBlank {
                    spell = dynamicSpells[groupIndex]
                    unit = raidIdx
                }
            } else {
                let relativeIndex = i - dynamicSlots - 1
                var entry: MacroEntry?
                var isStatic = false
                if relativeIndex < staticSpells.count {
                    entry = staticSpells[relativeIndex]
                    isStatic = true
                } else {
                    let specialIndex = relativeIndex - staticSpells.count
                    if specialIndex < specialSpells.count {
                        entry = specialSpells[specialIndex]
                    }
                }
                if let macroEntry = entry, !macroEntry.body.isEmpty {
                    let parsed = isStatic
                        ? parseStaticMacro(macroEntry.body, comment: macroEntry.comment)
                        : parseSpecialMacro(macroEntry.body, comment: macroEntry.comment)
                    unit = parsed.unit
                    spell = parsed.spell
                    macroCondition = parsed.condition
                }
                if isStatic, let macroEntry = entry, !macroEntry.body.isEmpty, isWeakSpellName(spell),
                   let preserved = existing.spellName(slot: i), !preserved.isBlank, !isWeakSpellName(preserved) {
                    warnings.append("\(context)[\(i)]: 保留原技能名「\(preserved)」（宏推导为「\(spell)」）")
                    spell = preserved
                }
            }

            var slot = JSONObject()
            slot["unit"] = .int(Int64(unit))
            slot["宏条件"] = .string(macroCondition)
            slot["技能"] = .string(spell)
            slot["热键"] = .string(hotkey)
            root[String(i)] = .object(slot)
        }
        return root
    }

    public static func isWeakSpellName(_ spell: String?) -> Bool {
        guard let spell, !spell.isBlank else { return true }
        return spell.hasPrefixIgnoringCase("item:")
    }

    // MARK: - 宏解析

    private static let stopCastingRegex = try! NSRegularExpression(pattern: #"^\s*/stopcasting\b"#, options: [.caseInsensitive])
    private static let castSequenceRegex = try! NSRegularExpression(pattern: #"^\s*/castsequence\b\s*(.*)$"#, options: [.caseInsensitive, .dotMatchesLineSeparators])
    private static let resetOptionRegex = try! NSRegularExpression(pattern: #"\breset\s*=\s*\S+\s*"#, options: [.caseInsensitive])
    private static let conditionRegex = try! NSRegularExpression(pattern: #"\[[^\]]*\]"#)
    private static let staticTargetRegex = try! NSRegularExpression(
        pattern: #"\[[^\]]*@(cursor|target|focus|player|mouseover|party[1-4]|raid(?:[1-9]|[123][0-9]|40)|boss[1-5]|arena[1-5])\b[^\]]*\]"#,
        options: [.caseInsensitive]
    )

    public static func parseStaticMacro(_ raw: String, comment: String? = nil) -> ParsedMacro {
        var unit = ReservedUnit.none
        let range = NSRange(raw.startIndex..., in: raw)
        if let match = staticTargetRegex.firstMatch(in: raw, range: range), let unitRange = Range(match.range(at: 1), in: raw) {
            unit = resolveUnitName(String(raw[unitRange]))
        }
        return ParsedMacro(unit: unit, spell: resolveSpellName(MacroEntry(body: raw, comment: comment)), condition: resolveConditions(raw))
    }

    public static func parseSpecialMacro(_ raw: String, comment: String? = nil) -> ParsedMacro {
        ParsedMacro(unit: ReservedUnit.none, spell: comment?.trimmed() ?? "", condition: "")
    }

    static func resolveConditions(_ raw: String) -> String {
        var conditions: [String] = []
        let range = NSRange(raw.startIndex..., in: raw)
        for match in conditionRegex.matches(in: raw, range: range) {
            guard let r = Range(match.range, in: raw) else { continue }
            let bracket = String(raw[r])
            guard bracket.count >= 2 else { continue }
            let inner = String(bracket.dropFirst().dropLast())
            for item in inner.split(separator: ",") {
                let trimmedItem = item.trimmingCharacters(in: .whitespacesAndNewlines)
                if trimmedItem.isEmpty || trimmedItem.hasPrefix("@") { continue }
                conditions.append(trimmedItem)
            }
        }
        return MacroConditionText.normalize(conditions.joined(separator: ", "))
    }

    static func resolveUnitName(_ raw: String) -> Int {
        var normalized = raw.trimmed()
        while normalized.hasPrefix("@") { normalized.removeFirst() }
        normalized = normalized.lowercased()
        if normalized.hasPrefix("party"), let idx = Int(normalized.dropFirst(5)), (1...4).contains(idx) {
            return idx + 1
        }
        if normalized.hasPrefix("raid"), let idx = Int(normalized.dropFirst(4)), (1...40).contains(idx) {
            return idx
        }
        if normalized.hasPrefix("boss"), let idx = Int(normalized.dropFirst(4)), (1...5).contains(idx) {
            return ReservedUnit.boss1 + idx - 1
        }
        if normalized.hasPrefix("arena"), let idx = Int(normalized.dropFirst(5)), (1...5).contains(idx) {
            return ReservedUnit.arena1 + idx - 1
        }
        switch normalized {
        case "player", "玩家", "41": return ReservedUnit.player
        case "target", "目标", "42": return ReservedUnit.target
        case "focus", "焦点", "43": return ReservedUnit.focus
        case "cursor", "地面", "44": return ReservedUnit.cursor
        case "mouseover", "鼠标", "45": return ReservedUnit.mouseover
        default: return ReservedUnit.none
        }
    }

    static func resolveSpellName(_ entry: MacroEntry) -> String {
        if let comment = entry.comment, !comment.isBlank { return comment.trimmed() }
        return deriveSpellName(entry.body)
    }

    public static func deriveSpellName(_ raw: String) -> String {
        var text = raw.replacingOccurrences(of: "\r\n", with: "\n").trimmed()
        if text.isEmpty { return "" }
        if stopCastingRegex.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)) != nil {
            return "停止施法"
        }
        if let match = castSequenceRegex.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)),
           let bodyRange = Range(match.range(at: 1), in: text) {
            var sequenceBody = String(text[bodyRange]).trimmed()
            sequenceBody = resetOptionRegex.stringByReplacingMatches(in: sequenceBody, range: NSRange(sequenceBody.startIndex..., in: sequenceBody), withTemplate: "").trimmed()
            for rawPart in splitTopLevel(sequenceBody, separator: ",") {
                let part = rawPart.trimmed()
                if part.isEmpty || part.equalsIgnoringCase("x") { continue }
                return stripConditions(part)
            }
        }
        let lines = text.split(separator: "\n").map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty }
        if let first = lines.first, first.hasPrefixIgnoringCase("item:") { return first.trimmed() }
        var i = lines.count - 1
        while i >= 0 {
            let line = lines[i]
            if line.hasPrefixIgnoringCase("/cast"), !line.hasPrefixIgnoringCase("/castsequence") {
                text = String(line.dropFirst("/cast".count)).trimmingLeadingWhitespace()
                break
            }
            if i == 0, !line.hasPrefix("/") { text = line }
            i -= 1
        }
        if text.hasPrefixIgnoringCase("/cast"), !text.hasPrefixIgnoringCase("/castsequence") {
            text = String(text.dropFirst("/cast".count)).trimmingLeadingWhitespace()
        }
        let firstBranch = text.split(separator: ";", maxSplits: 1, omittingEmptySubsequences: false).first.map { String($0).trimmed() } ?? ""
        let spell = stripConditions(firstBranch)
        return spell.isBlank ? "" : spell
    }

    static func splitTopLevel(_ text: String, separator: Character) -> [String] {
        var result: [String] = []
        var depth = 0
        var current = ""
        for ch in text {
            if ch == "[" { depth += 1 }
            else if ch == "]" && depth > 0 { depth -= 1 }
            else if ch == separator && depth == 0 {
                result.append(current); current = ""; continue
            }
            current.append(ch)
        }
        result.append(current)
        return result
    }

    static func stripConditions(_ text: String) -> String {
        conditionRegex.stringByReplacingMatches(in: text, range: NSRange(text.startIndex..., in: text), withTemplate: "").trimmed()
    }

    static func readArrayStrings(_ table: LuaTable?) -> [String] {
        guard let table else { return [] }
        return table.ipairs().compactMap { value in
            if case .string(let s) = value { return s.trimmed() }
            return nil
        }
    }

    static func readArrayEntries(_ table: LuaTable?) -> [MacroEntry] {
        guard let table else { return [] }
        var result: [MacroEntry] = []
        var index: Int64 = 1
        for value in table.ipairs() {
            guard case .string(let s) = value else { break }
            result.append(MacroEntry(body: s, comment: table.trailingComment(index)))
            index += 1
        }
        return result
    }

    public struct ExistingSpellNames: Sendable {
        public let fallback: [Int: String]
        public static let empty = ExistingSpellNames(fallback: [:])
        func spellName(slot: Int) -> String? { fallback[slot] }
    }

    public static func loadExistingSpellNames(_ jsonURL: URL) -> ExistingSpellNames {
        guard FileManager.default.fileExists(atPath: jsonURL.path),
              let text = try? TextFile.read(jsonURL),
              let root = try? JSONParser.parseObject(text) else { return .empty }
        var result: [Int: String] = [:]
        for (key, node) in root.entries {
            guard let id = Int(key), case .object(let entry) = node else { continue }
            let spell = JSONHelpers.getString(entry["技能"]) ?? JSONHelpers.getString(entry["spell"])
            if let spell, !spell.isBlank { result[id] = spell }
        }
        return ExistingSpellNames(fallback: result)
    }
}

public typealias ShigureKeymapConverter = YonaguniKeymapConverter

public extension String {
    func trimmingLeadingWhitespace() -> String {
        String(drop(while: \.isWhitespace))
    }
}
