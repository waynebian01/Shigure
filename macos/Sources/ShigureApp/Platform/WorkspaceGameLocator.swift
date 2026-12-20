import AppKit
import CoreGraphics
import ShigureCore

/// 定位游戏进程与其最前的可见窗口，并根据正式服/无限服 `.app` 路径绑定识别当前运行版本。
final class WorkspaceGameLocator: @unchecked Sendable {
    private let lock = NSLock()
    private var identifiers: [String]
    private let bindings: GameAppBindings
    private var cache: (target: GameTarget?, version: GameVersion?, at: ContinuousClock.Instant)?
    private let cacheTTL: Duration = .milliseconds(200)

    init(identifiers: [String], bindings: GameAppBindings) {
        self.identifiers = identifiers
        self.bindings = bindings
    }

    func setIdentifiers(_ values: [String]) {
        lock.withLock {
            identifiers = values
            cache = nil
        }
    }

    func updateBindings(retailPath: String?, foreverPath: String?) {
        bindings.update(retailPath: retailPath, foreverPath: foreverPath)
        lock.withLock { cache = nil }
    }

    var conflictError: String? { bindings.conflictError }

    var configuredIdentifiers: [String] { lock.withLock { identifiers } }

    func describeConfigured() -> String {
        let ids = configuredIdentifiers.filter { !$0.isEmpty }
        return ids.isEmpty ? String(localized: "未配置") : ids.joined(separator: String(localized: "、"))
    }

    private func matchesIdentifier(_ app: NSRunningApplication, _ ids: [String]) -> Bool {
        for id in ids where !id.isEmpty {
            if let bundleId = app.bundleIdentifier, bundleId.caseInsensitiveCompare(id) == .orderedSame { return true }
            if let name = app.localizedName, name.caseInsensitiveCompare(id) == .orderedSame { return true }
            if let exe = app.executableURL?.lastPathComponent, exe.caseInsensitiveCompare(id) == .orderedSame { return true }
        }
        return false
    }

    func runningGameApplications() -> [NSRunningApplication] {
        let valid = bindings.validBindings()
        if !valid.isEmpty {
            return NSWorkspace.shared.runningApplications.filter { app in
                guard let url = app.bundleURL else { return false }
                return bindings.match(bundleURL: url) != nil
            }
        }
        if bindings.conflictError != nil { return [] }
        let ids = configuredIdentifiers
        return NSWorkspace.shared.runningApplications.filter { matchesIdentifier($0, ids) }
    }

    /// 最前的候选窗口与识别出的运行版本（缓存 200ms）。
    func currentMatch() -> (target: GameTarget?, version: GameVersion?) {
        let now = ContinuousClock.now
        if let cache = lock.withLock({ cache }), now - cache.at < cacheTTL {
            return (cache.target, cache.version)
        }
        let result = locate()
        lock.withLock { cache = (result.target, result.version, now) }
        return result
    }

    func currentTarget() -> GameTarget? {
        currentMatch().target
    }

    func detectedRunningVersion() -> GameVersion? {
        currentMatch().version
    }

    func invalidate() {
        lock.withLock { cache = nil }
    }

    private func locate() -> (target: GameTarget?, version: GameVersion?) {
        if bindings.conflictError != nil { return (nil, nil) }
        let apps = runningGameApplications()
        guard !apps.isEmpty else { return (nil, nil) }
        let appByPid = Dictionary(uniqueKeysWithValues: apps.map { ($0.processIdentifier, $0) })
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else {
            return (nil, nil)
        }
        for info in list {
            guard let pid = (info[kCGWindowOwnerPID as String] as? NSNumber)?.int32Value,
                  let app = appByPid[pid] else { continue }
            let layer = (info[kCGWindowLayer as String] as? NSNumber)?.intValue ?? 0
            guard layer == 0 else { continue }
            guard let number = (info[kCGWindowNumber as String] as? NSNumber)?.uint32Value,
                  let boundsDict = info[kCGWindowBounds as String] as? NSDictionary,
                  let bounds = CGRect(dictionaryRepresentation: boundsDict) else { continue }
            guard bounds.width >= 64, bounds.height >= 64 else { continue }
            let matchedVersion: GameVersion
            if let url = app.bundleURL, let bound = bindings.match(bundleURL: url) {
                matchedVersion = bound.profile.version
            } else if let path = app.bundleURL?.path.lowercased(), path.contains("_classic_") || path.contains("forever") {
                matchedVersion = .forever
            } else {
                matchedVersion = .retail
            }
            return (GameTarget(pid: pid, windowID: number, bounds: bounds, bundleURL: app.bundleURL), matchedVersion)
        }
        return (nil, nil)
    }

    /// 所有已安装的候选游戏 .app（供设置页快速选择）。
    func installedGameApps() -> [URL] {
        var result: [URL] = []
        for id in configuredIdentifiers where id.contains(".") {
            for url in NSWorkspace.shared.urlsForApplications(withBundleIdentifier: id) where !result.contains(url) {
                result.append(url)
            }
        }
        return result.sorted { ($0.path.contains("_retail_") ? 0 : 1, $0.path) < ($1.path.contains("_retail_") ? 0 : 1, $1.path) }
    }

    /// 针对指定版本的部署目标 `Interface/AddOns` 目录。
    /// 优先使用通用页明确绑定的该版本 `.app` 路径；若未绑定，则仅在未冲突时回退到运行中同版本进程或自动探测。
    func addOnsDirectory(for version: GameVersion) -> URL? {
        if bindings.conflictError != nil { return nil }
        if let selected = bindings.selectedPath(for: version) {
            if case .success(let url) = GameAppPath.validate(selected) {
                return WowAddonLocator.findAddOnsDirectory(bundleURL: url)
            }
            return nil
        }
        // 未显式绑定时，仅在正式服回退到运行中或 LaunchServices 检测到的 _retail_
        if version.isRetail {
            if let running = runningGameApplications().first?.bundleURL {
                return WowAddonLocator.findAddOnsDirectory(bundleURL: running)
            }
            if let retail = installedGameApps().first(where: { $0.path.contains("_retail_") }) ?? installedGameApps().first {
                return WowAddonLocator.findAddOnsDirectory(bundleURL: retail)
            }
        }
        return nil
    }

    func addOnsDirectory() -> URL? {
        addOnsDirectory(for: detectedRunningVersion() ?? .retail)
    }
}
