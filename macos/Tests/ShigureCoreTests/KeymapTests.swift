import Foundation
import Testing
@testable import ShigureCore

@Suite("Keymap 解析、热键与鼠标按键")
struct KeymapTests {
    @Test("热键字符串解析：前缀消费")
    func parseHotkey() {
        #expect(KeymapCatalog.parseHotkey("CTRL--") == .init(modifiers: ["CTRL"], mainKey: "-"))
        #expect(KeymapCatalog.parseHotkey("ALT-CTRL-SHIFT-NUMPAD1") == .init(modifiers: ["ALT", "CTRL", "SHIFT"], mainKey: "NUMPAD1"))
        #expect(KeymapCatalog.parseHotkey("control-menu-F5") == .init(modifiers: ["CTRL", "ALT"], mainKey: "F5"))
        #expect(KeymapCatalog.parseHotkey("CMD-F1") == .init(modifiers: ["CMD"], mainKey: "F1"))
        #expect(KeymapCatalog.parseHotkey("META-F1") == .init(modifiers: ["CMD"], mainKey: "F1"))
        #expect(KeymapCatalog.parseHotkey("COMMAND-ALT-F1") == .init(modifiers: ["CMD", "ALT"], mainKey: "F1"))
        #expect(KeymapCatalog.parseHotkey("ALT-CTRL-SHIFT-CMD-RIGHT") == .init(modifiers: ["ALT", "CTRL", "SHIFT", "CMD"], mainKey: "RIGHT"))
        #expect(KeymapCatalog.parseHotkey("CTRL-CTRL-7") == .init(modifiers: ["CTRL"], mainKey: "7"))
        #expect(KeymapCatalog.parseHotkey("SHIFT-") == .init(modifiers: ["SHIFT"], mainKey: nil))
        #expect(KeymapCatalog.parseHotkey("  ") == .init(modifiers: [], mainKey: nil))
        #expect(KeymapCatalog.parseHotkey("XBUTTON2") == .init(modifiers: [], mainKey: "XBUTTON2"))
        #expect(KeymapCatalog.parseHotkey("LBUTTON") == .init(modifiers: [], mainKey: "LBUTTON"))
    }

    @Test("macOS Command、小键盘与鼠标按键码")
    func macKeyCodes() {
        #expect(MacKeyCodes.Modifier.cmd.keyCode == 0x37)
        #expect(MacKeyCodes.keyCode(for: "NUMPAD1") == 0x53)
        #expect(MacKeyCodes.keyCode(for: "RIGHT") == 0x7C)
        #expect(MacKeyCodes.mouseButton(for: "LBUTTON") == 0)
        #expect(MacKeyCodes.mouseButton(for: "RBUTTON") == 1)
        #expect(MacKeyCodes.mouseButton(for: "MBUTTON") == 2)
        #expect(MacKeyCodes.mouseButton(for: "XBUTTON1") == 3)
        #expect(MacKeyCodes.mouseButton(for: "XBUTTON2") == 4)
    }

    @Test("三元组精确匹配、last-wins（与 Windows v1.2.4.0 一致）")
    func resolution() {
        let keymap = KeymapSelection.make(entries: [
            (unit: ReservedUnit.target, spell: "惩击", condition: "", hotkey: "CTRL-F1"),
            (unit: ReservedUnit.target, spell: "惩击", condition: "nochanneling", hotkey: "CTRL-F2"),
            (unit: 0, spell: "重复", condition: "", hotkey: "A"),
            (unit: 0, spell: "重复", condition: "", hotkey: "B")
        ])
        #expect(keymap.hotkey(unit: ReservedUnit.target, spell: "惩击", macroCondition: "") == "CTRL-F1")
        #expect(keymap.hotkey(unit: ReservedUnit.target, spell: "惩击", macroCondition: "nochanneling") == "CTRL-F2")
        #expect(keymap.hotkey(unit: ReservedUnit.target, spell: "惩击", macroCondition: "非引导") == "CTRL-F2", "中文别名归一化")
        #expect(keymap.hotkey(unit: ReservedUnit.target, spell: "惩击", macroCondition: "channeling") == nil, "精确表无回退")
        #expect(keymap.hotkey(unit: nil, spell: "重复", macroCondition: "") == "B")
    }

    @Test("从真实双版本 Resources 加载 Keymap")
    func loadFromResources() throws {
        try Fixtures.withTempDirectory { dir in
            let paths = try Fixtures.makePaths(dir)
            _ = try YonaguniKeymapConverter.updateFromClassMacros(paths.classMacrosFile(isForever: false), keymapDirectory: paths.keymapDirectory(for: .retail), isForever: false)
            let retailConfig = try ConfigService.load(configDirectory: paths.configDirectory(for: .retail), version: .retail)
            let priest = KeymapSelection.load(paths: paths, config: retailConfig, classId: 5, specId: 1, version: .retail)
            #expect(!priest.isEmpty)
            #expect(!priest.currentSpellIndices.isEmpty)

            _ = try YonaguniKeymapConverter.updateFromClassMacros(paths.classMacrosFile(isForever: true), keymapDirectory: paths.keymapDirectory(for: .forever), isForever: true)
            let foreverConfig = try ConfigService.load(configDirectory: paths.configDirectory(for: .forever), version: .forever)
            let warrior = KeymapSelection.load(paths: paths, config: foreverConfig, classId: 1, specId: 1, version: .forever)
            #expect(!warrior.isEmpty)
        }
    }

    @Test("keymap 文件路径回退")
    func resolveFile() throws {
        try Fixtures.withTempDirectory { dir in
            let keymapDir = dir.appendingPathComponent("keymap")
            try FileManager.default.createDirectory(at: keymapDir, withIntermediateDirectories: true)
            try "{}".write(to: keymapDir.appendingPathComponent("priest.json"), atomically: true, encoding: .utf8)
            #expect(KeymapCatalog.resolveKeymapFile(keymapDirectory: keymapDir, keymapName: "priest.yml").lastPathComponent == "priest.json")
            #expect(KeymapCatalog.resolveKeymapFile(keymapDirectory: keymapDir, keymapName: "missing.json").lastPathComponent == "keymap.json")
        }
    }

    @Test("编辑器目录聚合顶层与专精")
    func editorCatalog() throws {
        try Fixtures.withTempDirectory { dir in
            let paths = try Fixtures.makePaths(dir)
            _ = try YonaguniKeymapConverter.updateFromClassMacros(paths.classMacrosFile(isForever: false), keymapDirectory: paths.keymapDirectory(for: .retail), isForever: false)
            let catalog = KeymapEditorCatalog.load(paths.keymapDirectory(for: .retail).appendingPathComponent("priest.json"))
            #expect(!catalog.spells.isEmpty)
            #expect(catalog.units(forSpell: "不存在的技能").isEmpty)
        }
    }
}
