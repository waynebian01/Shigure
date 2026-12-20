import Foundation

/// 游戏版本枚举：正式服 (Retail) 与无限服/永久服 (Forever)。
public enum GameVersion: String, Sendable, Codable, CaseIterable, Hashable {
    case retail = "Retail"
    case forever = "Forever"

    public var isForever: Bool { self == .forever }
    public var isRetail: Bool { self == .retail }

    public var displayName: String {
        switch self {
        case .retail: return "正式服"
        case .forever: return "无限服"
        }
    }

    public var filePrefix: String {
        isForever ? AddonConventions.foreverFilePrefix : AddonConventions.retailFilePrefix
    }

    public init?(parsing text: String?) {
        guard let trimmed = text?.trimmed(), !trimmed.isEmpty else { return nil }
        if trimmed.equalsIgnoringCase("Retail") || trimmed.equalsIgnoringCase("Yonaguni") {
            self = .retail
        } else if trimmed.equalsIgnoringCase("Forever") || trimmed.equalsIgnoringCase("Shingen") {
            self = .forever
        } else {
            return nil
        }
    }
}

/// 界面编辑版本模式：自动跟随前台运行版本，或手动锁定正式服 / 无限服。
public enum EditorVersionMode: String, Sendable, Codable, CaseIterable, Hashable {
    case auto
    case retail
    case forever

    public var displayName: String {
        switch self {
        case .auto: return "自动跟随运行版本"
        case .retail: return "正式服 (Retail)"
        case .forever: return "无限服 (Forever)"
        }
    }

    public func resolvedVersion(running: GameVersion) -> GameVersion {
        switch self {
        case .auto: return running
        case .retail: return .retail
        case .forever: return .forever
        }
    }
}

/// 集中管理统一插件 Yonaguni 的版本命名约定、文件前缀与路径规则。
public enum AddonConventions {
    public static let addonName = "Yonaguni"
    public static let retailVersion = "Retail"
    public static let foreverVersion = "Forever"
    public static let retailFilePrefix = "retail_"
    public static let foreverFilePrefix = "forever_"

    public static func filePrefix(isForever: Bool) -> String {
        isForever ? foreverFilePrefix : retailFilePrefix
    }

    public static func classLuaFileName(classId: Int, isForever: Bool) -> String {
        "\(filePrefix(isForever: isForever))\(ClassNames.configFileName(classId)).lua"
    }

    public static func classMacrosFileName(isForever: Bool) -> String {
        "\(filePrefix(isForever: isForever))classmacros.lua"
    }

    public static func detectForever(fromFileName path: String) -> Bool? {
        let name = URL(fileURLWithPath: path).lastPathComponent
        if name.lowercased().hasPrefix(foreverFilePrefix) { return true }
        if name.lowercased().hasPrefix(retailFilePrefix) { return false }
        return nil
    }

    public static func stripVersionPrefix(_ fileNameWithoutExtension: String) -> String {
        if let rest = fileNameWithoutExtension.dropPrefixIgnoringCase(foreverFilePrefix) { return rest }
        if let rest = fileNameWithoutExtension.dropPrefixIgnoringCase(retailFilePrefix) { return rest }
        return fileNameWithoutExtension
    }
}

/// 单个游戏版本对应的插件与运行时目录描述。
public struct GameProfile: Sendable, Equatable, Hashable {
    public let addonName: String
    public let version: GameVersion
    public let baseDirectory: URL

    public init(addonName: String = AddonConventions.addonName, version: GameVersion, baseDirectory: URL) {
        self.addonName = addonName
        self.version = version
        self.baseDirectory = baseDirectory
    }

    public var isForever: Bool { version.isForever }
    public var isRetail: Bool { version.isRetail }
    public var displayName: String { version.displayName }

    public var addonRoot: URL { baseDirectory.appendingPathComponent(addonName, isDirectory: true) }
    public var classDirectory: URL { addonRoot.appendingPathComponent("class", isDirectory: true) }
    public var classMacrosFile: URL {
        addonRoot.appendingPathComponent("core/\(AddonConventions.classMacrosFileName(isForever: isForever))")
    }
    public var runtimeDirectory: URL { baseDirectory.appendingPathComponent(version.rawValue, isDirectory: true) }
    public var configDirectory: URL { runtimeDirectory.appendingPathComponent("config", isDirectory: true) }
    public var keymapDirectory: URL { runtimeDirectory.appendingPathComponent("keymap", isDirectory: true) }
    public var interfaceIconsDirectory: URL { runtimeDirectory.appendingPathComponent("Interface/ICONS", isDirectory: true) }
    public var spellIconsReferenceFile: URL { runtimeDirectory.appendingPathComponent("spell_icons.json") }

    public var moduleDirectory: URL {
        if isRetail {
            return baseDirectory.appendingPathComponent("module", isDirectory: true)
        }
        let preferred = baseDirectory.appendingPathComponent("module-Forever", isDirectory: true)
        let legacy = baseDirectory.appendingPathComponent("module-Shingen", isDirectory: true)
        let fm = FileManager.default
        return !fm.fileExists(atPath: preferred.path) && fm.fileExists(atPath: legacy.path) ? legacy : preferred
    }

    public func classLuaFile(classId: Int) -> URL {
        classDirectory.appendingPathComponent(AddonConventions.classLuaFileName(classId: classId, isForever: isForever))
    }
}

/// 从 `game_profiles.json` 读取的版本配置集。
public struct GameProfiles: Sendable, Equatable {
    private struct ProfileEntry: Codable {
        let addon: String
        let version: String?
    }
    private struct ProfileFile: Codable {
        let profiles: [ProfileEntry]
    }

    public let byVersion: [GameVersion: GameProfile]
    public let defaultProfile: GameProfile

