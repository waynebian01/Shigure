import AppKit
import Observation
import ShigureCore

/// 技能/物品图标与名称目录（对应 C# SpellIconCatalog）。
/// 支持 v2 数据包的 Retail / Forever 版本隔离：配置/宏/模块读取编辑版本，实时诊断读取运行版本。
@MainActor
@Observable
final class IconCatalogStore {
    let packageURL: URL
    private(set) var reader: ShgPackReader?
    private(set) var version = 0
    private(set) var loadError: String?
    /// 当前界面默认查询版本（未显式传 version 时使用）。
    var activeVersion: GameVersion = .retail

    private struct VersionKey: Hashable {
        let version: GameVersion
        let id: Int64
    }

    @ObservationIgnored private var spellImages: [VersionKey: NSImage] = [:]
    @ObservationIgnored private var itemImages: [VersionKey: NSImage] = [:]
    @ObservationIgnored private var classImages: [Int: NSImage] = [:]
    @ObservationIgnored private var specImages: [String: NSImage] = [:]
    private var registeredSpellNames: [GameVersion: [Int64: String]] = [.retail: [:], .forever: [:]]
    private var registeredSpellIds: [GameVersion: [String: Int64]] = [.retail: [:], .forever: [:]]
    private var registeredItemNames: [GameVersion: [Int64: String]] = [.retail: [:], .forever: [:]]
    private var registeredItemIds: [GameVersion: [String: Int64]] = [.retail: [:], .forever: [:]]

    /// 内置的特殊动作/物品图标（Resources/Icons/Spell）。
    private static let namedResources: [String: String] = [
        ModuleSpecialActions.pauseSpell: "pause.png",
        ModuleSpecialActions.oneKeySpell: "one-key-spell.png",
        ModuleSpecialActions.failedSpell: "auto-insert-spell.png",
        ModuleSpecialActions.failedItem: "auto-insert-spell.png",
        "鲁莽药水": "recklessness-potion.jpg",
        "圣光潜力": "lights-potential.jpg",
        "光注法力药水": "light-infused-mana-potion.jpg",
        "十字军打击": "crusader-strike.png",
        "停止施法": "stop-casting.png"
    ]
    private static let spellIdResources: [Int64: String] = [241288: "recklessness-potion.jpg", 241308: "lights-potential.jpg", 241300: "light-infused-mana-potion.jpg"]
    @ObservationIgnored private var namedImages: [String: NSImage] = [:]

    init(packageURL: URL) {
        self.packageURL = packageURL
        reload()
    }

    var isPackageAvailable: Bool { reader != nil }
    var isV2Package: Bool { reader?.isV2 ?? false }
    var hasForeverCatalog: Bool { reader?.hasForever ?? false }
    var isItemDatabaseAvailable: Bool { isItemDatabaseAvailable(for: activeVersion) }
    var packageSizeMiB: Double { Double(reader?.fileSize ?? 0) / 1024 / 1024 }

    func isItemDatabaseAvailable(for ver: GameVersion) -> Bool {
        reader?.catalog(for: ver)?.hasItemDatabase ?? false
    }

    func catalogInfo(for ver: GameVersion) -> GameDataCatalogInfo? {
        reader?.info(for: ver)
    }

    func reload() {
        spellImages.removeAll()
        itemImages.removeAll()
        classImages.removeAll()
        specImages.removeAll()
        if FileManager.default.fileExists(atPath: packageURL.path) {
            do {
                reader = try ShgPackReader(url: packageURL)
                loadError = nil
            } catch {
                reader = nil
                loadError = "\(error)"
            }
        } else {
            reader = nil
            loadError = nil
        }
        version += 1
    }

    // MARK: 名称

    func register(spellId: Int64, name: String?, overwrite: Bool = false, version ver: GameVersion? = nil) {
        let target = ver ?? activeVersion
        guard spellId > 0, let name = name?.trimmed(), !name.isEmpty else { return }
        registeredSpellIds[target, default: [:]][name] = spellId
        if overwrite || registeredSpellNames[target]?[spellId] == nil {
            registeredSpellNames[target, default: [:]][spellId] = name
        }
    }

    func registerItem(itemId: Int64, name: String?, version ver: GameVersion? = nil) {
        let target = ver ?? activeVersion
        guard itemId > 0, let name = name?.trimmed(), !name.isEmpty else { return }
        registeredItemIds[target, default: [:]][name] = itemId
        if registeredItemNames[target]?[itemId] == nil {
            registeredItemNames[target, default: [:]][itemId] = name
        }
    }

    func spellName(_ spellId: Int64, version ver: GameVersion? = nil) -> String? {
        let target = ver ?? activeVersion
        return registeredSpellNames[target]?[spellId] ?? reader?.catalog(for: target)?.spellNamesById[spellId]
    }

    func itemName(_ itemId: Int64, version ver: GameVersion? = nil) -> String? {
        let target = ver ?? activeVersion
        return registeredItemNames[target]?[itemId] ?? reader?.catalog(for: target)?.itemNamesById[itemId]
    }

