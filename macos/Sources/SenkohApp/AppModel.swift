import AppKit
import Observation
import ShigureCore

/// 组合根 + 界面状态（@MainActor）。持有双版本核心服务，界面只读它的属性并调用方法。
@MainActor
@Observable
final class AppModel {
    // MARK: 服务
    let paths: AppPaths
    let log: LogSink
    let retailModuleStore: ModuleStore
    let foreverModuleStore: ModuleStore
    let locator: WorkspaceGameLocator
    let keyInjector: CGEventKeyInjector
    let trigger: CGTriggerKeyMonitor
    let scanner: ScreenCaptureKitScanner
    let volumeInput: CoreAudioProcessVolumeInput
    let coordinator: RuntimeCoordinator
    let configQueue = ConfigUpdateQueue()
    let iconCatalog: IconCatalogStore
    let keyRecorder = KeyRecorder()

    // 页面退出侧栏时保留草稿和目录（按版本隔离）。
    @ObservationIgnored private var cachedModuleEditors: [GameVersion: ModuleEditorStore] = [:]
    @ObservationIgnored private var cachedConfigEditor: ConfigEditorStore?
    @ObservationIgnored private var cachedMacroEditor: MacroEditorStore?

    func configEditor() -> ConfigEditorStore {
        if let existing = cachedConfigEditor {
            existing.synchronizeVersionIfNeeded()
            return existing
        }
        let store = ConfigEditorStore(model: self)
        cachedConfigEditor = store
        return store
    }

    func macroEditor() -> MacroEditorStore {
        if let existing = cachedMacroEditor {
            existing.synchronizeVersionIfNeeded()
            return existing
        }
        let store = MacroEditorStore(model: self)
        cachedMacroEditor = store
        return store
    }

    func moduleEditor(for version: GameVersion? = nil) -> ModuleEditorStore {
        let ver = version ?? editingVersion
        if let existing = cachedModuleEditors[ver] { return existing }
        let editor = ModuleEditorStore(model: self, version: ver)
        cachedModuleEditors[ver] = editor
        return editor
    }

    func moduleStore(for version: GameVersion) -> ModuleStore {
        version.isForever ? foreverModuleStore : retailModuleStore
    }

    /// 兼容属性：返回当前编辑版本的模块仓库。
    var moduleStore: ModuleStore { moduleStore(for: editingVersion) }

    // MARK: 设置
    var settings: AppSettings {
        didSet { persistSettings() }
    }

    /// 侧栏当前分页。
    var selectedPage: AppPage = .general {
        didSet {
            guard selectedPage != oldValue else { return }
            settings.selectedPage = selectedPage.rawValue
        }
    }

    // MARK: 双版本状态
    /// 当前检测到的运行中游戏版本（未检测到时默认 .retail）。
    private(set) var detectedRunningVersion: GameVersion?
    var runningVersion: GameVersion { detectedRunningVersion ?? .retail }

    /// 编辑器当前针对的游戏版本（自动跟随或手动锁定）。
    var editingVersion: GameVersion {
        settings.editorVersionMode.resolvedVersion(running: runningVersion)
    }

    // MARK: 运行状态
    private(set) var snapshot: RenderSnapshot = .idle()
    private(set) var isRunning = false
    private(set) var runtimeError: String?
    private(set) var logEntries: [LogEntry] = []
    private(set) var configStatus = String(localized: "Yonaguni 目录是唯一配置源；尚未执行手动更新")
    private(set) var configStatusIsError = false
    private(set) var isUpdatingConfig = false
    private(set) var isRecordingKey = false
    var recordingHint: String?

    // MARK: 权限
    private(set) var hasScreenRecording = Permissions.screenRecording
    private(set) var hasAccessibility = Permissions.accessibility
    private(set) var hasInputMonitoring = Permissions.inputMonitoring

    var isPermissionWizardPresented = false
    @ObservationIgnored private var wizardDismissedThisSession = false
    @ObservationIgnored private let launchScreenRecording = Permissions.screenRecording
    @ObservationIgnored private let launchInputMonitoring = Permissions.inputMonitoring

    var screenRecordingNeedsRestart: Bool { hasScreenRecording && !launchScreenRecording }
    var inputMonitoringNeedsRestart: Bool { hasInputMonitoring && !launchInputMonitoring }

    // MARK: 游戏
    private(set) var gameTarget: GameTarget?
    private(set) var retailAddOnsDirectory: URL?
    private(set) var foreverAddOnsDirectory: URL?

