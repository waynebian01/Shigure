import AppKit
import SwiftUI
import UniformTypeIdentifiers
import ShigureCore

/// 通用设置页：遵循 macOS「系统设置」设计语言（居中阅读宽度、左标题+副标题/右控件对齐、Section Footer 说明、语义图标徽章）。
struct GeneralPage: View {
    @Environment(AppModel.self) private var model
    @State private var testHotkey = "CTRL-NUMPAD1"
    @State private var testResult: String?
    @State private var showAdvancedTiming = false

    var body: some View {
        @Bindable var model = model
        GeometryReader { geo in
            let horizontalInset = max(0, (geo.size.width - 760) / 2)
            Form {
            // MARK: 1. 游戏客户端与版本
            Section {
                LabeledContent {
                    Picker("", selection: $model.settings.editorVersionMode) {
                        Text("自动").tag(EditorVersionMode.auto)
                        Text("正式服").tag(EditorVersionMode.retail)
                        Text("无限服").tag(EditorVersionMode.forever)
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .fixedSize()
                } label: {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("编辑目标版本")
                        Text("运行中：\(model.detectedRunningVersion?.displayName ?? String(localized: "未运行")) · 当前编辑：\(model.editingVersion.displayName)")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }

                GameVersionBindingRow(version: .retail)
                GameVersionBindingRow(version: .forever)

                if let conflict = model.locator.conflictError {
                    Label {
                        Text(conflict)
                            .font(.caption)
                            .foregroundStyle(.red)
                            .fixedSize(horizontal: false, vertical: true)
                    } icon: {
                        Image(systemName: "exclamationmark.triangle.fill")
                            .foregroundStyle(.red)
                    }
                }
            } header: {
                Text("游戏客户端")
            } footer: {
                Text("前台游戏窗口自动决定运行版本；「编辑目标版本」只控制配置、宏与模块页的编辑对象。")
            }

            // MARK: 2. 输入与运行
            Section {
                LabeledContent {
                    Button {
                        if model.isRecordingKey { model.cancelRecordingToggleKey() } else { model.beginRecordingToggleKey() }
                    } label: {
                        Text(model.isRecordingKey
                             ? (model.recordingHint ?? String(localized: "请按任意键…"))
                             : (model.recordingHint ?? model.settings.toggleKey))
                            .font(.body.monospaced())
                            .frame(minWidth: 112)
                    }
                    .tint(model.isRecordingKey ? .orange : nil)
                } label: {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("触发键")
                        Text("点击后按下键盘键或鼠标侧键（Esc 取消，不支持 Option / Command）")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }

                LabeledContent {
                    FixedPopUpPicker(
                        options: SendMode.allCases.map { PopUpOption($0, String(localized: $0.localizedName)) },
                        selection: $model.settings.sendMode
                    )
                    .frame(width: 200)
                    .onChange(of: model.settings.sendMode) { _, _ in
                        model.restartRuntime(reason: String(localized: "发送模式已变更"))
                    }
                } label: {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("发送模式")
                        Text(sendModeDescription(model.settings.sendMode))
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }

                LabeledContent("按键注入方式") {
                    FixedPopUpPicker(
                        options: KeyInjectionMode.allCases.map { PopUpOption($0, String(localized: $0.localizedName)) },
                        selection: $model.settings.keyInjectionMode
                    )
                    .frame(width: 200)
                }

                Toggle(isOn: $model.settings.autoStartRuntime) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("启动时自动开始运行")
                        Text("打开 Shigure 完成配置初始化后自动启动运行会话")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }

                DisclosureGroup(isExpanded: $showAdvancedTiming) {
                    LabeledContent("画面扫描间隔") {
                        Stepper(value: $model.settings.scanMs, in: 16...500, step: 10) {
                            Text("\(model.settings.scanMs) ms")
                                .monospacedDigit()
                                .frame(width: 60, alignment: .trailing)
                        }
                    }
                    LabeledContent("逻辑求值间隔") {
                        Stepper(value: $model.settings.logicMs, in: 20...2000, step: 10) {
                            Text("\(model.settings.logicMs) ms")
                                .monospacedDigit()
                                .frame(width: 60, alignment: .trailing)
                        }
                    }
                    LabeledContent("界面渲染间隔") {
                        Stepper(value: $model.settings.renderMs, in: 100...2000, step: 50) {
                            Text("\(model.settings.renderMs) ms")
                                .monospacedDigit()
                                .frame(width: 60, alignment: .trailing)
                        }
                    }
                    LabeledContent {
                        HStack(spacing: 8) {
                            TextField("热键", text: $testHotkey)
                                .textFieldStyle(.roundedBorder)
                                .font(.body.monospaced())
                                .frame(width: 150)
                            Button("发送") { testResult = model.testSend(hotkey: testHotkey) }
                        }
                    } label: {
                        VStack(alignment: .leading, spacing: 2) {
                            Text("测试按键发送")
                            if let testResult {
                                Text(testResult)
                                    .font(.caption)
                                    .foregroundStyle(.secondary)
                            }
                        }
                    }
                } label: {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("高级间隔与按键测试")
                        Text("扫描 \(model.settings.scanMs) ms · 逻辑 \(model.settings.logicMs) ms · 渲染 \(model.settings.renderMs) ms")
                            .font(.caption.monospacedDigit())
                            .foregroundStyle(.secondary)
                    }
                }
            } header: {
                Text("输入与运行")
            }

            // MARK: 3. 插件同步（Yonaguni）
            Section {
                LabeledContent {
                    HStack(spacing: 8) {
                        if model.isUpdatingConfig { ProgressView().controlSize(.small) }
                        Button(String(localized: model.isUpdatingConfig ? "更新中…" : "更新 \(model.editingVersion.displayName)")) {
                            model.updateConfigFromProject(version: model.editingVersion, showFeedback: true)
                        }
                        .disabled(model.isUpdatingConfig)
                    }
                } label: {
                    HStack(spacing: 10) {
                        SettingsRowIcon(systemName: "arrow.triangle.2.circlepath", color: .blue)
                        VStack(alignment: .leading, spacing: 2) {
                            Text("从 Yonaguni 更新配置并部署")
                            Text(model.configStatus)
                                .font(.caption)
                                .foregroundStyle(model.configStatusIsError ? .orange : .secondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                }

                LabeledContent("运行中进程") {
                    if let target = model.gameTarget {
                        StatusPill(
                            String(localized: "\(model.runningVersion.displayName) · pid \(target.pid) · \(Int(target.bounds.width))×\(Int(target.bounds.height))"),
                            tone: .success,
                            showDot: true
                        )
                    } else {
                        Text("未检测到运行中的游戏")
                            .foregroundStyle(.secondary)
                    }
                }

                GameIdentifiersEditor()
            } header: {
                Text("插件同步（Yonaguni）")
            } footer: {
                Text("默认匹配 com.blizzard.worldofwarcraft；如需支持测试服，可在游戏标识中以逗号追加。")
            }

            // MARK: 4. 模块与默认规则
            Section {
                ModuleSelectionCard()
                LabeledContent {
                    HStack(spacing: 10) {
                        Link("shigure.club", destination: ReferenceData.moduleSiteURL)
                        Button("在访达中打开…") {
                            model.openModuleDirectory(for: model.editingVersion)
                        }
                    }
                } label: {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("模块目录与获取")
                        Text(model.paths.moduleDirectory(for: model.editingVersion).path)
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .lineLimit(1)
                            .truncationMode(.middle)
                            .help(model.paths.moduleDirectory(for: model.editingVersion).path)
                    }
                }
            } header: {
                Text("模块（\(model.editingVersion.displayName)）")
            }

            DefaultModuleSection()

            // MARK: 5. 图标数据包
            Section {
                IconPackCard()
            } header: {
                Text("资源")
            }

            // MARK: 6. 隐私与系统权限（对齐 macOS 隐私与安全性视觉）
            Section {
                PermissionRow(
                    symbol: "rectangle.dashed.badge.record",
                    color: .purple,
                    title: "屏幕录制",
                    granted: model.hasScreenRecording,
                    detail: "读取游戏窗口顶部像素状态"
                ) {
                    Permissions.requestScreenRecording()
                    Permissions.openSystemSettings(.screenRecording)
                }
                PermissionRow(
                    symbol: "accessibility",
                    color: .blue,
                    title: "辅助功能",
                    granted: model.hasAccessibility,
                    detail: "向游戏进程发送技能按键"
                ) {
                    Permissions.requestAccessibility()
                    Permissions.openSystemSettings(.accessibility)
                }
                PermissionRow(
                    symbol: "keyboard",
                    color: .gray,
                    title: "输入监控（可选）",
                    granted: model.hasInputMonitoring,
                    detail: "捕获短促的触发键点击"
                ) {
                    Permissions.requestInputMonitoring()
                    Permissions.openSystemSettings(.inputMonitoring)
                }
                LabeledContent {
                    Button("打开设置") {
                        Permissions.openSystemSettings(.systemAudio)
                    }
                    .controlSize(.small)
                } label: {
                    HStack(spacing: 10) {
                        Image(systemName: "waveform")
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundStyle(.white)
                            .frame(width: 26, height: 26)
                            .background(Color.teal, in: RoundedRectangle(cornerRadius: 6, style: .continuous))
                        VStack(alignment: .leading, spacing: 1) {
                            Text("系统音频录制（按需）")
                            Text("仅监听魔兽世界进程音量峰值（音量识别）；首次使用时由系统自动弹窗授权")
                                .font(.caption)
                                .foregroundStyle(.secondary)
                        }
                    }
                }
            } header: {
                HStack {
                    Text("系统权限")
                    Spacer()
                    Button("重新检查") { model.refreshPermissions() }
                        .buttonStyle(.link)
                        .font(.caption)
                }
            }
        }
        .formStyle(.grouped)
        .contentMargins(.horizontal, horizontalInset, for: .scrollContent)
        }
    }

    private func sendModeDescription(_ mode: SendMode) -> LocalizedStringResource {
        switch mode {
        case .switch: return "按一次触发键切换开启 / 关闭状态"
        case .click: return "每次按下触发键执行一轮动作"
        case .hold: return "按住触发键期间持续运行，松开即停"
        }
    }
}

// MARK: - 客户端绑定行

struct GameVersionBindingRow: View {
    @Environment(AppModel.self) private var model
    let version: GameVersion

