import Foundation
import Compression

/// 单个版本（Retail / Forever）的图标包目录元数据。
public struct GameDataCatalogInfo: Sendable, Equatable {
    public let version: GameVersion
    public let build: String?
    public let locale: String
    public let spellCount: Int
    public let itemCount: Int

    public init(version: GameVersion, build: String?, locale: String, spellCount: Int, itemCount: Int) {
        self.version = version
        self.build = build
        self.locale = locale
        self.spellCount = spellCount
        self.itemCount = itemCount
    }
}

/// 单个版本的只读法术/物品目录接口（按版本隔离 ID、名称和图标读取）。
public protocol IconPackageCatalog: Sendable {
    var allSpellIds: [Int64] { get }
    var allItemIds: [Int64] { get }
    var spellIdsByName: [String: Int64] { get }
    var spellNamesById: [Int64: String] { get }
    var itemIdsByName: [String: Int64] { get }
    var itemNamesById: [Int64: String] { get }
    var hasItemDatabase: Bool { get }
    func spellIconData(_ spellId: Int64) -> Data?
    func itemIconData(_ itemId: Int64) -> Data?
}

/// 技能/物品图标数据包 `.shgpack` 只读访问（同时支持 v1 二进制包与 v2 ZIP 双版本包）。
///
/// - **v1 二进制包**（仅 Retail）：头 56 字节 `SHGICN1\0`，可选末尾 48 字节 `SHGITM1\0`。
/// - **v2 ZIP 容器**（Retail + Forever）：`manifest.json` + `catalogs/{Retail,Forever}/{spells,items}.json` + `icons/<sha256>.jpg`。
public final class ShgPackReader: @unchecked Sendable {
    public struct PackError: Error, CustomStringConvertible, Sendable {
        public let message: String
        public var description: String { message }
    }

    static let magic: [UInt8] = Array("SHGICN1\0".utf8)
    static let itemFooterMagic: [UInt8] = Array("SHGITM1\0".utf8)
    static let headerSize = 56
    static let recordSize = 12
    static let itemFooterSize = 48

    public let url: URL
    public let formatVersion: Int
    private let v1Catalog: V1Catalog?
    private let v2Archive: ZipArchiveReader?
    private let catalogs: [GameVersion: any IconPackageCatalog]
    private let infos: [GameVersion: GameDataCatalogInfo]

    public var isV2: Bool { formatVersion == 2 }
    public var hasForever: Bool { catalogs[.forever] != nil }
    public var fileSize: Int64 { (try? FileManager.default.attributesOfItem(atPath: url.path)[.size] as? Int64) ?? 0 }

    public func catalog(for version: GameVersion) -> (any IconPackageCatalog)? {
        catalogs[version]
    }

    public func info(for version: GameVersion) -> GameDataCatalogInfo? {
        infos[version]
    }

    // MARK: 正式服兼容快捷属性

    private var retailCatalog: (any IconPackageCatalog)? { catalogs[.retail] }
    public var hasItemDatabase: Bool { retailCatalog?.hasItemDatabase ?? false }
    public var allSpellIds: [Int64] { retailCatalog?.allSpellIds ?? [] }
    public var allItemIds: [Int64] { retailCatalog?.allItemIds ?? [] }
    public var spellIdsByName: [String: Int64] { retailCatalog?.spellIdsByName ?? [:] }
    public var spellNamesById: [Int64: String] { retailCatalog?.spellNamesById ?? [:] }
    public var itemIdsByName: [String: Int64] { retailCatalog?.itemIdsByName ?? [:] }
    public var itemNamesById: [Int64: String] { retailCatalog?.itemNamesById ?? [:] }

    public func spellIconData(_ spellId: Int64, version: GameVersion = .retail) -> Data? {
        catalogs[version]?.spellIconData(spellId)
    }

    public func itemIconData(_ itemId: Int64, version: GameVersion = .retail) -> Data? {
        catalogs[version]?.itemIconData(itemId)
    }

