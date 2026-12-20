import Foundation

/// 按键注入方式。
public enum KeyInjectionMode: String, Sendable, Codable, CaseIterable {
    /// CGEvent.postToPid：投递给游戏进程，不需要游戏在前台。
    case process
    /// CGEvent.post(tap: .cghidEventTap)：系统级输入，需要游戏在前台。
    case system

    public var displayName: String {
        switch self {
        case .process: return "投递到游戏进程"
        case .system: return "系统级输入（需前台）"
        }
    }
}

/// 持久化设置（{root}/settings.json）。对应 Windows 版 window-state.json 中的核心设置。
public struct AppSettings: Sendable, Codable, Equatable {
    public var toggleKey = "XBUTTON2"
    public var sendMode: SendMode = .switch
    /// 画面扫描间隔（ms，独立于逻辑间隔）。
    public var scanMs = 100
    /// 模块逻辑计算间隔（ms，最小 50）。
    public var logicMs = 100
    /// 界面刷新间隔（ms，最小 100）。
    public var renderMs = 100
    /// 正式服手动选定的模块 ID（兼容旧字段）。
    public var selectedModuleId: String?
    /// 按版本保存的手动模块选择（键为 "Retail" / "Forever"）。
    public var selectedModuleIds: [String: String] = [:]
    /// 正式服默认模块（兼容旧字段）。
    public var defaultModules: [DefaultModuleSelection] = []
    /// 按版本保存的默认模块（键为 "Retail" / "Forever"）。
    public var defaultModulesByVersion: [String: [DefaultModuleSelection]] = [:]
    public var gameBundleIdentifiers: [String] = ["com.blizzard.worldofwarcraft"]
    public var keyInjectionMode: KeyInjectionMode = .process
    public var selectedPage: String?
    public var autoStartRuntime = true
    /// 旧单路径字段（加载时自动迁移到 `retailGameAppPath`）。
    public var gameAppPath: String?
    /// 正式服游戏 `.app` 路径。
    public var retailGameAppPath: String?
    /// 无限服游戏 `.app` 路径。
    public var foreverGameAppPath: String?
    /// 配置/宏/模块编辑界面版本模式（自动跟随或手动选择）。
    public var editorVersionMode: EditorVersionMode = .auto

    public init() {}

    private enum CodingKeys: String, CodingKey {
        case toggleKey, sendMode, scanMs, logicMs, renderMs
        case selectedModuleId, selectedModuleIds
        case defaultModules, defaultModulesByVersion
        case gameBundleIdentifiers, keyInjectionMode, selectedPage, autoStartRuntime
        case gameAppPath, retailGameAppPath, foreverGameAppPath, editorVersionMode
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        toggleKey = try c.decodeIfPresent(String.self, forKey: .toggleKey) ?? "XBUTTON2"
        sendMode = try c.decodeIfPresent(SendMode.self, forKey: .sendMode) ?? .switch
        scanMs = max(50, try c.decodeIfPresent(Int.self, forKey: .scanMs) ?? 100)
        logicMs = max(50, try c.decodeIfPresent(Int.self, forKey: .logicMs) ?? 100)
        renderMs = max(100, try c.decodeIfPresent(Int.self, forKey: .renderMs) ?? 100)
        selectedModuleId = try c.decodeIfPresent(String.self, forKey: .selectedModuleId)
        selectedModuleIds = try c.decodeIfPresent([String: String].self, forKey: .selectedModuleIds) ?? [:]
        defaultModules = try c.decodeIfPresent([DefaultModuleSelection].self, forKey: .defaultModules) ?? []
        defaultModulesByVersion = try c.decodeIfPresent([String: [DefaultModuleSelection]].self, forKey: .defaultModulesByVersion) ?? [:]
        gameBundleIdentifiers = try c.decodeIfPresent([String].self, forKey: .gameBundleIdentifiers) ?? ["com.blizzard.worldofwarcraft"]
        keyInjectionMode = try c.decodeIfPresent(KeyInjectionMode.self, forKey: .keyInjectionMode) ?? .process
        selectedPage = try c.decodeIfPresent(String.self, forKey: .selectedPage)
        autoStartRuntime = try c.decodeIfPresent(Bool.self, forKey: .autoStartRuntime) ?? true
        gameAppPath = try c.decodeIfPresent(String.self, forKey: .gameAppPath)
        retailGameAppPath = try c.decodeIfPresent(String.self, forKey: .retailGameAppPath) ?? gameAppPath
        foreverGameAppPath = try c.decodeIfPresent(String.self, forKey: .foreverGameAppPath)
        editorVersionMode = try c.decodeIfPresent(EditorVersionMode.self, forKey: .editorVersionMode) ?? .auto