    private var boundPath: String {
        version.isForever ? (model.settings.foreverGameAppPath ?? "") : (model.settings.retailGameAppPath ?? "")
    }

    private var addOnsDir: URL? { model.addOnsDirectory(for: version) }

    var body: some View {
        let installed = model.locator.installedGameApps()
        LabeledContent {
            HStack(spacing: 6) {
                FixedPopUpPicker(
                    options: [PopUpOption("", String(localized: "自动检测（\(version.isForever ? "_classic_era_" : "_retail_")）"))]
                        + installed.map { PopUpOption($0.path, $0.deletingLastPathComponent().lastPathComponent + " · " + $0.lastPathComponent) }
                        + (!boundPath.isEmpty && !installed.contains(where: { $0.path == boundPath }) ? [PopUpOption(boundPath, URL(fileURLWithPath: boundPath).deletingLastPathComponent().lastPathComponent + " · " + URL(fileURLWithPath: boundPath).lastPathComponent)] : []),
                    selection: Binding(
                        get: { boundPath },
                        set: { newVal in setBoundPath(newVal.isEmpty ? nil : newVal) }
                    )
                )
                .frame(width: 210)
                Button("选择…") { chooseApp() }
                if !boundPath.isEmpty {
                    Button { setBoundPath(nil) } label: {
                        Image(systemName: "xmark.circle.fill")
                            .foregroundStyle(.secondary)
                    }
                    .buttonStyle(.borderless)
                    .help("恢复自动检测")
                }
                if let dir = addOnsDir {
                    Button { model.revealInFinder(dir) } label: {
                        Image(systemName: "folder")
                    }
                    .help("在访达中打开 AddOns 目录")
                }
            }
        } label: {
            HStack(spacing: 10) {
                SettingsRowIcon(
                    systemName: version.isForever ? "clock.arrow.circlepath" : "sparkles",
                    color: version.isForever ? .orange : .accentColor
                )
                VStack(alignment: .leading, spacing: 2) {
                    Text(version.isForever ? "无限服客户端" : "正式服客户端")
                    if let dir = addOnsDir {
                        Text(dir.path)
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .lineLimit(1)
                            .truncationMode(.middle)
                            .help(dir.path)
                    } else {
                        Text("未找到对应的 Interface/AddOns 目录")
                            .font(.caption)
                            .foregroundStyle(.tertiary)
                    }
                }
            }
        }
    }