    public init(url: URL) throws {
        self.url = url
        let probeHandle = try FileHandle(forReadingFrom: url)
        let head = try probeHandle.read(upToCount: 8) ?? Data()
        try? probeHandle.close()
        guard head.count == 8 else { throw PackError(message: "数据包文件过小") }

        if Array(head) == Self.magic {
            let legacy = try V1Catalog(url: url)
            self.formatVersion = 1
            self.v1Catalog = legacy
            self.v2Archive = nil
            self.catalogs = [.retail: legacy]
            self.infos = [
                .retail: GameDataCatalogInfo(version: .retail, build: nil, locale: "原包导入",
                                             spellCount: legacy.allSpellIds.count, itemCount: legacy.allItemIds.count)
            ]
            return
        }

        // 尝试作为 v2 ZIP 数据包打开
        let zip = try ZipArchiveReader(url: url)
        struct Manifest: Decodable {
            struct CatalogDesc: Decodable {
                let version: String
                let build: String?
                let locale: String
                let spellCount: Int
                let itemCount: Int
                let spells: String
                let items: String
            }
            let formatVersion: Int
            let iconCount: Int
            let catalogs: [CatalogDesc]
        }
        struct EntryRow: Decodable {
            let id: Int64
            let name: String
            let icon: String?
        }

        guard let manifestData = try zip.readEntry("manifest.json", maxBytes: 2 * 1024 * 1024) else {
            throw PackError(message: "Unsupported spell icon package.")
        }
        let manifest = try JSONDecoder().decode(Manifest.self, from: manifestData)
        guard manifest.formatVersion == 2, (1...100_000).contains(manifest.iconCount), manifest.catalogs.count == 2 else {
            throw PackError(message: "不支持的数据包版本或目录结构")
        }

        var iconHashes = Set<String>()
        iconHashes.reserveCapacity(manifest.iconCount)
        for name in zip.entryNames where name.hasPrefix("icons/") && name.hasSuffix(".jpg") {
            let start = name.index(name.startIndex, offsetBy: 6)
            let end = name.index(name.endIndex, offsetBy: -4)
            let hash = String(name[start..<end])
            if hash.count == 64 { iconHashes.insert(hash) }
        }
        guard iconHashes.count == manifest.iconCount else {
            throw PackError(message: "数据包图标数量不一致")
        }

        var loadedCatalogs: [GameVersion: any IconPackageCatalog] = [:]
        var loadedInfos: [GameVersion: GameDataCatalogInfo] = [:]
        let decoder = JSONDecoder()
        for desc in manifest.catalogs {
            guard let ver = GameVersion(parsing: desc.version),
                  !desc.locale.isBlank,
                  (1...2_000_000).contains(desc.spellCount),
                  (0...2_000_000).contains(desc.itemCount),
                  desc.spells == "catalogs/\(ver.rawValue)/spells.json",
                  desc.items == "catalogs/\(ver.rawValue)/items.json",
                  loadedCatalogs[ver] == nil else {
                throw PackError(message: "技能/物品版本索引无效")
            }
            guard let spellData = try zip.readEntry(desc.spells, maxBytes: 256 * 1024 * 1024),
                  let itemData = try zip.readEntry(desc.items, maxBytes: 256 * 1024 * 1024) else {
                throw PackError(message: "数据包缺少 \(ver.rawValue) 目录文件")
            }
            let spells = try decoder.decode([EntryRow].self, from: spellData)
            let items = try decoder.decode([EntryRow].self, from: itemData)
            guard spells.count == desc.spellCount, items.count == desc.itemCount else {
                throw PackError(message: "版本目录记录数量不一致")
            }
            let cat = try V2Catalog(zip: zip,
                                    spells: spells.map { ($0.id, $0.name, $0.icon) },
                                    items: items.map { ($0.id, $0.name, $0.icon) },
                                    validIconHashes: iconHashes)
            loadedCatalogs[ver] = cat
            loadedInfos[ver] = GameDataCatalogInfo(version: ver, build: desc.build, locale: desc.locale,
                                                   spellCount: spells.count, itemCount: items.count)
        }
        guard loadedCatalogs[.retail] != nil, loadedCatalogs[.forever] != nil else {
            throw PackError(message: "v2 数据包必须同时包含 Retail 与 Forever 目录")
        }

        self.formatVersion = 2
        self.v1Catalog = nil
        self.v2Archive = zip
        self.catalogs = loadedCatalogs
        self.infos = loadedInfos
    }

    static func binarySearch(_ array: [Int64], _ value: Int64) -> Int? {
        var low = 0
        var high = array.count - 1
        while low <= high {
            let mid = (low + high) / 2
            if array[mid] == value { return mid }
            if array[mid] < value { low = mid + 1 } else { high = mid - 1 }
        }
        return nil
    }

