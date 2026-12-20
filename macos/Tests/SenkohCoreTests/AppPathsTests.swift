import Foundation
import Testing
@testable import ShigureCore

@Suite("用户数据目录种子、框架升级与旧版迁移")
struct AppPathsTests {
    private func makeTempDir() throws -> URL {
        let url = FileManager.default.temporaryDirectory
            .appendingPathComponent("Shigure-apppaths-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }

    private func write(_ text: String, to url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: url, atomically: true, encoding: .utf8)
    }

    @Test("Yonaguni 框架文件升级：覆盖过期框架、补齐新增、保护双版本用户编辑文件")
    func upgradeFrameworkFiles() throws {
        let fm = FileManager.default
        let resources = try makeTempDir()
        let root = try makeTempDir()
        defer {
            try? fm.removeItem(at: resources)
            try? fm.removeItem(at: root)
        }
        let bundleAddon = resources.appendingPathComponent("Yonaguni", isDirectory: true)
        try write("new macro pool", to: bundleAddon.appendingPathComponent("core/macro.lua"))
        try write("new main", to: bundleAddon.appendingPathComponent("main.lua"))
        try write("brand new file", to: bundleAddon.appendingPathComponent("core/added.lua"))
        try write("bundle retail macros", to: bundleAddon.appendingPathComponent("core/retail_classmacros.lua"))
        try write("bundle forever macros", to: bundleAddon.appendingPathComponent("core/forever_classmacros.lua"))
        try write("bundle retail priest", to: bundleAddon.appendingPathComponent("class/Retail/Priest.lua"))
        try write("bundle forever priest", to: bundleAddon.appendingPathComponent("class/Forever/Priest.lua"))

        let paths = AppPaths(root: root)
        let userAddon = paths.yonaguniDirectory
        try write("old macro pool", to: userAddon.appendingPathComponent("core/macro.lua"))
        try write("new main", to: userAddon.appendingPathComponent("main.lua"))
        try write("user retail macros", to: userAddon.appendingPathComponent("core/retail_classmacros.lua"))
        try write("user forever macros", to: userAddon.appendingPathComponent("core/forever_classmacros.lua"))
        try write("user retail priest", to: userAddon.appendingPathComponent("class/Retail/Priest.lua"))
        try write("user forever priest", to: userAddon.appendingPathComponent("class/Forever/Priest.lua"))
        try write("user extra", to: userAddon.appendingPathComponent("core/extra.lua"))

        let updated = try paths.upgradeFrameworkFiles(fromBundleResources: resources)
        #expect(updated == ["core/added.lua", "core/macro.lua"])
        #expect(try String(contentsOf: userAddon.appendingPathComponent("core/macro.lua"), encoding: .utf8) == "new macro pool")
        #expect(try String(contentsOf: userAddon.appendingPathComponent("core/added.lua"), encoding: .utf8) == "brand new file")
        #expect(try String(contentsOf: userAddon.appendingPathComponent("core/retail_classmacros.lua"), encoding: .utf8) == "user retail macros")
        #expect(try String(contentsOf: userAddon.appendingPathComponent("core/forever_classmacros.lua"), encoding: .utf8) == "user forever macros")
        #expect(try String(contentsOf: userAddon.appendingPathComponent("class/Retail/Priest.lua"), encoding: .utf8) == "user retail priest")
        #expect(try String(contentsOf: userAddon.appendingPathComponent("class/Forever/Priest.lua"), encoding: .utf8) == "user forever priest")
        #expect(fm.fileExists(atPath: userAddon.appendingPathComponent("core/extra.lua").path))

        #expect(try paths.upgradeFrameworkFiles(fromBundleResources: resources).isEmpty)
    }

    @Test("用户目录尚未播种时不做任何事")
    func upgradeSkipsWhenNotSeeded() throws {
        let resources = try makeTempDir()
        let root = try makeTempDir()
        defer {
            try? FileManager.default.removeItem(at: resources)
            try? FileManager.default.removeItem(at: root)
        }
        try write("x", to: resources.appendingPathComponent("Yonaguni/main.lua"))
        let paths = AppPaths(root: root)
        #expect(try paths.upgradeFrameworkFiles(fromBundleResources: resources).isEmpty)
    }

    @Test("用户可编辑文件判定")
    func userEditablePaths() {
        #expect(AppPaths.isUserEditableAddonFile("core/retail_classmacros.lua"))
        #expect(AppPaths.isUserEditableAddonFile("core/forever_classmacros.lua"))
        #expect(AppPaths.isUserEditableAddonFile("core/classmacros.lua"))
        #expect(AppPaths.isUserEditableAddonFile("class/Retail/Priest.lua"))
        #expect(AppPaths.isUserEditableAddonFile("class/Forever/Warrior.lua"))
        #expect(!AppPaths.isUserEditableAddonFile("core/macro.lua"))
        #expect(!AppPaths.isUserEditableAddonFile("main.lua"))
        #expect(!AppPaths.isUserEditableAddonFile("core/block.lua"))
    }

    @Test("旧版 Shigure 目录首次启动自动迁移")
    func legacyMigration() throws {
        let fm = FileManager.default
        let legacy = try makeTempDir()
        let target = try makeTempDir().appendingPathComponent("Shigure", isDirectory: true)
        defer {
            try? fm.removeItem(at: legacy)
            try? fm.removeItem(at: target.deletingLastPathComponent())
        }
        try write(#"{"toggleKey":"F10","logicMs":80}"#, to: legacy.appendingPathComponent("settings.json"))
        try write("PACKDATA", to: legacy.appendingPathComponent("data/SpellIcons.shgpack"))
        try write(#"{"Name":"OldMod"}"#, to: legacy.appendingPathComponent("module/OldMod.json"))

        let paths = AppPaths(root: target)
        let migrated = try paths.migrateLegacyDataIfNeeded(from: legacy)
        #expect(migrated.didMigrateAnything)
        #expect(migrated.migratedSettings)
        #expect(migrated.migratedIconPack)
        #expect(migrated.backedUpModuleCount == 1)
        #expect(fm.fileExists(atPath: paths.settingsFile.path))
        #expect(fm.fileExists(atPath: paths.iconPackFile.path))
        #expect(fm.fileExists(atPath: target.appendingPathComponent("module-legacy-backup/OldMod.json").path))
        // 再次调用不重复迁移
        #expect(try !paths.migrateLegacyDataIfNeeded(from: legacy).didMigrateAnything)
    }
}