    private func setBoundPath(_ path: String?) {
        if version.isForever {
            model.settings.foreverGameAppPath = path
        } else {
            model.settings.retailGameAppPath = path
        }
        model.refreshGameTarget()
    }

    private func chooseApp() {
        let panel = NSOpenPanel()
        panel.title = String(localized: "选择 \(version.displayName) 的 World of Warcraft.app")
        panel.allowedContentTypes = [.applicationBundle]
        panel.canChooseDirectories = false
        panel.canChooseFiles = true
        panel.allowsMultipleSelection = false
        if panel.runModal() == .OK, let url = panel.url {
            setBoundPath(url.path)
        }
    }
}

// MARK: - 权限行

struct PermissionRow: View {
    let symbol: String
    let color: Color
    let title: LocalizedStringResource
    let granted: Bool
    let detail: LocalizedStringResource
    let action: () -> Void

    var body: some View {
        LabeledContent {
            if granted {
                HStack(spacing: 5) {
                    Image(systemName: "checkmark.circle.fill")
                        .foregroundStyle(.green)
                    Text("已授予")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                }
            } else {
                Button("前往系统设置…", action: action)
            }
        } label: {
            HStack(spacing: 10) {
                SettingsRowIcon(systemName: symbol, color: color)
                VStack(alignment: .leading, spacing: 2) {
                    Text(title)
                    Text(detail)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }
        }
    }
}

// MARK: - 游戏标识编辑

struct GameIdentifiersEditor: View {
    @Environment(AppModel.self) private var model
    @State private var text = ""

