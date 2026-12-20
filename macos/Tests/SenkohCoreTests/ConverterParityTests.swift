import Foundation
import Testing
@testable import ShigureCore

@Suite("Yonaguni → 双版本 config/keymap 转换对齐")
struct ConverterParityTests {
    @Test("正式服 13 职业 config 批量转换成功且均不超过 1530 像素上限")
    func retailConfigCompileAll() throws {
        try Fixtures.withTempDirectory { dir in
            let paths = try Fixtures.makePaths(dir)
            let result = try YonaguniConfigConverter.updateFromClassDirectory(
                paths.yonaguniClassDirectory,
                configDirectory: paths.configDirectory(for: .retail),
                isForever: false
            )
            #expect(result.warnings.filter { $0.contains("超限") || $0.contains("上限") }.isEmpty, "正式服不应超限: \(result.warnings)")
            let config = try ConfigService.load(configDirectory: paths.configDirectory(for: .retail), version: .retail)
            for cls in ClassNames.allClasses(isForever: false) {
                let fileName = AddonConventions.classLuaFileName(classId: cls.id, isForever: false)
                let url = paths.yonaguniClassDirectory.appendingPathComponent(fileName)
                let doc = try ClassBlocksStore.load(url)
                for (specId, spec) in doc.specs {
                    let budget = YonaguniConfigConverter.estimatePixelBudget(spec: spec, classId: cls.id, specId: specId, isForever: false)
                    #expect(!budget.isMainOverflow, "\(fileName) 专精 \(specId) 主行超限: \(budget.mainRowUsed)/\(budget.mainRowMax)")
                    #expect(!budget.isGroupOverflow, "\(fileName) 专精 \(specId) 队伍行超限: \(budget.groupRowUsed)/\(budget.groupRowMax)")
                }
                #expect(config.object(String(cls.id)) != nil)
                let expectedKeymap = "\(ClassNames.configFileName(cls.id).lowercased()).json"
                #expect(config.object(String(cls.id))?["keymap"]?.stringValue == expectedKeymap)
                #expect(config.keymapName(classId: cls.id) == expectedKeymap)
                #expect(!config.oneKeySpells(classId: cls.id).isEmpty)
            }
        }
    }

    @Test("永久服 9 职业 config 批量转换成功且均不超过 1530 像素上限")
    func foreverConfigCompileAll() throws {
        try Fixtures.withTempDirectory { dir in
            let paths = try Fixtures.makePaths(dir)
            let result = try YonaguniConfigConverter.updateFromClassDirectory(
                paths.yonaguniClassDirectory,
                configDirectory: paths.configDirectory(for: .forever),
                isForever: true
            )
            #expect(result.warnings.filter { $0.contains("超限") || $0.contains("上限") }.isEmpty, "永久服不应超限: \(result.warnings)")
            let config = try ConfigService.load(configDirectory: paths.configDirectory(for: .forever), version: .forever)
            for cls in ClassNames.allClasses(isForever: true) {
                let fileName = AddonConventions.classLuaFileName(classId: cls.id, isForever: true)
                let url = paths.yonaguniClassDirectory.appendingPathComponent(fileName)
                let doc = try ClassBlocksStore.load(url)
                for (specId, spec) in doc.specs {
                    let budget = YonaguniConfigConverter.estimatePixelBudget(spec: spec, classId: cls.id, specId: specId, isForever: true)
                    #expect(!budget.isMainOverflow, "Forever \(fileName) 主行超限: \(budget.mainRowUsed)/\(budget.mainRowMax)")
                    #expect(!budget.isGroupOverflow, "Forever \(fileName) 队伍行超限: \(budget.groupRowUsed)/\(budget.groupRowMax)")
                }
                #expect(config.object(String(cls.id), "1") != nil)
                let expectedKeymap = "\(ClassNames.configFileName(cls.id).lowercased()).json"
                #expect(config.object(String(cls.id))?["keymap"]?.stringValue == expectedKeymap)
                #expect(config.keymapName(classId: cls.id) == expectedKeymap)
                #expect(!config.oneKeySpells(classId: cls.id).isEmpty)
            }
            // 验证永久服德鲁伊 config → keymap 完整链路可加载包含「回春术」在内的全部技能
            let druidKeymapURL = KeymapCatalog.resolveKeymapFile(
                keymapDirectory: paths.keymapDirectory(for: .forever),
                keymapName: config.keymapName(classId: 11)
            )
            let druidCatalog = KeymapEditorCatalog.load(druidKeymapURL)
            #expect(druidCatalog.spells.contains("回春术"))
            #expect(config.oneKeySpells(classId: 11)[6] == 774)
        }
    }