    var addOnsDirectory: URL? { addOnsDirectory(for: editingVersion) }
    func addOnsDirectory(for version: GameVersion) -> URL? {
        version.isForever ? foreverAddOnsDirectory : retailAddOnsDirectory
    }

    /// 当前活跃运行时会话所用的版本（用于游戏切换版本时自动重启运行时）。
    private var activeRuntimeVersion: GameVersion = .retail

    private var eventTask: Task<Void, Never>?
    private var lastLoggedFailure: String?
    private var lastLoggedClass: String?
    private var lastLoggedEnabled: Bool?
    private var lastLoggedModule: String?
    private var lastLoggedDetails: String?
    private var frameworkFilesUpgraded = false
    private var logListener: UUID?
    private var workspaceObservers: [NSObjectProtocol] = []

    init() {
        let paths = AppPaths.defaultUserData()
        self.paths = paths
        log = LogSink(capacity: 2000, fileDirectory: paths.logDirectory)
        if let resources = Bundle.main.resourceURL {
            do {
                let migration = try paths.migrateLegacyDataIfNeeded()
                if migration.didMigrateAnything {
                    var parts: [String] = []
                    if migration.migratedSettings { parts.append(String(localized: "应用设置")) }
                    if migration.migratedIconPack { parts.append(String(localized: "图标数据包")) }
                    if migration.backedUpModuleCount > 0 {
                        parts.append(String(localized: "已将 \(migration.backedUpModuleCount) 个旧版 Shigure 模块备份至 module-legacy-backup"))
                    }
                    log.append(String(localized: "已从旧版 Shigure 迁移数据：\(parts.joined(separator: "、"))"))
                }
                try paths.seed(fromBundleResources: resources)
                let upgraded = try paths.upgradeFrameworkFiles(fromBundleResources: resources)
                if !upgraded.isEmpty {
                    frameworkFilesUpgraded = true
                    log.append(String(localized: "插件框架已随 app 升级 \(upgraded.count) 个文件: \(upgraded.joined(separator: ", "))"))
                }
            } catch {
                log.append(String(localized: "初始化用户数据目录失败: \(error.localizedDescription)"))
            }
        }
        let settings = AppSettings.load(from: paths.settingsFile)
        self.settings = settings
        if let saved = settings.selectedPage {
            if saved == "macros" {
                selectedPage = .config
            } else if let page = AppPage(rawValue: saved) {
                selectedPage = page
            }
        }
        retailModuleStore = ModuleStore(moduleDirectory: paths.moduleDirectory(for: .retail))
        foreverModuleStore = ModuleStore(moduleDirectory: paths.moduleDirectory(for: .forever))
        let bindings = GameAppBindings(profiles: paths.loadProfiles())
        bindings.update(retailPath: settings.retailGameAppPath, foreverPath: settings.foreverGameAppPath)
        locator = WorkspaceGameLocator(identifiers: settings.gameBundleIdentifiers, bindings: bindings)
        keyInjector = CGEventKeyInjector(locator: locator, mode: settings.keyInjectionMode)
        trigger = CGTriggerKeyMonitor()
        scanner = ScreenCaptureKitScanner(locator: locator)
        volumeInput = CoreAudioProcessVolumeInput(locator: locator)
        iconCatalog = IconCatalogStore(packageURL: paths.iconPackFile)

        let scanner = self.scanner
        let volumeInput = self.volumeInput
        let keyInjector = self.keyInjector
        let trigger = self.trigger
        let retailStore = self.retailModuleStore
        let foreverStore = self.foreverModuleStore
        let box = RuntimeSnapshotBox()
        coordinator = RuntimeCoordinator { options, sessionId, publish in
            let snap = box.value
            let ver = snap.runningVersion
            let store = ver.isForever ? foreverStore : retailStore
            let config = (try? ConfigService.load(configDirectory: paths.configDirectory(for: ver), version: ver))
                ?? ConfigService(root: JSONObject())
            let keymapService = KeymapService(paths: paths, config: config, version: ver)
            let logic = LogicRegistry(
                keymapService: keymapService,
                moduleStore: store,
                selectedModuleId: options.moduleId,
                defaultModules: snap.settings.defaultModules(for: ver)
            )
            return ShigureRuntime(
                options: options,
                sessionId: sessionId,
                runningVersion: ver,
                scanner: scanner,
                stateBuilder: StateBuilder(config: config),
                keyOutput: keyInjector,
                trigger: trigger,
                logic: logic,
                volumeInput: volumeInput,
                onSnapshot: publish
            )
        }
        runtimeBox = box
        box.value = RuntimeSnapshot(settings: settings, runningVersion: .retail)
        logEntries = log.all
        logListener = log.addListener { [weak self] entry in
            Task { @MainActor [weak self] in
                guard let self else { return }
                self.logEntries.append(entry)
                if self.logEntries.count > 2000 { self.logEntries.removeFirst(self.logEntries.count - 2000) }
            }
        }
        observeWorkspace()
        startEventLoop()
        refreshGameTarget()
        iconCatalog.activeVersion = editingVersion
        trigger.startLatchIfPossible()
        log.append(String(localized: "Shigure \(AppInfo.version) 已启动，数据目录: \(paths.root.path)"))
    }