    var body: some View {
        LabeledContent("游戏进程标识") {
            TextField("com.blizzard.worldofwarcraft", text: $text, onCommit: commit)
                .textFieldStyle(.roundedBorder)
                .frame(width: 260)
                .onAppear { text = model.settings.gameBundleIdentifiers.joined(separator: ", ") }
        }
    }

    private func commit() {
        let ids = text.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        model.settings.gameBundleIdentifiers = ids.isEmpty ? ["com.blizzard.worldofwarcraft"] : ids
        model.refreshGameTarget()
    }
}

// MARK: - 当前模块选择

struct ModuleSelectionCard: View {
    @Environment(AppModel.self) private var model
    @State private var cachedOptions: [PopUpOption<String>] = []
    @State private var lastKey = ""

    var body: some View {
        let ver = model.editingVersion
        let matches = model.liveModuleMatches(for: ver)
        let selectedId = model.settings.selectedModuleId(for: ver)
        let selectedVisible = selectedId == nil || matches.contains { $0.id == selectedId }

        LabeledContent {
            HStack(spacing: 8) {
                FixedPopUpPicker(
                    options: [PopUpOption("", String(localized: "自动选择（最匹配）"))] + cachedOptions,
                    selection: Binding(
                        get: { selectedVisible ? (selectedId ?? "") : "" },
                        set: { model.selectModule($0.isEmpty ? nil : $0, for: ver) }
                    )
                )
                .frame(width: 220)
                Button {
                    model.reloadModules(version: ver)
                } label: {
                    Image(systemName: "arrow.clockwise")
                }
                .help("刷新模块列表")
            }
        } label: {
            VStack(alignment: .leading, spacing: 2) {
                Text("当前生效模块")
                Text(model.moduleFilterCaption(for: ver) + " · " + String(localized: "可选 \(matches.count) 个") + (selectedVisible ? "" : String(localized: "（已选不匹配）")))
                    .font(.caption)
                    .foregroundStyle(selectedVisible ? AnyShapeStyle(.secondary) : AnyShapeStyle(.orange))
            }
        }
        .task(id: "\(ver.rawValue):\(matches.map(\.id).joined(separator: ","))") {
            let key = "\(ver.rawValue):\(matches.map(\.id).joined(separator: ","))"
            guard key != lastKey else { return }
            lastKey = key
            cachedOptions = matches.map { PopUpOption($0.id, moduleLabel($0, isForever: ver.isForever)) }
        }
    }

