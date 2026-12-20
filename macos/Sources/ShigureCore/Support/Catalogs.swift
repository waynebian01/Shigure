import Foundation

// MARK: - 首领、地下城、团队副本 JSON 目录（按版本从 {Retail|Forever}/config/*.json 读取）

public struct InstanceCatalogEntry: Sendable, Equatable, Hashable, Identifiable {
    public let index: Int
    public let instanceId: Int
    public let name: String
    public let expansion: String
    public let kind: String // "地下城" | "团队副本"
    public var id: String { "\(kind):\(instanceId):\(index)" }
}

public struct BossCatalogEntry: Sendable, Equatable, Hashable, Identifiable {
    public let orderId: Int
    public let encounterId: Int
    public let name: String
    public let instanceName: String
    public let instanceId: Int
    public let instanceType: String
    public let expansion: String
    public var id: String { "\(instanceId):\(encounterId):\(orderId)" }
}

public struct DungeonSpellEntry: Sendable, Equatable, Hashable, Identifiable {
    public let spellId: Int64
    public let name: String
    public let iconId: Int64
    public let instanceId: Int
    public let instanceName: String
    public let instanceType: String
    public let expansion: String
    public let encounterId: Int
    public let encounterName: String
    public let npc: String
    public let spellType: String
    public let wowClass: String
    public var id: String { "\(instanceId):\(encounterId):\(spellId):\(npc):\(spellType)" }
}

public struct TraitCatalogEntry: Sendable, Equatable, Hashable, Identifiable {
    public let spellId: Int64
    public let name: String
    public let classId: Int
    public let treeIndex: Int
    public let treeName: String
    public var id: String { "\(classId):\(treeIndex):\(spellId)" }
}

public enum GameCatalogLoader {
    public static func loadInstances(configDirectory: URL) -> (dungeons: [InstanceCatalogEntry], raids: [InstanceCatalogEntry]) {
        let dungeons = readInstances(file: configDirectory.appendingPathComponent("dungeons.json"), defaultKind: "地下城")
        let raids = readInstances(file: configDirectory.appendingPathComponent("raids.json"), defaultKind: "团队副本")
        return (dungeons, raids)
    }

    private static func readInstances(file: URL, defaultKind: String) -> [InstanceCatalogEntry] {
        guard let text = try? TextFile.read(file), let root = try? JSONParser.parse(text) else { return [] }
        let items: [JSONValue]
        if case .array(let arr) = root { items = arr }
        else if case .object(let obj) = root, let arr = obj.array("instances") ?? obj.array("dungeons") ?? obj.array("raids") ?? obj.array("items") { items = arr }
        else { return [] }
        var out: [InstanceCatalogEntry] = []
        for (idx, item) in items.enumerated() {
            guard case .object(let obj) = item else { continue }
            let index = JSONHelpers.getInt(obj["index"]) ?? JSONHelpers.getInt(obj["id"]) ?? (idx + 1)
            let instanceId = JSONHelpers.getInt(obj["instanceId"]) ?? JSONHelpers.getInt(obj["mapId"]) ?? index
            let name = JSONHelpers.getString(obj["name"]) ?? ""
            let exp = JSONHelpers.getString(obj["expansion"]) ?? ""
            let kind = JSONHelpers.getString(obj["type"]) ?? defaultKind
            if !name.isBlank {
                out.append(InstanceCatalogEntry(index: index, instanceId: instanceId, name: name, expansion: exp, kind: kind))
            }
        }
        return out
    }

    public static func loadBosses(configDirectory: URL) -> [BossCatalogEntry] {
        let file = configDirectory.appendingPathComponent("bosses.json")
        guard let text = try? TextFile.read(file), let root = try? JSONParser.parse(text) else { return [] }
        var out: [BossCatalogEntry] = []
        if case .object(let obj) = root, let instances = obj.array("instances") ?? obj.array("dungeons") ?? obj.array("bosses") {
            parseBossList(instances, into: &out)
        } else if case .array(let arr) = root {
            parseBossList(arr, into: &out)
        }
        return out
    }

