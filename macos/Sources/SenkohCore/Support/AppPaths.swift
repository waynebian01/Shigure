import Foundation

/// 用户数据根目录布局（默认 ~/Library/Application Support/Shigure）。
/// 所有可变数据（Yonaguni 源、Retail/Forever 运行时目录、module/module-Forever、data、settings）都在这里；
/// .app 内置资源只作为首次启动的种子，框架文件随 app 更新自动升级。
public struct AppPaths: Sendable {
    public static let appName = "Shigure"

    public let root: URL

    public init(root: URL) {
        self.root = root
    }

    public static func defaultUserData() -> AppPaths {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        return AppPaths(root: base.appendingPathComponent(appName, isDirectory: true))
    }

    public static func legacyShigureRoot() -> URL {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        return base.appendingPathComponent("Shigure", isDirectory: true)
    }

    public struct LegacyMigrationResult: Sendable, Equatable {
        public var migratedSettings = false
        public var migratedIconPack = false
        public var backedUpModuleCount = 0

        public var didMigrateAnything: Bool {
            migratedSettings || migratedIconPack || backedUpModuleCount > 0
        }
    }

    /// 首次从旧版 Shigure 升级到 Shigure 时，迁移设置与图标包，并将旧版模块备份至 `module-legacy-backup/`。
    /// 仅在目标根目录尚不存在且旧版目录存在时执行一次，不修改或删除旧目录。
    @discardableResult
    public func migrateLegacyDataIfNeeded(from legacyRoot: URL = AppPaths.legacyShigureRoot()) throws -> LegacyMigrationResult {
        let fm = FileManager.default
        var result = LegacyMigrationResult()
        guard !fm.fileExists(atPath: root.path), fm.fileExists(atPath: legacyRoot.path) else {
            return result
        }
        try ensureDirectories()

        let oldSettings = legacyRoot.appendingPathComponent("settings.json")
        if fm.fileExists(atPath: oldSettings.path), !fm.fileExists(atPath: settingsFile.path) {
            try fm.copyItem(at: oldSettings, to: settingsFile)
            result.migratedSettings = true
        }

        let oldPack = legacyRoot.appendingPathComponent("data/SpellIcons.shgpack")
        if fm.fileExists(atPath: oldPack.path), !fm.fileExists(atPath: iconPackFile.path) {
            do {
                try fm.linkItem(at: oldPack, to: iconPackFile)
            } catch {
                try fm.copyItem(at: oldPack, to: iconPackFile)
            }
            result.migratedIconPack = true
        }

        let oldModules = legacyRoot.appendingPathComponent("module", isDirectory: true)
        if fm.fileExists(atPath: oldModules.path) {
            let entries = (try? fm.contentsOfDirectory(at: oldModules, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles])) ?? []
            if !entries.isEmpty {
                let backupDir = root.appendingPathComponent("module-legacy-backup", isDirectory: true)
                if !fm.fileExists(atPath: backupDir.path) {
                    try fm.copyItem(at: oldModules, to: backupDir)
                    result.backedUpModuleCount = entries.count
                }
            }
        }
        return result
    }

    // MARK: 统一插件与双版本路径

    public var gameProfilesFile: URL { root.appendingPathComponent("game_profiles.json") }
    public var yonaguniDirectory: URL { root.appendingPathComponent(AddonConventions.addonName, isDirectory: true) }
    public var yonaguniClassDirectory: URL { yonaguniDirectory.appendingPathComponent("class", isDirectory: true) }
    public var retailDirectory: URL { root.appendingPathComponent(AddonConventions.retailVersion, isDirectory: true) }
    public var foreverDirectory: URL { root.appendingPathComponent(AddonConventions.foreverVersion, isDirectory: true) }
    public var dataDirectory: URL { root.appendingPathComponent("data", isDirectory: true) }
    public var iconPackFile: URL { dataDirectory.appendingPathComponent("SpellIcons.shgpack") }
    public var settingsFile: URL { root.appendingPathComponent("settings.json") }
    public var logDirectory: URL {
        FileManager.default.urls(for: .libraryDirectory, in: .userDomainMask).first!
            .appendingPathComponent("Logs/\(AppPaths.appName)", isDirectory: true)
    }

    public func profile(for version: GameVersion) -> GameProfile {
        GameProfile(addonName: AddonConventions.addonName, version: version, baseDirectory: root)
    }

    public func loadProfiles() -> GameProfiles {
        (try? GameProfiles.load(baseDirectory: root)) ?? GameProfiles.defaultProfiles(baseDirectory: root)
    }

    public func runtimeDirectory(for version: GameVersion) -> URL {
        version.isForever ? foreverDirectory : retailDirectory
    }

    public func configDirectory(for version: GameVersion) -> URL {
        runtimeDirectory(for: version).appendingPathComponent("config", isDirectory: true)
    }

    public func keymapDirectory(for version: GameVersion) -> URL {
        runtimeDirectory(for: version).appendingPathComponent("keymap", isDirectory: true)
    }

    public func interfaceIconsDirectory(for version: GameVersion) -> URL {
        runtimeDirectory(for: version).appendingPathComponent("Interface/ICONS", isDirectory: true)
    }

    public func moduleDirectory(for version: GameVersion) -> URL {
        profile(for: version).moduleDirectory
    }

    public func classMacrosFile(isForever: Bool) -> URL {
        yonaguniDirectory.appendingPathComponent("core/\(AddonConventions.classMacrosFileName(isForever: isForever))")
    }

    public func classLuaFile(classId: Int, isForever: Bool) -> URL {
        yonaguniClassDirectory.appendingPathComponent(AddonConventions.classLuaFileName(classId: classId, isForever: isForever))
    }

    // MARK: 正式服便捷别名（兼容旧调用方过渡）

    public var ShigureDirectory: URL { yonaguniDirectory }
    public var ShigureClassDirectory: URL { yonaguniClassDirectory }
    public var classMacrosFile: URL { classMacrosFile(isForever: false) }
    public var configDirectory: URL { configDirectory(for: .retail) }
    public var keymapDirectory: URL { keymapDirectory(for: .retail) }
    public var moduleDirectory: URL { moduleDirectory(for: .retail) }
    public func classLuaFile(classId: Int) -> URL { classLuaFile(classId: classId, isForever: false) }

    public func ensureDirectories() throws {
        for dir in [root, moduleDirectory(for: .retail), moduleDirectory(for: .forever), dataDirectory] {
            try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        }
    }

    /// 首次启动：把内置资源复制到用户数据目录（只复制缺失的顶层文件/目录，不覆盖用户修改）。
    public func seed(fromBundleResources resources: URL) throws {
        try ensureDirectories()
        let fm = FileManager.default
        let items = ["game_profiles.json", AddonConventions.addonName, AddonConventions.retailVersion, AddonConventions.foreverVersion]
        for name in items {
            let target = root.appendingPathComponent(name)
            let source = resources.appendingPathComponent(name)
            guard !fm.fileExists(atPath: target.path), fm.fileExists(atPath: source.path) else { continue }
            try fm.copyItem(at: source, to: target)
        }
        // 升级场景：若只存在旧版目录但缺少 Retail/Forever 下的静态参考文件（如 spell_icons.json / Interface/ICONS），按需补齐。
        for version in GameVersion.allCases {
            let srcRuntime = resources.appendingPathComponent(version.rawValue, isDirectory: true)
            let dstRuntime = runtimeDirectory(for: version)
            guard fm.fileExists(atPath: srcRuntime.path), fm.fileExists(atPath: dstRuntime.path) else { continue }
            for sub in ["Interface", "spell_icons.json", "config/bosses.json", "config/dungeons.json", "config/raids.json", "config/traits.json"] {
                let s = srcRuntime.appendingPathComponent(sub)
                let d = dstRuntime.appendingPathComponent(sub)
                if fm.fileExists(atPath: s.path), !fm.fileExists(atPath: d.path) {
                    try fm.createDirectory(at: d.deletingLastPathComponent(), withIntermediateDirectories: true)
                    try fm.copyItem(at: s, to: d)
                }
            }
        }
    }

    /// 用户会在 app 内编辑的插件文件：框架升级时绝不覆盖。
    public static func isUserEditableAddonFile(_ relativePath: String) -> Bool {
        relativePath == "core/retail_classmacros.lua"
            || relativePath == "core/forever_classmacros.lua"
            || relativePath == "core/classmacros.lua"
            || relativePath.hasPrefix("class/")
    }

    /// 每次启动（seed 之后）：把内置 Yonaguni 框架文件按 SHA-256 升级到用户数据目录。
    /// 只覆盖非用户编辑的文件；内置有而用户目录缺失的文件会补齐；用户目录多出的文件不删除。
    /// 返回实际更新的相对路径（升序）。
    public func upgradeFrameworkFiles(fromBundleResources resources: URL) throws -> [String] {
        let fm = FileManager.default
        let source = resources.appendingPathComponent(AddonConventions.addonName, isDirectory: true)
        var isDir: ObjCBool = false
        guard fm.fileExists(atPath: source.path, isDirectory: &isDir), isDir.boolValue,
              fm.fileExists(atPath: yonaguniDirectory.path),
              let enumerator = fm.enumerator(at: source, includingPropertiesForKeys: [.isRegularFileKey], options: [.skipsHiddenFiles]) else { return [] }
        let basePath = source.standardizedFileURL.path
        var updated: [String] = []
        for case let file as URL in enumerator {
            guard (try? file.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile) == true else { continue }
            let relative = String(file.standardizedFileURL.path.dropFirst(basePath.count + 1))
            if Self.isUserEditableAddonFile(relative) { continue }
            let target = yonaguniDirectory.appendingPathComponent(relative)
            if fm.fileExists(atPath: target.path), try ShigureAddonSync.sha256(file) == ShigureAddonSync.sha256(target) { continue }
            try fm.createDirectory(at: target.deletingLastPathComponent(), withIntermediateDirectories: true)
            if fm.fileExists(atPath: target.path) { try fm.removeItem(at: target) }
            try fm.copyItem(at: file, to: target)
            updated.append(relative)
        }
        return updated.sorted()
    }
}

public enum AppInfo {
    /// 与模块 `Version` 字段比较（ordinal）。与 Windows 版 Shigure-Forever 保持一致以便共享模块文件。
    public static let version = "1.2.4.0"
    public static let company = "Arasaka Corporation"
}