    /// 校验文件可打开（下载后安装前）。
    public static func validate(_ url: URL) throws {
        _ = try ShgPackReader(url: url)
    }
}

// MARK: - V1 二进制目录实现（Retail-only）

private final class V1Catalog: IconPackageCatalog, @unchecked Sendable {
    private let handle: FileHandle
    private let lock = NSLock()
    private let spellIds: [Int64]
    private let spellIconIndices: [Int32]
    private let itemIds: [Int64]
    private let itemIconIndices: [Int32]
    private let iconOffsets: [Int64]
    private let iconLengths: [Int32]
    let spellIdsByName: [String: Int64]
    let spellNamesById: [Int64: String]
    let itemIdsByName: [String: Int64]
    let itemNamesById: [Int64: String]

    var hasItemDatabase: Bool { !itemIds.isEmpty }
    var allSpellIds: [Int64] { spellIds }
    var allItemIds: [Int64] { itemIds }

    init(url: URL) throws {
        let handle = try FileHandle(forReadingFrom: url)
        self.handle = handle
        let length = Int64(try handle.seekToEnd())
        func read(_ offset: Int64, _ count: Int) throws -> Data {
            try handle.seek(toOffset: UInt64(offset))
            guard let data = try handle.read(upToCount: count), data.count == count else {
                throw ShgPackReader.PackError(message: "数据包意外结束")
            }
            return data
        }
        let header = try read(0, ShgPackReader.headerSize)
        guard Array(header[0..<8]) == ShgPackReader.magic, header.int32(at: 8) == 1 else {
            throw ShgPackReader.PackError(message: "Unsupported spell icon package.")
        }
        let spellCount = Int(header.int32(at: 12))
        let iconCount = Int(header.int32(at: 16))
        let nameCount = Int(header.int32(at: 20))
        let spellMapOffset = header.int64(at: 24)
        let iconIndexOffset = header.int64(at: 32)
        let nameIndexOffset = header.int64(at: 40)
        let dataOffset = header.int64(at: 48)
        guard (1...2_000_000).contains(spellCount), (1...100_000).contains(iconCount), (0...2_000_000).contains(nameCount),
              spellMapOffset == Int64(ShgPackReader.headerSize),
              iconIndexOffset == spellMapOffset + Int64(spellCount * ShgPackReader.recordSize),
              nameIndexOffset == iconIndexOffset + Int64(iconCount * ShgPackReader.recordSize),
              dataOffset >= nameIndexOffset, dataOffset <= length else {
            throw ShgPackReader.PackError(message: "Invalid spell icon package header.")
        }

        let spellMap = try read(spellMapOffset, spellCount * ShgPackReader.recordSize)
        var ids = [Int64](repeating: 0, count: spellCount)
        var idx = [Int32](repeating: 0, count: spellCount)
        for i in 0..<spellCount {
            let id = spellMap.int64(at: i * ShgPackReader.recordSize)
            let icon = spellMap.int32(at: i * ShgPackReader.recordSize + 8)
            guard id > 0, i == 0 || id > ids[i - 1], icon >= 0, Int(icon) < iconCount else {
                throw ShgPackReader.PackError(message: "Invalid spell map in icon package.")
            }
            ids[i] = id
            idx[i] = icon
        }
        spellIds = ids
        spellIconIndices = idx

        let iconIndex = try read(iconIndexOffset, iconCount * ShgPackReader.recordSize)
        var offsets = [Int64](repeating: 0, count: iconCount)
        var lengths = [Int32](repeating: 0, count: iconCount)
        for i in 0..<iconCount {
            let offset = iconIndex.int64(at: i * ShgPackReader.recordSize)
            let len = iconIndex.int32(at: i * ShgPackReader.recordSize + 8)
            guard offset >= dataOffset, (512...(10 * 1024 * 1024)).contains(len), offset <= length - Int64(len) else {
                throw ShgPackReader.PackError(message: "Invalid image index in icon package.")
            }
            offsets[i] = offset
            lengths[i] = len
        }
        iconOffsets = offsets
        iconLengths = lengths

        var namesById: [Int64: String] = [:]
        var idsByName: [String: Int64] = [:]
        let nameTable = try read(nameIndexOffset, Int(dataOffset - nameIndexOffset))
        var pos = 0
        for _ in 0..<nameCount {
            guard pos + 12 <= nameTable.count else { throw ShgPackReader.PackError(message: "Invalid name index in icon package.") }
            let id = nameTable.int64(at: pos)
            let byteLength = Int(nameTable.int32(at: pos + 8))
            pos += 12
            guard id > 0, (1...4096).contains(byteLength), pos + byteLength <= nameTable.count else {
                throw ShgPackReader.PackError(message: "Invalid name index in icon package.")
            }
            let name = String(decoding: nameTable[(nameTable.startIndex + pos)..<(nameTable.startIndex + pos + byteLength)], as: UTF8.self)
            pos += byteLength
            if !name.isBlank {
                if idsByName[name] == nil { idsByName[name] = id }
                if namesById[id] == nil { namesById[id] = name }
            }
        }
        guard pos == nameTable.count else { throw ShgPackReader.PackError(message: "Spell icon package index size mismatch.") }
        spellIdsByName = idsByName
        spellNamesById = namesById

        var itemIdList: [Int64] = []
        var itemIconList: [Int32] = []
        var itemNames: [Int64: String] = [:]
        var itemIdsByNameMap: [String: Int64] = [:]
        if length >= dataOffset + Int64(ShgPackReader.itemFooterSize) {
            let footerOffset = length - Int64(ShgPackReader.itemFooterSize)
            let footer = try read(footerOffset, ShgPackReader.itemFooterSize)
            if Array(footer[0..<8]) == ShgPackReader.itemFooterMagic {
                let itemCount = Int(footer.int32(at: 8))
                let itemNameCount = Int(footer.int32(at: 12))
                let itemMapOffset = footer.int64(at: 16)
                let itemNameOffset = footer.int64(at: 24)
                guard (1...2_000_000).contains(itemCount), (0...2_000_000).contains(itemNameCount), itemMapOffset >= dataOffset,
                      itemNameOffset == itemMapOffset + Int64(itemCount * ShgPackReader.recordSize), itemNameOffset <= footerOffset else {
                    throw ShgPackReader.PackError(message: "Invalid item extension footer in icon package.")
                }
                let itemMap = try read(itemMapOffset, itemCount * ShgPackReader.recordSize)
                itemIdList = [Int64](repeating: 0, count: itemCount)
                itemIconList = [Int32](repeating: 0, count: itemCount)
                for i in 0..<itemCount {
                    let id = itemMap.int64(at: i * ShgPackReader.recordSize)
                    let icon = itemMap.int32(at: i * ShgPackReader.recordSize + 8)
                    guard id > 0, i == 0 || id > itemIdList[i - 1], icon >= 0, Int(icon) < iconCount else {
                        throw ShgPackReader.PackError(message: "Invalid item map in icon package.")
                    }
                    itemIdList[i] = id
                    itemIconList[i] = icon
                }
                let itemNameTable = try read(itemNameOffset, Int(footerOffset - itemNameOffset))
                var p = 0
                for _ in 0..<itemNameCount {
                    guard p + 12 <= itemNameTable.count else { throw ShgPackReader.PackError(message: "Invalid item name index in icon package.") }
                    let id = itemNameTable.int64(at: p)
                    let byteLength = Int(itemNameTable.int32(at: p + 8))
                    p += 12
                    guard id > 0, (1...4096).contains(byteLength), p + byteLength <= itemNameTable.count else {
                        throw ShgPackReader.PackError(message: "Invalid item name index in icon package.")
                    }
                    let name = String(decoding: itemNameTable[(itemNameTable.startIndex + p)..<(itemNameTable.startIndex + p + byteLength)], as: UTF8.self)
                    p += byteLength
                    if !name.isBlank {
                        if itemIdsByNameMap[name] == nil { itemIdsByNameMap[name] = id }
                        if itemNames[id] == nil { itemNames[id] = name }
                    }
                }
                guard p == itemNameTable.count else { throw ShgPackReader.PackError(message: "Item name table size mismatch in icon package.") }
            }
        }
        itemIds = itemIdList
        itemIconIndices = itemIconList
        itemNamesById = itemNames
        itemIdsByName = itemIdsByNameMap
    }