    private static func parseBossList(_ items: [JSONValue], into out: inout [BossCatalogEntry]) {
        for item in items {
            guard case .object(let obj) = item else { continue }
            if let bosses = obj.array("bosses") {
                let instName = JSONHelpers.getString(obj["name"]) ?? JSONHelpers.getString(obj["instance"]) ?? ""
                let instId = JSONHelpers.getInt(obj["instanceId"]) ?? JSONHelpers.getInt(obj["id"]) ?? 0
                let instType = JSONHelpers.getString(obj["type"]) ?? ""
                let exp = JSONHelpers.getString(obj["expansion"]) ?? ""
                for bNode in bosses {
                    guard case .object(let b) = bNode else { continue }
                    let order = JSONHelpers.getInt(b["id"]) ?? 0
                    let name = JSONHelpers.getString(b["name"]) ?? ""
                    let encIds = (b.array("encounterIds")?.compactMap { JSONHelpers.getInt($0) } ?? [])
                    let sourceId = JSONHelpers.getInt(b["sourceId"]) ?? JSONHelpers.getInt(b["encounterId"])
                    let allIds = encIds.isEmpty ? [sourceId].compactMap { $0 } : encIds
                    for eid in allIds where eid > 0 {
                        out.append(BossCatalogEntry(orderId: order, encounterId: eid, name: name,
                                                    instanceName: instName, instanceId: instId,
                                                    instanceType: instType, expansion: exp))
                    }
                }
            } else {
                let order = JSONHelpers.getInt(obj["id"]) ?? 0
                let name = JSONHelpers.getString(obj["name"]) ?? ""
                let instName = JSONHelpers.getString(obj["instance"]) ?? JSONHelpers.getString(obj["dungeon"]) ?? ""
                let instId = JSONHelpers.getInt(obj["instanceId"]) ?? 0
                let instType = JSONHelpers.getString(obj["type"]) ?? ""
                let exp = JSONHelpers.getString(obj["expansion"]) ?? ""
                let encIds = (obj.array("encounterIds")?.compactMap { JSONHelpers.getInt($0) } ?? [])
                let sourceId = JSONHelpers.getInt(obj["sourceId"]) ?? JSONHelpers.getInt(obj["encounterId"])
                let allIds = encIds.isEmpty ? [sourceId].compactMap { $0 } : encIds
                for eid in allIds where eid > 0 {
                    out.append(BossCatalogEntry(orderId: order, encounterId: eid, name: name,
                                                instanceName: instName, instanceId: instId,
                                                instanceType: instType, expansion: exp))
                }
            }
        }
    }

    public static func loadDungeonSpells(runtimeDirectory: URL) -> [DungeonSpellEntry] {
        let file = runtimeDirectory.appendingPathComponent("spell_icons.json")
        guard let text = try? TextFile.read(file), let root = try? JSONParser.parse(text) else { return [] }
        let items: [JSONValue]
        if case .array(let arr) = root { items = arr }
        else if case .object(let obj) = root, let arr = obj.array("spells") ?? obj.array("items") { items = arr }
        else { return [] }

        let (dungeons, raids) = loadInstances(configDirectory: runtimeDirectory.appendingPathComponent("config", isDirectory: true))
        let instanceById = Dictionary((dungeons + raids).map { ($0.instanceId, $0) }, uniquingKeysWith: { a, _ in a })
        let bosses = loadBosses(configDirectory: runtimeDirectory.appendingPathComponent("config", isDirectory: true))
        let bossByEnc = Dictionary(bosses.map { ($0.encounterId, $0) }, uniquingKeysWith: { a, _ in a })

        var out: [DungeonSpellEntry] = []
        out.reserveCapacity(items.count)
        for node in items {
            guard case .object(let obj) = node else { continue }
            let spellId = JSONHelpers.getLong(obj["spellId"]) ?? JSONHelpers.getLong(obj["id"]) ?? 0
            guard spellId > 0 else { continue }
            let instId = JSONHelpers.getInt(obj["instanceId"]) ?? 0
            let encId = JSONHelpers.getInt(obj["encounterId"]) ?? 0
            let inst = instanceById[instId]
            let boss = bossByEnc[encId]
            out.append(DungeonSpellEntry(
                spellId: spellId,
                name: JSONHelpers.getString(obj["name"]) ?? JSONHelpers.getString(obj["spellName"]) ?? "",
                iconId: JSONHelpers.getLong(obj["iconId"]) ?? 0,
                instanceId: instId,
                instanceName: inst?.name ?? JSONHelpers.getString(obj["instance"]) ?? "",
                instanceType: inst?.kind ?? JSONHelpers.getString(obj["instanceType"]) ?? "",
                expansion: inst?.expansion ?? JSONHelpers.getString(obj["expansion"]) ?? "",
                encounterId: encId,
                encounterName: boss?.name ?? JSONHelpers.getString(obj["boss"]) ?? "",
                npc: JSONHelpers.getString(obj["npc"]) ?? "",
                spellType: JSONHelpers.getString(obj["type"]) ?? "",
                wowClass: JSONHelpers.getString(obj["class"]) ?? ""
            ))
        }
        return out
    }

    public static func loadTraits(configDirectory: URL) -> [TraitCatalogEntry] {
        let file = configDirectory.appendingPathComponent("traits.json")
        guard let text = try? TextFile.read(file), let root = try? JSONParser.parse(text) else { return [] }
        var out: [TraitCatalogEntry] = []
        guard case .object(let obj) = root else { return out }
        for (classKey, node) in obj.entries {
            guard let classId = Int(classKey) ?? ClassNames.classId(forConfigFileName: classKey),
                  case .object(let classObj) = node else { continue }
            if let trees = classObj.array("trees") {
                for (tIdx, treeNode) in trees.enumerated() {
                    guard case .object(let tObj) = treeNode else { continue }
                    let tName = JSONHelpers.getString(tObj["name"]) ?? "天赋树\(tIdx + 1)"
                    for entry in tObj.array("talents") ?? tObj.array("traits") ?? [] {
                        guard case .object(let eObj) = entry,
                              let sid = JSONHelpers.getLong(eObj["spellId"]), sid > 0 else { continue }
                        out.append(TraitCatalogEntry(spellId: sid, name: JSONHelpers.getString(eObj["name"]) ?? "",
                                                     classId: classId, treeIndex: tIdx + 1, treeName: tName))
                    }
                }
            }
        }
        return out
    }
}
