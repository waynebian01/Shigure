import Foundation

/// 运行时热键解析器接口（供模块逻辑使用）。
public protocol KeymapResolver: Sendable {
    func hotkey(unit: Int?, spell: String, macroCondition: String?) -> String?
    func hotkey(unit: Int?, spellId: Int64, macroCondition: String?) -> String?
    var currentFailedSpells: [Int: Int64] { get }
    var currentOneKeySpells: [Int: Int64] { get }
    var currentInsertItems: [Int: Int64] { get }
    var currentSpellIndices: [Int64: Int] { get }
    var currentSpellNames: [Int64: String] { get }
    var currentItemIndices: [Int64: Int] { get }
    var currentItemNames: [Int64: String] { get }
}

/// 某职业/专精的 keymap 快照（值类型，可缓存）。
public struct KeymapSelection: KeymapResolver, Sendable {
    struct TripleKey: Hashable { let unit: Int; let spell: String; let condition: String }

    public let classId: Int?
    public let specId: Int?
    public let version: GameVersion
    var hotkeys: [TripleKey: String] = [:]
    public private(set) var currentSpellIndices: [Int64: Int] = [:]
    public private(set) var currentSpellNames: [Int64: String] = [:]
    public private(set) var currentItemIndices: [Int64: Int] = [:]
    public private(set) var currentItemNames: [Int64: String] = [:]
    public let currentFailedSpells: [Int: Int64]
    public let currentOneKeySpells: [Int: Int64]
    public let currentInsertItems: [Int: Int64]

    public static let empty = KeymapSelection(classId: nil, specId: nil, version: .retail, failed: [:], oneKey: [:], insertItems: [:])

    init(classId: Int?, specId: Int?, version: GameVersion = .retail, failed: [Int: Int64], oneKey: [Int: Int64], insertItems: [Int: Int64]) {
        self.classId = classId
        self.specId = specId
        self.version = version
        currentFailedSpells = failed
        currentOneKeySpells = oneKey
        currentInsertItems = insertItems
    }

    /// 加载：Yonaguni class Lua 的 spellsList/itemsList（索引与名称）+ 对应版本 keymap JSON。
    public static func load(paths: AppPaths, config: ConfigService, classId: Int?, specId: Int?, version: GameVersion = .retail) -> KeymapSelection {
        var selection = KeymapSelection(classId: classId, specId: specId, version: version,
                                        failed: config.failedSpells(classId: classId),
                                        oneKey: config.oneKeySpells(classId: classId),
                                        insertItems: config.insertItems(classId: classId))
        selection.loadSpellIndices(paths: paths, classId: classId, isForever: version.isForever)
        let url = KeymapCatalog.resolveKeymapFile(keymapDirectory: paths.keymapDirectory(for: version),
                                                  keymapName: config.keymapName(classId: classId))
        guard FileManager.default.fileExists(atPath: url.path),
              let text = try? TextFile.read(url),
              let root = try? JSONParser.parseObject(text) else { return selection }
        selection.loadEntries(root: root, specId: specId)
        return selection
    }

    mutating func loadEntries(root: JSONObject, specId: Int?) {
        let mappingVersion = JSONHelpers.getInt(root[YonaguniKeymapConverter.mappingVersionPropertyName]) ?? 3
        var entries = root
        if let specId, let specRoot = root.object("专精"), let specEntries = specRoot.object(String(specId)) {
            entries = specEntries
        }
        for (_, node) in entries.entries {
            guard case .object(let entry) = node else { continue }
            let rawUnit = JSONHelpers.getInt(entry["unit"]) ?? 0
            let spell = JSONHelpers.getString(entry["spell"]) ?? JSONHelpers.getString(entry["技能"])
            let hotkey = JSONHelpers.getString(entry["hotkey"]) ?? JSONHelpers.getString(entry["热键"])
            let (legacyUnit, macroCondition) = MacroConditionText.normalizeLegacyUnit(rawUnit, JSONHelpers.getString(entry["宏条件"]))
            let unit = ReservedUnit.upgradeLegacyKeymapUnit(legacyUnit, version: mappingVersion)
            guard let spell, !spell.isBlank, let hotkey, !hotkey.isBlank else { continue }
            hotkeys[TripleKey(unit: unit, spell: spell, condition: macroCondition)] = hotkey
        }
    }