    public var all: [GameProfile] {
        [GameVersion.retail, GameVersion.forever].compactMap { byVersion[$0] }
    }

    public func profile(for version: GameVersion) -> GameProfile {
        byVersion[version] ?? defaultProfile
    }

    public static func defaultProfiles(baseDirectory: URL) -> GameProfiles {
        let retail = GameProfile(addonName: AddonConventions.addonName, version: .retail, baseDirectory: baseDirectory)
        let forever = GameProfile(addonName: AddonConventions.addonName, version: .forever, baseDirectory: baseDirectory)
        return GameProfiles(byVersion: [.retail: retail, .forever: forever], defaultProfile: retail)
    }

    public static func load(baseDirectory: URL) throws -> GameProfiles {
        let fileURL = baseDirectory.appendingPathComponent("game_profiles.json")
        guard FileManager.default.fileExists(atPath: fileURL.path) else {
            return defaultProfiles(baseDirectory: baseDirectory)
        }
        let data = try Data(contentsOf: fileURL)
        let decoded = try JSONDecoder().decode(ProfileFile.self, from: data)
        var map: [GameVersion: GameProfile] = [:]
        for entry in decoded.profiles {
            let addon = entry.addon.trimmed()
            let version = GameVersion(parsing: entry.version) ?? (addon.equalsIgnoringCase("Shingen") ? .forever : .retail)
            guard !addon.isEmpty, !addon.contains("/"), addon != ".", addon != ".." else {
                throw LuaStoreError("game_profiles.json 包含无效的插件名称: \(addon)")
            }
            if let existing = map[version] {
                if existing.addonName.equalsIgnoringCase(addon) { continue }
                throw LuaStoreError("game_profiles.json 的同一版本不能映射到不同插件")
            }
            map[version] = GameProfile(addonName: addon, version: version, baseDirectory: baseDirectory)
        }
        guard !map.isEmpty else {
            throw LuaStoreError("game_profiles.json 未配置任何游戏版本")
        }
        let def = map[.retail] ?? map[.forever]!
        return GameProfiles(byVersion: map, defaultProfile: def)
    }
}

/// 单个版本已校验的游戏 `.app` 路径绑定。
public struct GameAppBinding: Sendable, Equatable {
    public let profile: GameProfile
    public let appURL: URL
    public let standardizedPath: String

    public init(profile: GameProfile, appURL: URL) {
        self.profile = profile
        self.appURL = appURL
        self.standardizedPath = GameAppPath.normalize(appURL.path)
    }
}

/// macOS 游戏 `.app` 路径规范化与校验。
public enum GameAppPath {
    public static func normalize(_ path: String?) -> String {
        guard let raw = path?.trimmed(), !raw.isEmpty else { return "" }
        return URL(fileURLWithPath: raw).resolvingSymlinksInPath().standardizedFileURL.path
    }

    public static func equals(_ lhs: String?, _ rhs: String?) -> Bool {
        let a = normalize(lhs)
        let b = normalize(rhs)
        return !a.isEmpty && !b.isEmpty && a.caseInsensitiveCompare(b) == .orderedSame
    }

    public static func validate(_ path: String?) -> Result<URL, LuaStoreError> {
        guard let raw = path?.trimmed(), !raw.isEmpty else {
            return .failure(LuaStoreError("未选择游戏程序路径"))
        }
        let url = URL(fileURLWithPath: raw).resolvingSymlinksInPath().standardizedFileURL
        var isDir: ObjCBool = false
        guard FileManager.default.fileExists(atPath: url.path, isDirectory: &isDir) else {
            return .failure(LuaStoreError("所选游戏程序不存在: \(raw)"))
        }
        guard url.pathExtension.equalsIgnoringCase("app") || !isDir.boolValue else {
            return .failure(LuaStoreError("请选择有效的游戏 .app 应用包"))
        }
        return .success(url)
    }
}

/// 线程安全的正式服/无限服路径绑定快照；两者路径冲突时暂停版本识别和部署。
public final class GameAppBindings: @unchecked Sendable {
    private struct Snapshot: Sendable {
        var retailPath: String?
        var foreverPath: String?
        var conflictError: String?
    }

    private let profiles: GameProfiles
    private let lock = NSLock()
    private var snapshot = Snapshot()

    public init(profiles: GameProfiles) {
        self.profiles = profiles
    }

    public var conflictError: String? {
        lock.withLock { snapshot.conflictError }
    }

    public func update(retailPath: String?, foreverPath: String?) {
        let conflict: String? = GameAppPath.equals(retailPath, foreverPath)
            ? "正式服和无限服选择了同一游戏程序。请为两个版本选择不同路径；版本识别和插件部署已暂停。"
            : nil
        lock.withLock {
            snapshot = Snapshot(retailPath: retailPath, foreverPath: foreverPath, conflictError: conflict)
        }
    }

    public func selectedPath(for version: GameVersion) -> String? {
        lock.withLock { version.isForever ? snapshot.foreverPath : snapshot.retailPath }
    }

    public func validBindings() -> [GameAppBinding] {
        let snap = lock.withLock { snapshot }
        if snap.conflictError != nil { return [] }
        var result: [GameAppBinding] = []
        for profile in profiles.all {
            let path = profile.isForever ? snap.foreverPath : snap.retailPath
            if case .success(let url) = GameAppPath.validate(path) {
                result.append(GameAppBinding(profile: profile, appURL: url))
            }
        }
        return result
    }

    public func match(bundleURL: URL) -> GameAppBinding? {
        let normalized = GameAppPath.normalize(bundleURL.path)
        return validBindings().first { $0.standardizedPath.caseInsensitiveCompare(normalized) == .orderedSame }
    }
}