    @Test("正式服 13 职业 keymap 转换零槽位溢出且符合 macOS 1,146 槽热键池", arguments: ClassNames.allClasses(isForever: false).map(\.id))
    func retailKeymapCompile(classId: Int) throws {
        let lua = try Fixtures.resourceText("Yonaguni/core/retail_classmacros.lua")
        let classMacros = try #require(LuaLiteParser.extractAssignedTable(lua, "Yonaguni.ClassMacros"))
        let classFile = ClassMacrosStore.classFileKey(classId: classId)
        let classTable = try #require(classMacros.table(classFile))
        let (root, warnings) = try YonaguniKeymapConverter.compileClassKeymap(classTable, existing: .empty, classFile: classFile)
        #expect(warnings.filter { $0.contains("上限") }.isEmpty, "\(classFile) 不应触发槽位上限: \(warnings)")
        #expect(!root.isEmpty)
        #expect(JSONHelpers.getInt(root[YonaguniKeymapConverter.mappingVersionPropertyName]) == YonaguniKeymapConverter.currentMappingVersion)
    }

    @Test("永久服 9 职业 keymap 转换零槽位溢出", arguments: ClassNames.allClasses(isForever: true).map(\.id))
    func foreverKeymapCompile(classId: Int) throws {
        let lua = try Fixtures.resourceText("Yonaguni/core/forever_classmacros.lua")
        let classMacros = try #require(LuaLiteParser.extractAssignedTable(lua, "Yonaguni.ClassMacros"))
        let classFile = ClassMacrosStore.classFileKey(classId: classId)
        let classTable = try #require(classMacros.table(classFile))
        let (root, warnings) = try YonaguniKeymapConverter.compileClassKeymap(classTable, existing: .empty, classFile: classFile)
        #expect(warnings.filter { $0.contains("上限") }.isEmpty, "Forever \(classFile) 不应触发槽位上限: \(warnings)")
        #expect(!root.isEmpty)
    }

    @Test("macOS 专属热键池 1,146 槽且与 Yonaguni/core/macro.lua 同步")
    func macroKind() throws {
        #expect(KeymapCatalog.macroSlotCapacity == 1146)
        #expect(KeymapCatalog.macroKind.count == 1146)
        #expect(Set(KeymapCatalog.macroKind).count == 1146, "全部 1,146 个热键必须唯一")
        #expect(KeymapCatalog.macroKind[0] == "CTRL-NUMPAD1")
        #expect(KeymapCatalog.macroKind[45] == "CTRL-RIGHT")
        #expect(KeymapCatalog.macroKind[46] == "ALT-NUMPAD1")
        let macroLua = try Fixtures.resourceText("Yonaguni/core/macro.lua")
        #expect(macroLua.contains("IsMacClient"))
        #expect(macroLua.contains("META"))
    }

    @Test("DeriveSpellName 各分支")
    func deriveSpellName() {
        #expect(YonaguniKeymapConverter.deriveSpellName("/stopcasting") == "停止施法")
        #expect(YonaguniKeymapConverter.deriveSpellName("/castsequence reset=combat x, 圣光术, 圣光闪现") == "圣光术")
        #expect(YonaguniKeymapConverter.deriveSpellName("/castsequence [@player] 真言术：盾, 苦修") == "真言术：盾")
        #expect(YonaguniKeymapConverter.deriveSpellName("item:241300\n/cast item:241301") == "item:241300")
        #expect(YonaguniKeymapConverter.deriveSpellName("/cancelaura 冰箱\n/cast 寒冰屏障") == "寒冰屏障")
        #expect(YonaguniKeymapConverter.deriveSpellName("/cast [@focus,harm] 拳击; [@target] 拳击") == "拳击")
        #expect(YonaguniKeymapConverter.deriveSpellName("/cast [@cursor]勇士之矛") == "勇士之矛")
        #expect(YonaguniKeymapConverter.deriveSpellName("英勇投掷") == "英勇投掷")
        #expect(YonaguniKeymapConverter.deriveSpellName("   ") == "")
    }

    @Test("ParseStaticMacro v4 目标编号与条件")
    func parseStaticMacro() {
        let p1 = YonaguniKeymapConverter.parseStaticMacro("/cast [@player]荣耀圣令")
        #expect(p1 == .init(unit: ReservedUnit.player, spell: "荣耀圣令", condition: ""))
        let p2 = YonaguniKeymapConverter.parseStaticMacro("/cast [@party2,nochanneling] 清毒术")
        #expect(p2.unit == 3)
        #expect(p2.condition == "nochanneling")
        let p3 = YonaguniKeymapConverter.parseStaticMacro("/cast [channeling] 停止", comment: "手填名")
        #expect(p3.spell == "手填名")
        #expect(p3.unit == 0)
        let p4 = YonaguniKeymapConverter.parseStaticMacro("/cast [@raid40] 救赎")
        #expect(p4.unit == 40)
        let p5 = YonaguniKeymapConverter.parseStaticMacro("/cast [@boss1] 暗言术：痛")
        #expect(p5.unit == ReservedUnit.boss1)
        let p6 = YonaguniKeymapConverter.parseStaticMacro("/cast [@arena3] 变羊")
        #expect(p6.unit == ReservedUnit.arena3)
        let special = YonaguniKeymapConverter.parseSpecialMacro("/cast [@target] 任意", comment: " 特殊名 ")
        #expect(special == .init(unit: 0, spell: "特殊名", condition: ""))
    }
}