    func moduleLabel(_ module: ModuleDefinition, isForever: Bool) -> String {
        let m = module.match
        let cls = m.classId.map { ClassNames.className($0) ?? String(localized: "职业\($0)") } ?? "*"
        if isForever {
            return "\(module.name)  ·  \(cls)/\(m.partyType ?? "*")"
        }
        let spec = m.specId.flatMap { s in m.classId.map { ClassNames.specName(classId: $0, specId: s) ?? String(localized: "专精\(s)") } } ?? "*"
        return "\(module.name)  ·  \(cls)/\(spec)/\(m.partyType ?? "*")/\(m.heroTalent.map(String.init) ?? "*")"
    }
}

// MARK: - 默认模块独立分组（对齐 macOS 规则列表样式）

struct DefaultModuleSection: View {
    @Environment(AppModel.self) private var model
    @State private var classId: Int?
    @State private var specId: Int?
    @State private var heroTalent: Int?
    @State private var partyType: String?
    @State private var moduleId = ""
    @State private var cachedFilteredModules: [ModuleDefinition] = []
    @State private var cachedModuleOptions: [PopUpOption<String>] = []

    private var ver: GameVersion { model.editingVersion }
    private var defaults: [DefaultModuleSelection] { model.settings.defaultModules(for: ver) }