    deinit { try? handle.close() }

    func spellIconData(_ spellId: Int64) -> Data? {
        guard let index = ShgPackReader.binarySearch(spellIds, spellId) else { return nil }
        return iconBlob(Int(spellIconIndices[index]))
    }

    func itemIconData(_ itemId: Int64) -> Data? {
        guard let index = ShgPackReader.binarySearch(itemIds, itemId) else { return nil }
        return iconBlob(Int(itemIconIndices[index]))
    }

    private func iconBlob(_ iconIndex: Int) -> Data? {
        lock.withLock {
            do {
                try handle.seek(toOffset: UInt64(iconOffsets[iconIndex]))
                let data = try handle.read(upToCount: Int(iconLengths[iconIndex]))
                return data?.count == Int(iconLengths[iconIndex]) ? data : nil
            } catch {
                return nil
            }
        }
    }
}

// MARK: - V2 ZIP 目录实现（Retail / Forever 独立隔离 + 共享 SHA-256 图标池）

private final class V2Catalog: IconPackageCatalog, @unchecked Sendable {
    private let zip: ZipArchiveReader
    let allSpellIds: [Int64]
    let allItemIds: [Int64]
    let spellIdsByName: [String: Int64]
    let spellNamesById: [Int64: String]
    let itemIdsByName: [String: Int64]
    let itemNamesById: [Int64: String]
    private let spellIconHashes: [Int64: String]
    private let itemIconHashes: [Int64: String]