    struct RuntimeSnapshot: Sendable {
        var settings: AppSettings
        var runningVersion: GameVersion
    }

    private let runtimeBox: RuntimeSnapshotBox

    final class RuntimeSnapshotBox: @unchecked Sendable {
        private let lock = NSLock()
        private var stored = RuntimeSnapshot(settings: AppSettings(), runningVersion: .retail)
        var value: RuntimeSnapshot {
            get { lock.withLock { stored } }
            set { lock.withLock { stored = newValue } }
        }
    }

    private func persistSettings() {
        runtimeBox.value = RuntimeSnapshot(settings: settings, runningVersion: runningVersion)
        locator.setIdentifiers(settings.gameBundleIdentifiers)
        locator.updateBindings(retailPath: settings.retailGameAppPath, foreverPath: settings.foreverGameAppPath)
        keyInjector.setMode(settings.keyInjectionMode)
        iconCatalog.activeVersion = editingVersion
        do {
            try settings.save(to: paths.settingsFile)
        } catch {
            log.append(String(localized: "保存设置失败: \(error.localizedDescription)"))
        }
    }

    // MARK: 事件循环

    private func startEventLoop() {
        eventTask = Task { [weak self] in
            guard let self else { return }
            let stream = await coordinator.events()
            for await event in stream {
                guard !Task.isCancelled else { break }
                await MainActor.run { self.handle(event) }
            }
        }
    }

    private func handle(_ event: RuntimeEvent) {
        switch event {
        case .snapshot(let snapshot):
            Task { [weak self] in
                guard let self, let current = await self.coordinator.currentSessionId else { return }
                guard snapshot.sessionId == current else { return }
                self.apply(snapshot)
            }
        case .failed(_, let message):
            runtimeError = message
            log.append(String(localized: "运行时错误: \(message)"))
        case .stopped:
            Task { [weak self] in
                guard let self else { return }
                let running = await self.coordinator.isRunning
                self.isRunning = running
            }
        }
    }

    private func apply(_ snapshot: RenderSnapshot) {
        self.snapshot = snapshot
        isRunning = true
        if let target = snapshot.target, target != gameTarget {
            gameTarget = target
            refreshAddOnsDirectories()
        }
        writeSnapshotLog(snapshot)
    }

    private func writeSnapshotLog(_ s: RenderSnapshot) {
        if let failure = s.scanFailureReason {
            if failure != lastLoggedFailure {
                log.append(String(localized: "扫描失败: \(failure)"))
                lastLoggedFailure = failure
            }
        } else if lastLoggedFailure != nil {
            log.append(String(localized: "扫描已恢复"))
            lastLoggedFailure = nil
        }
        if let className = s.className {
            let text = "\(className) / \(s.specName ?? "-")"
            if text != lastLoggedClass {
                log.append(String(localized: "识别职业: \(text)"))
                lastLoggedClass = text
            }
        }
        if s.enabled != lastLoggedEnabled {
            log.append(String(localized: s.enabled ? "逻辑已开启" : "逻辑已关闭"))
            lastLoggedEnabled = s.enabled
        }
        if let module = s.moduleName, module != lastLoggedModule {
            log.append(String(localized: "匹配模块: \(module)"))
            lastLoggedModule = module
        }
        var details: [String] = []
        if let v = s.unitInfo["动作单位"] { details.append(String(localized: "目标 \(v.displayText)")) }
        if let v = s.unitInfo["动作按键"], v.displayText != "-" { details.append(String(localized: "按键 \(v.displayText)")) }
        if let v = s.unitInfo["动作延迟"], v.displayText != "-" { details.append(String(localized: "动作延迟 \(v.displayText)")) }
        if let v = s.unitInfo["逻辑延迟"], v.displayText != "-" { details.append(String(localized: "逻辑延迟 \(v.displayText)")) }
        if let v = s.unitInfo["规则编号"] { details.append(String(localized: "规则 \(v.displayText)")) }
        if let v = s.unitInfo["发送失败"] { details.append(String(localized: "发送失败 \(v.displayText)")) }
        if let v = s.unitInfo["音量识别错误"] { details.append(v.displayText) }
        let step = localizedReferenceText(s.currentStep)
        let line = details.isEmpty ? step : String(localized: "\(step)（\(details.joined(separator: String(localized: "，")))）")
        if line != lastLoggedDetails {
            log.append(line)
            lastLoggedDetails = line
        }
    }

