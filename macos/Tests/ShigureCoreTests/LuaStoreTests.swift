import Foundation
import Testing
@testable import ShigureCore

@Suite("Yonaguni Lua 解析与 round-trip")
struct LuaStoreTests {
    @Test("解析全部正式服 13 职业 Lua 并识别为现代格式", arguments: ClassNames.allClasses(isForever: false).map(\.id))
    func parsesAllRetailClassFiles(classId: Int) throws {
        let fileName = AddonConventions.classLuaFileName(classId: classId, isForever: false)
        let url = Fixtures.resourceURL("Yonaguni/class/\(fileName)")
        let doc = try ClassBlocksStore.load(url)
        #expect(doc.isModernFormat)
        #expect(!doc.specs.isEmpty)
    }

    @Test("解析全部永久服 9 职业 Lua 并识别为现代格式", arguments: ClassNames.allClasses(isForever: true).map(\.id))
    func parsesAllForeverClassFiles(classId: Int) throws {
        let fileName = AddonConventions.classLuaFileName(classId: classId, isForever: true)
        let url = Fixtures.resourceURL("Yonaguni/class/\(fileName)")
        let doc = try ClassBlocksStore.load(url)
        #expect(doc.isModernFormat)
        #expect(!doc.specs.isEmpty)
    }

    @Test("无改动保存只影响 ClassBlocks 表字面量，其余文本逐字节保留")
    func saveKeepsSurroundingText() throws {
        try Fixtures.withTempDirectory { dir in
            let srcURL = Fixtures.resourceURL("Yonaguni/class/retail_Priest.lua")
            let tmpURL = dir.appendingPathComponent("retail_Priest.lua")
            try FileManager.default.copyItem(at: srcURL, to: tmpURL)
            let doc = try ClassBlocksStore.load(tmpURL)
            let saved = try ClassBlocksStore.save(doc)
            let source = doc.sourceText
            let prefix = String(source.utf16.prefix(doc.tableStart))!
            let suffix = String(source.utf16.suffix(source.utf16.count - doc.tableEndExclusive))!
            #expect(saved.sourceText.hasPrefix(prefix))
            #expect(saved.sourceText.hasSuffix(suffix))
            let reparsed = try ClassBlocksStore.load(tmpURL)
            #expect(reparsed.specs == doc.specs)
            let saved2 = try ClassBlocksStore.save(reparsed)
            #expect(saved2.sourceText == saved.sourceText)
        }
    }

    @Test("spellsList 原位改名、删除、新增及永久服 rank")
    func spellsListSurgicalEdit() throws {
        try Fixtures.withTempDirectory { dir in
            let srcURL = Fixtures.resourceURL("Yonaguni/class/forever_Priest.lua")
            let tmpURL = dir.appendingPathComponent("forever_Priest.lua")
            try FileManager.default.copyItem(at: srcURL, to: tmpURL)
            var doc = try ClassBlocksStore.load(tmpURL)
            guard !doc.spellsList.isEmpty else { return }
            let first = doc.spellsList[0]
            doc.spellsList[0].name = "改名测试"
            if doc.spellsList.count > 1 {
                let removed = doc.spellsList.remove(at: 1)
                doc.deletedSpellsListOriginalIds.insert(removed.originalSpellId)
                doc.spellsList.append(ClassBlocksStore.SpellsListEntry(spellId: 999999, index: 250, name: "新法术", rank: 1))
                _ = try ClassBlocksStore.save(doc)
                let reparsed = try ClassBlocksStore.load(tmpURL)
                #expect(reparsed.spellsList.first { $0.spellId == first.spellId }?.name == "改名测试")
                #expect(!reparsed.spellsList.contains { $0.spellId == removed.spellId })
                let added = try #require(reparsed.spellsList.first { $0.spellId == 999999 })
                #expect(added.index == 250)
                #expect(added.name == "新法术")
                #expect(added.rank == 1)
            }
        }
    }

    @Test("正式服与永久服 ClassMacros 解析与序列化 round-trip")
    func classMacrosRoundTrip() throws {
        for (rel, expectedCount) in [("Yonaguni/core/retail_classmacros.lua", 13), ("Yonaguni/core/forever_classmacros.lua", 9)] {
            let url = Fixtures.resourceURL(rel)
            let doc = try ClassMacrosStore.load(url)
            #expect(doc.classOrder.count == expectedCount)
            let serialized = ClassMacrosStore.serializeClassMacros(doc)
            let updated = LuaLiteParser.replaceRange(in: doc.sourceText, start: doc.tableStart, endExclusive: doc.tableEndExclusive, with: serialized)
            let reparsed = try ClassMacrosStore.parse(source: updated, fileURL: url)
            #expect(reparsed.classes == doc.classes)
            #expect(reparsed.classOrder == doc.classOrder)
            #expect(ClassMacrosStore.serializeClassMacros(reparsed) == serialized)
        }
    }

    @Test("行尾注释捕获")
    func trailingComments() throws {
        let lua = """
        X = {
            "a", -- 名称A
            "b" -- 名称B
            ,
            "c",
            --[[ block ]] "d", -- 名称D
            [37] = "e" -- 名称E
            ,
            [38] = "f", -- 名称F
        }
        """
        let table = try #require(LuaLiteParser.extractAssignedTable(lua, "X"))
        #expect(table.ipairs().count == 4)
        #expect(table.trailingComment(1) == "名称A")
        #expect(table.trailingComment(2) == nil)
        #expect(table.trailingComment(3) == nil)
        #expect(table.trailingComment(4) == "名称D")
        #expect(table.trailingComment(37) == "名称E")
        #expect(table.trailingComment(38) == "名称F")
    }

    @Test("字符串转义、数字与标识符")
    func literals() throws {
        let lua = #"T = { name = "a\"b\n", [37] = 'x\'y', n = -1.5e2, flag = true, none = nil, ident = SomeIdent, 3 }"#
        let table = try #require(LuaLiteParser.extractAssignedTable(lua, "T"))
        #expect(table.string("name") == "a\"b\n")
        #expect(table.get(37)?.stringValue == "x'y")
        #expect(table.number("n") == -150)
        #expect(table.bool("flag") == true)
        #expect(table.get("none") == .null)
        #expect(table.string("ident") == "SomeIdent")
        #expect(table.get(1)?.numberValue == 3)
    }
}