    var hasItemDatabase: Bool { !allItemIds.isEmpty }

    init(
        zip: ZipArchiveReader,
        spells: [(Int64, String, String?)],
        items: [(Int64, String, String?)],
        validIconHashes: Set<String>
    ) throws {
        self.zip = zip
        var sIds: [Int64] = []
        sIds.reserveCapacity(spells.count)
        var sNames: [Int64: String] = [:]
        var sByName: [String: Int64] = [:]
        var sIcons: [Int64: String] = [:]
        var prev: Int64 = 0
        for (id, name, icon) in spells {
            guard id > prev, name.count <= 4096 else { throw ShgPackReader.PackError(message: "法术记录顺序或名称无效") }
            if let icon, !validIconHashes.contains(icon) { throw ShgPackReader.PackError(message: "法术图标引用无效: \(icon)") }
            prev = id
            sIds.append(id)
            sNames[id] = name
            if !name.isBlank, sByName[name] == nil { sByName[name] = id }
            if let icon { sIcons[id] = icon }
        }

        var iIds: [Int64] = []
        iIds.reserveCapacity(items.count)
        var iNames: [Int64: String] = [:]
        var iByName: [String: Int64] = [:]
        var iIcons: [Int64: String] = [:]
        prev = 0
        for (id, name, icon) in items {
            guard id > prev, name.count <= 4096 else { throw ShgPackReader.PackError(message: "物品记录顺序或名称无效") }
            if let icon, !validIconHashes.contains(icon) { throw ShgPackReader.PackError(message: "物品图标引用无效: \(icon)") }
            prev = id
            iIds.append(id)
            iNames[id] = name
            if !name.isBlank, iByName[name] == nil { iByName[name] = id }
            if let icon { iIcons[id] = icon }
        }

        self.allSpellIds = sIds
        self.allItemIds = iIds
        self.spellNamesById = sNames
        self.spellIdsByName = sByName
        self.itemNamesById = iNames
        self.itemIdsByName = iByName
        self.spellIconHashes = sIcons
        self.itemIconHashes = iIcons
    }

    func spellIconData(_ spellId: Int64) -> Data? {
        guard let hash = spellIconHashes[spellId] else { return nil }
        return try? zip.readEntry("icons/\(hash).jpg", maxBytes: 10 * 1024 * 1024)
    }

    func itemIconData(_ itemId: Int64) -> Data? {
        guard let hash = itemIconHashes[itemId] else { return nil }
        return try? zip.readEntry("icons/\(hash).jpg", maxBytes: 10 * 1024 * 1024)
    }
}

// MARK: - 轻量纯 Swift 随机读取 ZIP 解析器（支持 STORE / DEFLATE 与 ZIP64）

final class ZipArchiveReader: @unchecked Sendable {
    struct Entry: Sendable {
        let name: String
        let method: UInt16
        let compressedSize: UInt64
        let uncompressedSize: UInt64
        let localHeaderOffset: UInt64
    }

    private let handle: FileHandle
    private let lock = NSLock()
    private let fileSize: UInt64
    private let entriesByName: [String: Entry]
    let entryNames: [String]