        if let legacyId = selectedModuleId, selectedModuleIds[GameVersion.retail.rawValue] == nil {
            selectedModuleIds[GameVersion.retail.rawValue] = legacyId
        }
        if !defaultModules.isEmpty, defaultModulesByVersion[GameVersion.retail.rawValue] == nil {
            defaultModulesByVersion[GameVersion.retail.rawValue] = defaultModules
        }
    }

    public func selectedModuleId(for version: GameVersion) -> String? {
        if let v = selectedModuleIds[version.rawValue], !v.isBlank { return v }
        return version.isRetail ? selectedModuleId : nil
    }

    public mutating func setSelectedModuleId(_ id: String?, for version: GameVersion) {
        if let id, !id.isBlank {
            selectedModuleIds[version.rawValue] = id
        } else {
            selectedModuleIds.removeValue(forKey: version.rawValue)
        }
        if version.isRetail { selectedModuleId = id }
    }

    public func defaultModules(for version: GameVersion) -> [DefaultModuleSelection] {
        if let list = defaultModulesByVersion[version.rawValue] { return list }
        return version.isRetail ? defaultModules : []
    }

    public mutating func setDefaultModules(_ list: [DefaultModuleSelection], for version: GameVersion) {
        defaultModulesByVersion[version.rawValue] = list
        if version.isRetail { defaultModules = list }
    }

    public func gameAppPath(for version: GameVersion) -> String? {
        version.isForever ? foreverGameAppPath : (retailGameAppPath ?? gameAppPath)
    }

    public mutating func setGameAppPath(_ path: String?, for version: GameVersion) {
        if version.isForever {
            foreverGameAppPath = path
        } else {
            retailGameAppPath = path
            gameAppPath = path
        }
    }

    public var options: AppOptions {
        options(for: .retail)
    }

    public func options(for version: GameVersion) -> AppOptions {
        AppOptions(toggleKey: toggleKey, mode: sendMode, moduleId: selectedModuleId(for: version),
                   logicMs: logicMs, renderMs: renderMs)
    }

    public static func load(from url: URL) -> AppSettings {
        if let data = try? Data(contentsOf: url), let decoded = try? JSONDecoder().decode(AppSettings.self, from: data) {
            return decoded
        }
        // 首次运行：从早期版本的 cache/settings.json 迁移少量字段。
        var settings = AppSettings()
        let legacy = url.deletingLastPathComponent().appendingPathComponent("cache/settings.json")
        if let text = try? TextFile.read(legacy), let obj = try? JSONParser.parseObject(text) {
            if let key = obj["toggleKey"]?.stringValue, !key.isBlank { settings.toggleKey = key }
            if let mode = obj["sendMode"]?.stringValue, let parsed = SendMode(rawValue: mode) { settings.sendMode = parsed }
            if let ms = JSONHelpers.getInt(obj["logicIntervalMilliseconds"]) { settings.logicMs = max(50, ms) }
            if let ms = JSONHelpers.getInt(obj["renderIntervalMilliseconds"]) { settings.renderMs = max(100, ms) }
        }
        return settings
    }

    public func save(to url: URL) throws {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        try AtomicFile.write(try encoder.encode(self), to: url)
    }
}