    func spellId(named name: String, version ver: GameVersion? = nil) -> Int64? {
        let target = ver ?? activeVersion
        let key = name.trimmed()
        return registeredSpellIds[target]?[key] ?? reader?.catalog(for: target)?.spellIdsByName[key]
    }

    func itemId(named name: String, version ver: GameVersion? = nil) -> Int64? {
        if let parsed = Self.parseItemReference(name) { return parsed }
        let target = ver ?? activeVersion
        let key = name.trimmed()
        return registeredItemIds[target]?[key] ?? reader?.catalog(for: target)?.itemIdsByName[key]
    }

    static func parseItemReference(_ text: String) -> Int64? {
        let trimmed = text.trimmed()
        guard let range = trimmed.range(of: #"item:(\d+)"#, options: String.CompareOptions([.regularExpression, .caseInsensitive])) else { return nil }
        let digits = trimmed[range].dropFirst(5)
        guard let id = Int64(digits), id > 0 else { return nil }
        return id
    }

    var spellSuggestions: [(id: Int64, name: String)] { spellSuggestions(for: activeVersion) }
    var itemSuggestions: [(id: Int64, name: String)] { itemSuggestions(for: activeVersion) }

    func spellSuggestions(for ver: GameVersion) -> [(id: Int64, name: String)] {
        guard let cat = reader?.catalog(for: ver) else { return [] }
        return cat.allSpellIds.map { ($0, cat.spellNamesById[$0] ?? "") }
    }

    func itemSuggestions(for ver: GameVersion) -> [(id: Int64, name: String)] {
        guard let cat = reader?.catalog(for: ver), cat.hasItemDatabase else { return [] }
        return cat.allItemIds.map { ($0, cat.itemNamesById[$0] ?? "") }
    }

    // MARK: 图标

    private static func normalizedForMenu(_ image: NSImage) -> NSImage {
        image.size = NSSize(width: 16, height: 16)
        return image
    }

    func image(id: Int64, isItem: Bool, version ver: GameVersion? = nil) -> NSImage? {
        isItem ? itemImage(id, version: ver) : spellImage(id, version: ver)
    }

    func spellImage(_ spellId: Int64, version ver: GameVersion? = nil) -> NSImage? {
        _ = version
        guard spellId > 0 else { return nil }
        let target = ver ?? activeVersion
        let cacheKey = VersionKey(version: target, id: spellId)
        if let cached = spellImages[cacheKey] { return cached }
        var image: NSImage?
        if target.isRetail, let resource = Self.spellIdResources[spellId] { image = loadResource(resource) }
        if image == nil, let data = reader?.spellIconData(spellId, version: target) { image = NSImage(data: data).map(Self.normalizedForMenu) }
        if let image { spellImages[cacheKey] = image }
        return image
    }

    func itemImage(_ itemId: Int64, version ver: GameVersion? = nil) -> NSImage? {
        _ = version
        guard itemId > 0 else { return nil }
        let target = ver ?? activeVersion
        let cacheKey = VersionKey(version: target, id: itemId)
        if let cached = itemImages[cacheKey] { return cached }
        var image: NSImage?
        if target.isRetail, let resource = Self.spellIdResources[itemId] { image = loadResource(resource) }
        if image == nil, let data = reader?.itemIconData(itemId, version: target) { image = NSImage(data: data).map(Self.normalizedForMenu) }
        if let image { itemImages[cacheKey] = image }
        return image
    }

    func image(named name: String?, version ver: GameVersion? = nil) -> NSImage? {
        guard let name = name?.trimmed(), !name.isEmpty else { return nil }
        if let resource = Self.namedResources[name] { return loadResource(resource) }
        if let spellId = spellId(named: name, version: ver), let image = spellImage(spellId, version: ver) { return image }
        if let itemId = itemId(named: name, version: ver) { return itemImage(itemId, version: ver) }
        return nil
    }

    private func loadResource(_ fileName: String) -> NSImage? {
        if let cached = namedImages[fileName] { return cached }
        let base = (fileName as NSString).deletingPathExtension
        let ext = (fileName as NSString).pathExtension
        guard let url = Bundle.main.url(forResource: base, withExtension: ext, subdirectory: "Icons/Spell"), let image = NSImage(contentsOf: url).map(Self.normalizedForMenu) else { return nil }
        namedImages[fileName] = image
        return image
    }

    func classImage(_ classId: Int) -> NSImage? {
        if let cached = classImages[classId] { return cached }
        let name = ClassNames.configFileName(classId).lowercased()
        guard let url = Bundle.main.url(forResource: name, withExtension: "jpg", subdirectory: "Icons/Class") else { return nil }
        guard let image = NSImage(contentsOf: url) else { return nil }
        classImages[classId] = image
        return image
    }

    func specImage(classId: Int, specId: Int) -> NSImage? {
        guard let name = ClassNames.specIconFileName(classId: classId, specId: specId),
              let url = Bundle.main.url(forResource: name, withExtension: "jpg", subdirectory: "Icons/Spec") else { return nil }
        let key = "\(classId):\(specId)"
        if let cached = specImages[key] { return cached }
        guard let image = NSImage(contentsOf: url) else { return nil }
        specImages[key] = image
        return image
    }
}
