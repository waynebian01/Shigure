import Foundation
import Testing
@testable import ShigureCore

@Suite("图标包 v2 ZIP 双版本读取")
struct ShgPackV2Tests {
    /// 构造一个未压缩（STORE, method=0）的标准 ZIP 字节流用于纯单元测试。
    private static func makeZip(entries: [(name: String, data: Data)]) -> Data {
        var out = Data()
        var centralDir = Data()
        func appendU16(_ d: inout Data, _ v: UInt16) {
            var le = v.littleEndian
            d.append(Data(bytes: &le, count: 2))
        }
        func appendU32(_ d: inout Data, _ v: UInt32) {
            var le = v.littleEndian
            d.append(Data(bytes: &le, count: 4))
        }

        for entry in entries {
            let nameBytes = Data(entry.name.utf8)
            let offset = UInt32(out.count)
            let size = UInt32(entry.data.count)
            // Local file header
            appendU32(&out, 0x04034B50)
            appendU16(&out, 20) // version
            appendU16(&out, 0)  // flags
            appendU16(&out, 0)  // method STORE
            appendU16(&out, 0)  // mod time
            appendU16(&out, 0)  // mod date
            appendU32(&out, 0)  // crc32 (unused by reader)
            appendU32(&out, size)
            appendU32(&out, size)
            appendU16(&out, UInt16(nameBytes.count))
            appendU16(&out, 0)  // extra len
            out.append(nameBytes)
            out.append(entry.data)

            // Central directory header
            appendU32(&centralDir, 0x02014B50)
            appendU16(&centralDir, 20)
            appendU16(&centralDir, 20)
            appendU16(&centralDir, 0)
            appendU16(&centralDir, 0)
            appendU16(&centralDir, 0)
            appendU16(&centralDir, 0)
            appendU32(&centralDir, 0)
            appendU32(&centralDir, size)
            appendU32(&centralDir, size)
            appendU16(&centralDir, UInt16(nameBytes.count))
            appendU16(&centralDir, 0)
            appendU16(&centralDir, 0)
            appendU16(&centralDir, 0)
            appendU16(&centralDir, 0)
            appendU32(&centralDir, 0)
            appendU32(&centralDir, offset)
            centralDir.append(nameBytes)
        }

        let cdOffset = UInt32(out.count)
        out.append(centralDir)
        // End of central directory
        appendU32(&out, 0x06054B50)
        appendU16(&out, 0)
        appendU16(&out, 0)
        appendU16(&out, UInt16(entries.count))
        appendU16(&out, UInt16(entries.count))
        appendU32(&out, UInt32(centralDir.count))
        appendU32(&out, cdOffset)
        appendU16(&out, 0)
        return out
    }

    @Test("读取 v2 ZIP 双版本目录与图标（Retail 与 Forever 隔离）")
    func readV2DualVersionPack() throws {
        try Fixtures.withTempDirectory { dir in
            let hashA = String(repeating: "a", count: 64)
            let hashB = String(repeating: "b", count: 64)
            let manifest = """
            {
              "formatVersion": 2,
              "iconCount": 2,
              "catalogs": [
                {
                  "version": "Retail",
                  "build": "12.0.1",
                  "locale": "zhCN",
                  "spellCount": 1,
                  "itemCount": 1,
                  "spells": "catalogs/Retail/spells.json",
                  "items": "catalogs/Retail/items.json"
                },
                {
                  "version": "Forever",
                  "build": "1.15.7",
                  "locale": "zhCN",
                  "spellCount": 1,
                  "itemCount": 0,
                  "spells": "catalogs/Forever/spells.json",
                  "items": "catalogs/Forever/items.json"
                }
              ]
            }
            """
            let retailSpells = #"[{"id":17,"name":"真言术：盾","icon":"\#(hashA)"}]"#
            let retailItems = #"[{"id":5512,"name":"治疗石","icon":"\#(hashA)"}]"#
            let foreverSpells = #"[{"id":1243,"name":"真言术：韧","icon":"\#(hashB)"}]"#
            let foreverItems = "[]"
            let jpegA = Data([0xFF, 0xD8, 0xFF, 0x01])
            let jpegB = Data([0xFF, 0xD8, 0xFF, 0x02])

            let zip = Self.makeZip(entries: [
                ("manifest.json", Data(manifest.utf8)),
                ("catalogs/Retail/spells.json", Data(retailSpells.utf8)),
                ("catalogs/Retail/items.json", Data(retailItems.utf8)),
                ("catalogs/Forever/spells.json", Data(foreverSpells.utf8)),
                ("catalogs/Forever/items.json", Data(foreverItems.utf8)),
                ("icons/\(hashA).jpg", jpegA),
                ("icons/\(hashB).jpg", jpegB)
            ])
            let packURL = dir.appendingPathComponent("SpellIcons.shgpack")
            try zip.write(to: packURL)

            let reader = try ShgPackReader(url: packURL)
            #expect(reader.formatVersion == 2)
            #expect(reader.isV2)
            #expect(reader.hasForever)

            let retail = try #require(reader.catalog(for: .retail))
            #expect(retail.spellNamesById[17] == "真言术：盾")
            #expect(retail.spellNamesById[1243] == nil, "Retail 目录不应混入 Forever 技能")
            #expect(retail.itemNamesById[5512] == "治疗石")
            #expect(retail.spellIconData(17) == jpegA)
            #expect(reader.info(for: .retail)?.build == "12.0.1")

            let forever = try #require(reader.catalog(for: .forever))
            #expect(forever.spellNamesById[1243] == "真言术：韧")
            #expect(forever.spellNamesById[17] == nil, "Forever 目录不应混入 Retail 技能")
            #expect(forever.spellIconData(1243) == jpegB)
            #expect(reader.info(for: .forever)?.build == "1.15.7")
        }
    }
}