    init(url: URL) throws {
        let handle = try FileHandle(forReadingFrom: url)
        self.handle = handle
        let total = try handle.seekToEnd()
        self.fileSize = total
        guard total >= 22 else { throw ShgPackReader.PackError(message: "无效的 ZIP 数据包") }

        let tailSize = Int(min(total, 65_557))
        let tailOffset = total - UInt64(tailSize)
        try handle.seek(toOffset: tailOffset)
        guard let tail = try handle.read(upToCount: tailSize), tail.count == tailSize else {
            throw ShgPackReader.PackError(message: "无法读取 ZIP 结尾目录")
        }

        // 查找 EOCD (0x06054b50)
        var eocdPos: Int?
        for i in stride(from: tail.count - 22, through: 0, by: -1) {
            if tail.uint32(at: i) == 0x06054b50 {
                eocdPos = i
                break
            }
        }
        guard let eocd = eocdPos else { throw ShgPackReader.PackError(message: "找不到 ZIP EOCD 记录") }

        var entryCount = UInt64(tail.uint16(at: eocd + 10))
        var cdSize = UInt64(tail.uint32(at: eocd + 12))
        var cdOffset = UInt64(tail.uint32(at: eocd + 16))

        // 检查 ZIP64 EOCD Locator (0x07064b50)
        if eocd >= 20, tail.uint32(at: eocd - 20) == 0x07064b50 {
            let z64Offset = tail.uint64(at: eocd - 12)
            if z64Offset + 56 <= total {
                try handle.seek(toOffset: z64Offset)
                if let z64 = try handle.read(upToCount: 56), z64.count == 56, z64.uint32(at: 0) == 0x06064b50 {
                    entryCount = z64.uint64(at: 32)
                    cdSize = z64.uint64(at: 40)
                    cdOffset = z64.uint64(at: 48)
                }
            }
        }

        guard cdOffset + cdSize <= total, entryCount <= 200_000 else {
            throw ShgPackReader.PackError(message: "ZIP 中央目录越界或条目数超限")
        }
        try handle.seek(toOffset: cdOffset)
        guard let cd = try handle.read(upToCount: Int(cdSize)), cd.count == Int(cdSize) else {
            throw ShgPackReader.PackError(message: "无法读取 ZIP 中央目录")
        }

        var map: [String: Entry] = [:]
        map.reserveCapacity(Int(entryCount))
        var names: [String] = []
        names.reserveCapacity(Int(entryCount))

        var pos = 0
        for _ in 0..<entryCount {
            guard pos + 46 <= cd.count, cd.uint32(at: pos) == 0x02014b50 else {
                throw ShgPackReader.PackError(message: "ZIP 中央目录记录损坏")
            }
            let method = cd.uint16(at: pos + 10)
            var compSize = UInt64(cd.uint32(at: pos + 20))
            var uncompSize = UInt64(cd.uint32(at: pos + 24))
            let nameLen = Int(cd.uint16(at: pos + 28))
            let extraLen = Int(cd.uint16(at: pos + 30))
            let commentLen = Int(cd.uint16(at: pos + 32))
            var localOffset = UInt64(cd.uint32(at: pos + 42))
            pos += 46
            guard pos + nameLen + extraLen + commentLen <= cd.count else {
                throw ShgPackReader.PackError(message: "ZIP 中央目录条目截断")
            }
            let name = String(decoding: cd[(cd.startIndex + pos)..<(cd.startIndex + pos + nameLen)], as: UTF8.self)
            let extraStart = pos + nameLen
            if extraLen >= 4, (compSize == 0xFFFF_FFFF || uncompSize == 0xFFFF_FFFF || localOffset == 0xFFFF_FFFF) {
                var ep = extraStart
                let extraEnd = extraStart + extraLen
                while ep + 4 <= extraEnd {
                    let headerId = cd.uint16(at: ep)
                    let dataSize = Int(cd.uint16(at: ep + 2))
                    ep += 4
                    if headerId == 0x0001, ep + dataSize <= extraEnd {
                        var z = ep
                        if uncompSize == 0xFFFF_FFFF, z + 8 <= ep + dataSize { uncompSize = cd.uint64(at: z); z += 8 }
                        if compSize == 0xFFFF_FFFF, z + 8 <= ep + dataSize { compSize = cd.uint64(at: z); z += 8 }
                        if localOffset == 0xFFFF_FFFF, z + 8 <= ep + dataSize { localOffset = cd.uint64(at: z); z += 8 }
                        break
                    }
                    ep += dataSize
                }
            }
            pos += nameLen + extraLen + commentLen
            guard map[name] == nil else {
                throw ShgPackReader.PackError(message: "ZIP 包含重复路径: \(name)")
            }
            map[name] = Entry(name: name, method: method, compressedSize: compSize,
                              uncompressedSize: uncompSize, localHeaderOffset: localOffset)
            names.append(name)
        }
        self.entriesByName = map
        self.entryNames = names
    }