    // MARK: 工作区观察

    private func observeWorkspace() {
        let center = NSWorkspace.shared.notificationCenter
        for name in [NSWorkspace.didLaunchApplicationNotification, NSWorkspace.didTerminateApplicationNotification, NSWorkspace.didActivateApplicationNotification] {
            let observer = center.addObserver(forName: name, object: nil, queue: .main) { [weak self] note in
                let launchedPid = (note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication)?.processIdentifier
                let isLaunch = name == NSWorkspace.didLaunchApplicationNotification
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    let wasPresent = self.gameTarget != nil
                    let prevVersion = self.runningVersion
                    self.locator.invalidate()
                    self.refreshGameTarget()
                    if isLaunch, let launchedPid,
                       self.locator.runningGameApplications().contains(where: { $0.processIdentifier == launchedPid }),
                       !wasPresent {
                        self.log.append(String(localized: "检测到目标游戏进程已打开（\(self.runningVersion.displayName)），正在自动更新配置"))
                        self.updateConfigFromProject(version: self.runningVersion, showFeedback: false)
                    } else if self.isRunning, self.runningVersion != prevVersion, self.detectedRunningVersion != nil {
                        self.log.append(String(localized: "检测到前台游戏切换至 \(self.runningVersion.displayName)，正在切换运行会话"))
                        self.restartRuntime(reason: String(localized: "游戏版本切换至 \(self.runningVersion.displayName)"))
                    }
                }
            }
            workspaceObservers.append(observer)
        }
        let activation = NSApplication.didBecomeActiveNotification
        let observer = NotificationCenter.default.addObserver(forName: activation, object: nil, queue: .main) { [weak self] _ in
            Task { @MainActor [weak self] in self?.refreshPermissions() }
        }
        workspaceObservers.append(observer)
    }

    func refreshGameTarget() {
        gameTarget = locator.currentTarget()
        detectedRunningVersion = locator.detectedRunningVersion()
        runtimeBox.value = RuntimeSnapshot(settings: settings, runningVersion: runningVersion)
        iconCatalog.activeVersion = editingVersion
        refreshAddOnsDirectories()
    }

    private func refreshAddOnsDirectories() {
        retailAddOnsDirectory = locator.addOnsDirectory(for: .retail)
        foreverAddOnsDirectory = locator.addOnsDirectory(for: .forever)
    }

    func refreshPermissions() {
        hasScreenRecording = Permissions.screenRecording
        hasAccessibility = Permissions.accessibility
        hasInputMonitoring = Permissions.inputMonitoring
        if hasInputMonitoring { trigger.startLatchIfPossible() }
    }

    var missingPermissions: [String] {
        var list: [String] = []
        if !hasScreenRecording { list.append(String(localized: "屏幕录制")) }
        if !hasAccessibility { list.append(String(localized: "辅助功能")) }
        return list
    }

    func presentPermissionWizardIfNeeded() {
        guard !wizardDismissedThisSession else { return }
        refreshPermissions()
        if !hasScreenRecording || !hasAccessibility {
            isPermissionWizardPresented = true
        }
    }

    func presentPermissionWizard() { isPermissionWizardPresented = true }

    func dismissPermissionWizard() {
        isPermissionWizardPresented = false
        wizardDismissedThisSession = true
    }

    // MARK: 运行时控制

    func startRuntime() {
        guard validateRuntimeOptions() else { return }
        let ver = runningVersion
        activeRuntimeVersion = ver
        runtimeBox.value = RuntimeSnapshot(settings: settings, runningVersion: ver)
        Task {
            await configQueue.waitUntilIdle()
            await coordinator.start(settings.options(for: ver))
            isRunning = await coordinator.isRunning
            log.append(String(localized: "运行会话已启动（\(ver.displayName)，触发键 \(settings.toggleKey)，模式 \(String(localized: settings.sendMode.localizedName))）"))
        }
    }

    func restartRuntime(reason: String? = nil) {
        guard validateRuntimeOptions() else { return }
        let ver = runningVersion
        activeRuntimeVersion = ver
        runtimeBox.value = RuntimeSnapshot(settings: settings, runningVersion: ver)
        Task {
            await configQueue.waitUntilIdle()
            let wasRunning = await coordinator.isRunning
            await coordinator.restart(settings.options(for: ver))
            isRunning = await coordinator.isRunning
            if let reason, wasRunning { log.append(String(localized: "\(reason), 重新启动运行（\(ver.displayName)）")) }
        }
    }

    func stopRuntime() {
        Task {
            await coordinator.stop()
            isRunning = await coordinator.isRunning
            snapshot = .idle(step: String(localized: "已停止"))
            log.append(String(localized: "运行会话已停止"))
        }
    }

    func toggleEnabled() { Task { await coordinator.toggleEnabled() } }
    func setEnabled(_ value: Bool) { Task { await coordinator.setEnabled(value) } }
    func setObserveVolume(_ value: Bool) { Task { await coordinator.setObserveVolume(value) } }

    private func validateRuntimeOptions() -> Bool {
        if MacKeyCodes.isUnsupportedToggleKey(settings.toggleKey) {
            runtimeError = String(localized: "触发键不支持 Option(ALT) 或单独的修饰键，请选择其他按键。")
            return false
        }
        if trigger.resolve(keyName: settings.toggleKey) == nil {
            runtimeError = String(localized: "无法识别触发键: \(settings.toggleKey)")
            return false
        }
        runtimeError = nil
        return true
    }

    func testSend(hotkey: String) -> String {
        let result = keyInjector.send(hotkey: hotkey, expectedTarget: nil)
        let message = result.succeeded ? String(localized: "已向游戏发送 \(hotkey)") : String(localized: "发送失败: \(result.failureReason ?? String(localized: "未知原因"))")
        log.append(String(localized: "测试发送: \(message)"))
        return message
    }

    // MARK: 触发键录制

    func beginRecordingToggleKey() {
        isRecordingKey = true
        recordingHint = String(localized: "请按任意键...")
        keyRecorder.begin { [weak self] outcome in
            guard let self else { return }
            self.isRecordingKey = false
            switch outcome {
            case .cancelled:
                self.recordingHint = nil
                self.log.append(String(localized: "已取消按键录入"))
            case .unsupported(let reason):
                self.recordingHint = reason
                self.log.append(String(localized: "触发键录入失败: \(reason)"))
                Task { try? await Task.sleep(for: .seconds(2)); await MainActor.run { self.recordingHint = nil } }
            case .captured(let name):
                self.recordingHint = nil
                self.settings.toggleKey = name
                self.log.append(String(localized: "已录入触发键: \(name)"))
                self.restartRuntime(reason: String(localized: "触发键已变更"))
            }
        }
    }

    func cancelRecordingToggleKey() {
        keyRecorder.end()
        isRecordingKey = false
        recordingHint = nil
    }

    // MARK: 模块（按版本隔离）

    func liveModuleMatches(for version: GameVersion? = nil) -> [ModuleDefinition] {
        let ver = version ?? editingVersion
        let store = moduleStore(for: ver)
        guard ver == snapshot.runningVersion, let state = snapshot.state else {
            return store.getModules()
        }
        return store.findMatches(
            classId: snapshot.classId,
            specId: ver.isForever ? 1 : snapshot.specId,
            partyType: state.getInt("队伍类型"),
            heroTalent: ver.isForever ? nil : state.getInt("英雄天赋")
        )
    }

    var liveModuleMatches: [ModuleDefinition] { liveModuleMatches(for: editingVersion) }

    func moduleFilterCaption(for version: GameVersion? = nil) -> String {
        let ver = version ?? editingVersion
        guard ver == snapshot.runningVersion, let state = snapshot.state else {
            return String(localized: "筛选（\(ver.displayName)）: 等待游戏状态")
        }
        let cls = snapshot.className.map { "\($0) (\(snapshot.classId ?? 0))" } ?? "-"
        if ver.isForever {
            return String(localized: "筛选（无限服）: \(cls) / 队伍类型 \(state.getInt("队伍类型"))")
        }
        let spec = snapshot.specName.map { "\($0) (\(snapshot.specId ?? 0))" } ?? "-"
        return String(localized: "筛选（正式服）: \(cls) / \(spec) / 队伍类型 \(state.getInt("队伍类型")) / 英雄天赋 \(state.getInt("英雄天赋"))")
    }

    var moduleFilterCaption: String { moduleFilterCaption(for: editingVersion) }

    func selectModule(_ id: String?, for version: GameVersion? = nil) {
        let ver = version ?? editingVersion
        settings.setSelectedModuleId(id, for: ver)
        let store = moduleStore(for: ver)
        log.append(String(localized: "[\(ver.displayName)] 模块选择: \(id.flatMap { mid in store.getModulesForDisplay().first { $0.id == mid }?.name } ?? String(localized: "自动选择"))"))
        if ver == runningVersion {
            restartRuntime(reason: String(localized: "模块选择已变更"))
        }
    }

    func setDefaultModule(_ selection: DefaultModuleSelection, for version: GameVersion? = nil) {
        let ver = version ?? editingVersion
        var list = settings.defaultModules(for: ver)
        list.removeAll { $0.hasSameFilter(classId: selection.classId, specId: selection.specId, partyType: selection.partyType, heroTalent: selection.heroTalent) }
        list.append(selection)
        settings.setDefaultModules(list, for: ver)
        let name = moduleStore(for: ver).getModulesForDisplay().first { $0.id == selection.moduleId }?.name ?? selection.moduleId
        log.append(String(localized: "[\(ver.displayName)] 默认模块: \(name)"))
        if ver == runningVersion {
            restartRuntime(reason: String(localized: "默认模块已变更"))
        }
    }

    func removeDefaultModule(_ selection: DefaultModuleSelection, for version: GameVersion? = nil) {
        let ver = version ?? editingVersion
        var list = settings.defaultModules(for: ver)
        list.removeAll { $0 == selection }
        settings.setDefaultModules(list, for: ver)
        if ver == runningVersion {
            restartRuntime(reason: String(localized: "默认模块已变更"))
        }
    }

    var moduleReloadVersion = 0
    var catalogVersion = 0

    func reloadModules(version: GameVersion? = nil, reason: String? = nil) {
        let targetVersions = version.map { [$0] } ?? GameVersion.allCases
        let reason = reason ?? String(localized: "刷新模块")
        enqueueConfigWork(label: reason) { [self] in
            var anyChanges = false
            for ver in targetVersions {
                self.moduleStore(for: ver).reload()
                if let imported = try await self.importModuleDependencies(for: ver), imported.hasChanges {
                    anyChanges = true
                    self.log.append(String(localized: "[\(ver.displayName)] 模块依赖已导入: 配置新增 \(imported.configAdded) 项、更新 \(imported.configUpdated) 项、宏新增 \(imported.macrosAdded) 项"))
                }
            }
            self.moduleReloadVersion += 1
            return anyChanges
        } completion: { [self] result in
            switch result {
            case .success:
                self.restartRuntime(reason: reason)
            case .failure(let error):
                self.log.append(String(localized: "\(reason)失败: \(error.localizedDescription)"))
            }
        }
    }

    func importModuleDependencies(for version: GameVersion) async throws -> ModuleDependencyService.ImportResult? {
        let store = moduleStore(for: version)
        let service = ModuleDependencyService(paths: paths, version: version)
        let result = try service.importAll(store.getModulesForImport())
        store.setImportIssues(rejected: result.rejected.map(\.moduleId), conflicted: Array(result.conflictedModuleIds))
        for module in result.sanitizedModules {
            _ = try? store.saveDependenciesInPlace(module)
        }
        for rejected in result.rejected { log.append(String(localized: "[\(version.displayName)] 模块「\(rejected.moduleName)」被拒绝: \(rejected.reason)")) }
        for conflict in result.conflicts.prefix(20) { log.append(String(localized: "[\(version.displayName)] 依赖冲突: \(conflict)")) }
        if result.hasChanges {
            _ = try regenerateConfigAndKeymap(for: version)
            _ = deployAddon(for: version)
        }
        return result
    }

    // MARK: 配置生成与部署

    private func enqueueConfigWork<T: Sendable>(label: String, _ work: @escaping @MainActor () async throws -> T, completion: @escaping @MainActor (Result<T, Error>) -> Void) {
        Task {
            let task = await configQueue.enqueue { @MainActor in try await work() }
            do {
                let value = try await task.value
                completion(.success(value))
            } catch {
                completion(.failure(error))
            }
        }
    }

    struct ConfigUpdateOutcome: Sendable {
        var configFiles = 0
        var keymapFiles = 0
        var warnings: [String] = []
        var sync: AddonSyncResult?
    }

    func regenerateConfigAndKeymap(for version: GameVersion? = nil) throws -> ConfigUpdateOutcome {
        let versions = version.map { [$0] } ?? GameVersion.allCases
        var outcome = ConfigUpdateOutcome()
        for ver in versions {
            let configResult = try YonaguniConfigConverter.updateFromClassDirectory(
                paths.yonaguniClassDirectory,
                configDirectory: paths.configDirectory(for: ver),
                isForever: ver.isForever
            )
            outcome.configFiles += configResult.updatedFiles.count
            outcome.warnings.append(contentsOf: configResult.warnings)
            let macrosFile = paths.classMacrosFile(isForever: ver.isForever)
            if FileManager.default.fileExists(atPath: macrosFile.path) {
                let keymapResult = try YonaguniKeymapConverter.updateFromClassMacros(
                    macrosFile,
                    keymapDirectory: paths.keymapDirectory(for: ver),
                    isForever: ver.isForever
                )
                outcome.keymapFiles += keymapResult.updatedFiles.count
                outcome.warnings.append(contentsOf: keymapResult.warnings)
            } else {
                log.append(String(localized: "[\(ver.displayName)] 未找到 \(macrosFile.lastPathComponent)，已跳过 keymap 更新"))
            }
        }
        catalogVersion += 1
        return outcome
    }

    func deployAddon(for version: GameVersion? = nil, singleFile relativePath: String? = nil) -> AddonSyncResult? {
        let ver = version ?? editingVersion
        let target = locator.addOnsDirectory(for: ver).map { $0.appendingPathComponent(AddonConventions.addonName, isDirectory: true) }
        let iconsSource = paths.interfaceIconsDirectory(for: ver)
        do {
            let result: AddonSyncResult
            if let relativePath {
                result = try ShigureAddonSync.synchronizeFile(sourceRoot: paths.yonaguniDirectory, targetRoot: target, relativePath: relativePath)
            } else {
                result = try ShigureAddonSync.synchronizeAll(
                    sourceRoot: paths.yonaguniDirectory,
                    targetRoot: target,
                    interfaceIconsSource: FileManager.default.fileExists(atPath: iconsSource.path) ? iconsSource : nil
                )
            }
            log.append(String(localized: "[\(ver.displayName)] 插件同步: \(localizedAddonSyncSummary(result))"))
            for notice in result.notices {
                log.append(String(localized: "[\(ver.displayName)] 插件提示: \(notice)"))
            }
            return result
        } catch {
            log.append(String(localized: "[\(ver.displayName)] 插件同步失败: \(error.localizedDescription)"))
            return nil
        }
    }

    func updateConfigFromProject(version: GameVersion? = nil, showFeedback: Bool) {
        let ver = version ?? editingVersion
        isUpdatingConfig = true
        configStatus = String(localized: "正在为 \(ver.displayName) 生成配置并同步 Yonaguni 插件…")
        configStatusIsError = false
        enqueueConfigWork(label: String(localized: "更新配置")) { [self] in
            var outcome = try self.regenerateConfigAndKeymap(for: ver)
            outcome.sync = self.deployAddon(for: ver)
            return outcome
        } completion: { [self] result in
            self.isUpdatingConfig = false
            switch result {
            case .success(let outcome):
                let syncOK = outcome.sync?.completedSuccessfully ?? false
                if syncOK && outcome.warnings.isEmpty {
                    self.configStatus = String(localized: "[\(ver.displayName)] 已更新 \(outcome.configFiles) 个配置，并完成 Yonaguni 插件同步")
                    self.configStatusIsError = false
                } else {
                    var issues: [String] = []
                    if !syncOK { issues.append(outcome.sync?.summary ?? String(localized: "游戏同步未完成")) }
                    if !outcome.warnings.isEmpty { issues.append(String(localized: "存在 \(outcome.warnings.count) 条转换警告")) }
                    self.configStatus = String(localized: "[\(ver.displayName)] 配置已更新；") + issues.joined(separator: String(localized: "；"))
                    self.configStatusIsError = !syncOK
                }
                self.log.append(String(localized: "[\(ver.displayName)] 已从 Yonaguni 更新配置: \(outcome.configFiles) 个 config、\(outcome.keymapFiles) 个 keymap"))
                for warning in outcome.warnings.prefix(20) { self.log.append(String(localized: "转换警告: \(warning)")) }
                if ver == self.runningVersion {
                    self.restartRuntime(reason: String(localized: "配置已更新"))
                }
            case .failure(let error):
                self.configStatus = String(localized: "更新失败: \(error.localizedDescription)")
                self.configStatusIsError = true
                self.log.append(String(localized: "更新配置失败: \(error.localizedDescription)"))
            }
        }
    }

    struct LuaSaveOutcome: Sendable {
        var notes: String
        var hasIssue: Bool
    }

    func afterLuaSaved(relativePath: String, classId: Int?, version: GameVersion? = nil) async -> LuaSaveOutcome {
        let ver = version ?? editingVersion
        let task = await configQueue.enqueue { @MainActor [self] in
            var notes: [String] = []
            var hasIssue = false
            if let classId {
                let (saved, failed, missing) = self.recaptureDependencies(classId: classId, version: ver)
                notes.append(String(localized: "已一并保存 \(ver.displayName) 该职业的 \(saved) 个模块") + (missing > 0 ? String(localized: "（\(missing) 个模块未携带依赖）") : ""))
                if failed > 0 {
                    notes.append(String(localized: "\(failed) 个模块保存失败，详情见日志"))
                    hasIssue = true
                }
            }
            _ = try self.regenerateConfigAndKeymap(for: ver)
            let sync = self.deployAddon(for: ver, singleFile: relativePath)
            if let sync, !sync.completedSuccessfully {
                notes.append(String(localized: "游戏插件同步未完成：\(localizedAddonSyncSummary(sync))"))
                hasIssue = true
            } else {
                notes.append(String(localized: "请在游戏内重载界面 (/reload)"))
            }
            if ver == self.runningVersion {
                self.restartRuntime(reason: String(localized: "配置已更新"))
            }
            return LuaSaveOutcome(notes: notes.joined(separator: "\n"), hasIssue: hasIssue)
        }
        do {
            return try await task.value
        } catch {
            log.append(String(localized: "保存后的更新失败: \(error.localizedDescription)"))
            return LuaSaveOutcome(notes: String(localized: "本地 Lua 已保存，但后续更新失败：\(error.localizedDescription)"), hasIssue: true)
        }
    }

    private func recaptureDependencies(classId: Int, version: GameVersion) -> (saved: Int, failed: Int, missing: Int) {
        let store = moduleStore(for: version)
        let service = ModuleDependencyService(paths: paths, version: version)
        var saved = 0, failed = 0, missing = 0
        for var module in store.getModulesForImport() where module.match.classId == classId {
            do {
                if let warning = try service.capture(&module) {
                    missing += 1
                    log.append(String(localized: "[\(version.displayName)] 模块「\(module.name)」: \(warning)"))
                }
                _ = try store.saveDependenciesInPlace(module)
                saved += 1
            } catch {
                failed += 1
                log.append(String(localized: "[\(version.displayName)] 模块「\(module.name)」依赖更新失败: \(error.localizedDescription)"))
            }
        }
        return (saved, failed, missing)
    }

    func performStartupSequence() {
        enqueueConfigWork(label: String(localized: "启动")) { [self] in
            for ver in GameVersion.allCases {
                var didWork = false
                let cfgDir = paths.configDirectory(for: ver)
                let kmDir = paths.keymapDirectory(for: ver)
                let classes = ClassNames.allClasses(isForever: ver.isForever)
                let missing = !FileManager.default.fileExists(atPath: cfgDir.appendingPathComponent("common.json").path)
                    || classes.contains { !FileManager.default.fileExists(atPath: cfgDir.appendingPathComponent("\(ClassNames.configFileName($0.id)).json").path) }
                    || classes.contains { !FileManager.default.fileExists(atPath: kmDir.appendingPathComponent("\(ClassNames.configFileName($0.id).lowercased()).json").path) }
                if missing {
                    log.append(String(localized: "[\(ver.displayName)] 检测到 config 或 keymap 缺失，正在从 Yonaguni 自动生成"))
                    _ = try regenerateConfigAndKeymap(for: ver)
                    didWork = true
                }
                if let imported = try await importModuleDependencies(for: ver), imported.hasChanges { didWork = true }
                if (!didWork || frameworkFilesUpgraded), locator.addOnsDirectory(for: ver) != nil {
                    _ = deployAddon(for: ver)
                }
            }
        } completion: { [self] result in
            if case .failure(let error) = result {
                log.append(String(localized: "启动初始化失败: \(error.localizedDescription)"))
            }
            if settings.autoStartRuntime { startRuntime() }
        }
    }

    // MARK: 退出

    func shutdown() async {
        keyRecorder.end()
        await coordinator.stop()
        await configQueue.waitUntilIdle()
        eventTask?.cancel()
    }

    // MARK: 辅助

    func openModuleDirectory(for version: GameVersion? = nil) {
        let ver = version ?? editingVersion
        NSWorkspace.shared.activateFileViewerSelecting([paths.moduleDirectory(for: ver)])
    }

    func revealInFinder(_ url: URL) {
        NSWorkspace.shared.activateFileViewerSelecting([url])
    }

    func clearLog() {
        log.clear()
        logEntries.removeAll()
    }

    var logText: String {
        logEntries.map(\.formatted).joined(separator: "\n")
    }
}