    var body: some View {
        Section {
            VStack(alignment: .leading, spacing: 10) {
                Grid(alignment: .leading, horizontalSpacing: 12, verticalSpacing: 8) {
                    GridRow {
                        pickerCell("职业", options: classOptions, selection: $classId)
                            .onChange(of: classId) { _, _ in specId = nil; heroTalent = nil; updateFilteredModules() }
                        if !ver.isForever {
                            pickerCell("专精", options: specOptions, selection: $specId)
                                .onChange(of: specId) { _, _ in heroTalent = nil; updateFilteredModules() }
                        } else {
                            pickerCell("队伍", options: partyTypeOptions, selection: $partyType)
                                .onChange(of: partyType) { _, _ in updateFilteredModules() }
                        }
                    }
                    if !ver.isForever {
                        GridRow {
                            pickerCell("英雄天赋", options: heroTalentOptions, selection: $heroTalent)
                                .onChange(of: heroTalent) { _, _ in updateFilteredModules() }
                            pickerCell("队伍", options: partyTypeOptions, selection: $partyType)
                                .onChange(of: partyType) { _, _ in updateFilteredModules() }
                        }
                    }
                }

                HStack(spacing: 8) {
                    FixedPopUpPicker(
                        options: cachedModuleOptions.isEmpty
                            ? [PopUpOption("", String(localized: "暂无符合筛选的模块"))]
                            : cachedModuleOptions,
                        selection: $moduleId
                    )
                    .frame(minWidth: 180, maxWidth: .infinity)
                    Button("设为默认") {
                        model.setDefaultModule(
                            DefaultModuleSelection(classId: classId, specId: ver.isForever ? nil : specId, partyType: partyType, heroTalent: ver.isForever ? nil : heroTalent, moduleId: moduleId),
                            for: ver
                        )
                    }
                    .disabled(moduleId.isEmpty)
                }
            }
            .padding(.vertical, 2)

            ForEach(Array(defaults.enumerated()), id: \.offset) { _, selection in
                LabeledContent {
                    Button(role: .destructive) {
                        model.removeDefaultModule(selection, for: ver)
                    } label: {
                        Image(systemName: "minus.circle.fill")
                            .foregroundStyle(.secondary)
                    }
                    .buttonStyle(.borderless)
                    .help("移除此默认设置")
                } label: {
                    VStack(alignment: .leading, spacing: 1) {
                        Text(moduleName(for: selection))
                        Text(filterSummary(for: selection))
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }
            }
        } header: {
            Text("默认模块偏好")
        } footer: {
            Text("自动选择模块遇到多项匹配时，将优先使用此处为对应环境指定的默认模块。")
        }
        .onAppear { updateFilteredModules() }
        .onChange(of: ver) { _, _ in
            classId = nil; specId = nil; heroTalent = nil
            updateFilteredModules()
        }
        .onChange(of: model.moduleReloadVersion) { _, _ in updateFilteredModules() }
    }

    private func pickerCell<Tag: Hashable>(_ label: LocalizedStringKey, options: [PopUpOption<Tag>], selection: Binding<Tag>) -> some View {
        HStack(spacing: 6) {
            Text(label)
                .font(.callout)
                .foregroundStyle(.secondary)
                .frame(width: 56, alignment: .trailing)
            FixedPopUpPicker(options: options, selection: selection)
                .frame(minWidth: 110, maxWidth: .infinity)
        }
    }

    private var classOptions: [PopUpOption<Int?>] {
        [PopUpOption(Int?.none, String(localized: "任意"))] + ClassNames.allClasses(isForever: ver.isForever).map { PopUpOption(Int?.some($0.id), $0.name) }
    }

    private var specOptions: [PopUpOption<Int?>] {
        var options = [PopUpOption(Int?.none, String(localized: "任意"))]
        if let classId { options += ClassNames.specs(of: classId, isForever: ver.isForever).map { PopUpOption(Int?.some($0.id), $0.name) } }
        return options
    }

    private var heroTalentOptions: [PopUpOption<Int?>] {
        var options = [PopUpOption(Int?.none, String(localized: "任意"))]
        if let classId, let specId { options += ClassNames.heroTalents(classId: classId, specId: specId).map { PopUpOption(Int?.some($0.id), $0.name) } }
        return options
    }

    private var partyTypeOptions: [PopUpOption<String?>] {
        [PopUpOption(String?.none, String(localized: "任意")),
         PopUpOption(String?.some("0"), String(localized: "单人")),
         PopUpOption(String?.some("1-40"), String(localized: "团队")),
         PopUpOption(String?.some("46"), String(localized: "队伍"))]
    }

    private func updateFilteredModules() {
        let store = model.moduleStore(for: ver)
        cachedFilteredModules = store.getModules().filter { module in
            let m = module.match
            if let classId, let mc = m.classId, mc != classId { return false }
            if !ver.isForever, let specId, let ms = m.specId, ms != specId { return false }
            if !ver.isForever, let heroTalent, let mh = m.heroTalent, mh != heroTalent { return false }
            if let partyType, let mp = ModuleMatch.normalizePartyType(m.partyType), mp != partyType { return false }
            return true
        }
        cachedModuleOptions = cachedFilteredModules.map {
            PopUpOption($0.id, $0.name + (isCurrentDefault($0) ? String(localized: "（当前默认）") : ""))
        }
        if !cachedFilteredModules.map(\.id).contains(moduleId) {
            moduleId = cachedFilteredModules.first?.id ?? ""
        }
    }

    private func isCurrentDefault(_ module: ModuleDefinition) -> Bool {
        defaults.contains {
            $0.hasSameFilter(classId: classId, specId: ver.isForever ? nil : specId, partyType: partyType, heroTalent: ver.isForever ? nil : heroTalent)
                && $0.moduleId == module.id
        }
    }

    private func moduleName(for s: DefaultModuleSelection) -> String {
        model.moduleStore(for: ver).getModulesForDisplay().first { $0.id == s.moduleId }?.name ?? s.moduleId
    }

    private func filterSummary(for s: DefaultModuleSelection) -> String {
        let cls = s.classId.map { ClassNames.className($0) ?? String(localized: "职业\($0)") } ?? String(localized: "任意")
        let party: String
        switch ModuleMatch.normalizePartyType(s.partyType) {
        case "0": party = String(localized: "单人")
        case "1-40": party = String(localized: "团队")
        case "46": party = String(localized: "队伍")
        case nil: party = String(localized: "任意")
        case let other?: party = other
        }
        if ver.isForever {
            return "\(cls) · \(party)"
        }
        let spec = s.specId.flatMap { sid in s.classId.map { ClassNames.specName(classId: $0, specId: sid) ?? String(localized: "专精\(sid)") } } ?? String(localized: "任意")
        let hero = s.heroTalent.flatMap { h in s.classId.flatMap { c in s.specId.map { ClassNames.heroTalentName(classId: c, specId: $0, talentId: h) ?? "\(h)" } } } ?? String(localized: "任意")
        return "\(cls) · \(spec) · \(hero) · \(party)"
    }
}