    deinit { try? handle.close() }

    func readEntry(_ name: String, maxBytes: Int) throws -> Data? {
        guard let entry = entriesByName[name] else { return nil }
        guard entry.uncompressedSize <= UInt64(maxBytes) else {
            throw ShgPackReader.PackError(message: "ZIP 条目超出允许大小: \(name)")
        }
        let rawCompressed: Data = try lock.withLock {
            guard entry.localHeaderOffset + 30 <= fileSize else {
                throw ShgPackReader.PackError(message: "ZIP 本地文件头越界: \(name)")
            }
            try handle.seek(toOffset: entry.localHeaderOffset)
            guard let local = try handle.read(upToCount: 30), local.count == 30, local.uint32(at: 0) == 0x04034b50 else {
                throw ShgPackReader.PackError(message: "ZIP 本地文件头损坏: \(name)")
            }
            let nameLen = UInt64(local.uint16(at: 26))
            let extraLen = UInt64(local.uint16(at: 28))
            let dataStart = entry.localHeaderOffset + 30 + nameLen + extraLen
            guard dataStart + entry.compressedSize <= fileSize else {
                throw ShgPackReader.PackError(message: "ZIP 条目数据越界: \(name)")
            }
            try handle.seek(toOffset: dataStart)
            if entry.compressedSize == 0 { return Data() }
            guard let payload = try handle.read(upToCount: Int(entry.compressedSize)),
                  payload.count == Int(entry.compressedSize) else {
                throw ShgPackReader.PackError(message: "无法读取 ZIP 条目数据: \(name)")
            }
            return payload
        }

        switch entry.method {
        case 0:
            return rawCompressed
        case 8:
            let expected = Int(entry.uncompressedSize)
            if expected == 0 { return Data() }
            var output = Data(count: expected)
            let decodedCount = output.withUnsafeMutableBytes { dstBuf in
                rawCompressed.withUnsafeBytes { srcBuf in
                    guard let dst = dstBuf.bindMemory(to: UInt8.self).baseAddress,
                          let src = srcBuf.bindMemory(to: UInt8.self).baseAddress else { return 0 }
                    return compression_decode_buffer(dst, expected, src, rawCompressed.count, nil, COMPRESSION_ZLIB)
                }
            }
            guard decodedCount == expected else {
                throw ShgPackReader.PackError(message: "ZIP DEFLATE 解压失败: \(name)")
            }
            return output
        default:
            throw ShgPackReader.PackError(message: "不支持的 ZIP 压缩方式 \(entry.method): \(name)")
        }
    }
}

extension Data {
    func uint16(at offset: Int) -> UInt16 {
        var value: UInt16 = 0
        _ = Swift.withUnsafeMutableBytes(of: &value) { copyBytes(to: $0, from: (startIndex + offset)..<(startIndex + offset + 2)) }
        return UInt16(littleEndian: value)
    }

    func uint32(at offset: Int) -> UInt32 {
        var value: UInt32 = 0
        _ = Swift.withUnsafeMutableBytes(of: &value) { copyBytes(to: $0, from: (startIndex + offset)..<(startIndex + offset + 4)) }
        return UInt32(littleEndian: value)
    }

    func uint64(at offset: Int) -> UInt64 {
        var value: UInt64 = 0
        _ = Swift.withUnsafeMutableBytes(of: &value) { copyBytes(to: $0, from: (startIndex + offset)..<(startIndex + offset + 8)) }
        return UInt64(littleEndian: value)
    }

    func int32(at offset: Int) -> Int32 {
        var value: Int32 = 0
        _ = Swift.withUnsafeMutableBytes(of: &value) { copyBytes(to: $0, from: (startIndex + offset)..<(startIndex + offset + 4)) }
        return Int32(littleEndian: value)
    }

    func int64(at offset: Int) -> Int64 {
        var value: Int64 = 0
        _ = Swift.withUnsafeMutableBytes(of: &value) { copyBytes(to: $0, from: (startIndex + offset)..<(startIndex + offset + 8)) }
        return Int64(littleEndian: value)
    }
}