    mutating func loadSpellIndices(paths: AppPaths, classId: Int?, isForever: Bool) {
        guard let classId else { return }
        let url = paths.classLuaFile(classId: classId, isForever: isForever)
        guard let document = try? ClassBlocksStore.load(url) else { return }
        for spell in document.spellsList where spell.spellId > 0 {
            if currentSpellIndices[spell.spellId] == nil { currentSpellIndices[spell.spellId] = spell.index }
            if !spell.name.isBlank, currentSpellNames[spell.spellId] == nil { currentSpellNames[spell.spellId] = spell.name.trimmed() }
        }
        for item in document.itemsList where item.itemId > 0 {
            if currentItemIndices[item.itemId] == nil { currentItemIndices[item.itemId] = item.index }
            if !item.name.isBlank, currentItemNames[item.itemId] == nil { currentItemNames[item.itemId] = item.name.trimmed() }
        }
    }

    /// 测试/离线构造。
    public static func make(entries: [(unit: Int, spell: String, condition: String?, hotkey: String)],
                            spellIndices: [Int64: Int] = [:], spellNames: [Int64: String] = [:],
                            itemIndices: [Int64: Int] = [:], itemNames: [Int64: String] = [:],
                            failed: [Int: Int64] = [:], oneKey: [Int: Int64] = [:], insertItems: [Int: Int64] = [:]) -> KeymapSelection {
        var s = KeymapSelection(classId: nil, specId: nil, failed: failed, oneKey: oneKey, insertItems: insertItems)
        for e in entries {
            let (unit, condition) = MacroConditionText.normalizeLegacyUnit(e.unit, e.condition)
            s.hotkeys[TripleKey(unit: unit, spell: e.spell, condition: condition)] = e.hotkey
        }
        s.currentSpellIndices = spellIndices
        s.currentSpellNames = spellNames
        s.currentItemIndices = itemIndices
        s.currentItemNames = itemNames
        return s
    }

    public var isEmpty: Bool { hotkeys.isEmpty }

    /// v1.2.4.1 精确匹配 `(unit, spell, macroCondition)`，nil/空字符串表示“无宏条件”，不回退到同技能的其他宏条件。
    public func hotkey(unit: Int?, spell: String, macroCondition: String?) -> String? {
        let normalizedUnit = unit ?? 0
        let normalizedCondition = MacroConditionText.normalize(macroCondition)
        return hotkeys[TripleKey(unit: normalizedUnit, spell: spell, condition: normalizedCondition)]
    }

    public func hotkey(unit: Int?, spellId: Int64, macroCondition: String?) -> String? {
        guard let spell = currentSpellNames[spellId] else { return nil }
        return hotkey(unit: unit, spell: spell, macroCondition: macroCondition)
    }
}

/// 按 (version, classId, specId) 缓存 KeymapSelection。
public final class KeymapService: @unchecked Sendable {
    private let paths: AppPaths
    private let config: ConfigService
    private let version: GameVersion
    private let lock = NSLock()
    private var current: KeymapSelection = .empty

    public init(paths: AppPaths, config: ConfigService, version: GameVersion = .retail) {
        self.paths = paths
        self.config = config
        self.version = version
    }

    public func select(classId: Int?, specId: Int?) -> KeymapSelection {
        lock.lock()
        defer { lock.unlock() }
        if current.version == version, current.classId == classId, current.specId == specId, !current.isEmpty {
            return current
        }
        current = KeymapSelection.load(paths: paths, config: config, classId: classId, specId: specId, version: version)
        return current
    }
}
