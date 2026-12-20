import SwiftUI
import ShigureCore

struct ModuleEditorPage: View {
    @Environment(AppModel.self) private var model
    @State private var lastModuleVersion: Int = 0
    @State private var lastCatalogVersion: Int = 0

    var body: some View {
        let store = model.moduleEditor(for: model.editingVersion)
        ModuleEditorContent(store: store)
            .id(model.editingVersion)
            .task(id: model.editingVersion) {
                store.synchronize()
                lastModuleVersion = model.moduleReloadVersion
                lastCatalogVersion = model.catalogVersion
            }
            .onChange(of: model.moduleReloadVersion) { _, newValue in
                guard newValue != lastModuleVersion else { return }
                lastModuleVersion = newValue
                store.synchronize()
            }
            .onChange(of: model.catalogVersion) { _, newValue in
                guard newValue != lastCatalogVersion else { return }
                lastCatalogVersion = newValue
                store.synchronize()
            }
    }
}

struct ModuleEditorContent: View {
    @Environment(AppModel.self) private var model
    @Bindable var store: ModuleEditorStore
    @State private var cachedMatchTexts: [String: String] = [:]

    var body: some View {
        HSplitView {
            moduleList
                .frame(minWidth: Layout.moduleListMin, idealWidth: Layout.moduleListIdeal, maxWidth: Layout.moduleListMax)
            VStack(spacing: 0) {
                if store.hasSelection {
                    header
                    if !store.saveBlockers.isEmpty {
                        HStack(spacing: 8) {
                            Image(systemName: "exclamationmark.octagon.fill").foregroundStyle(.red)
                            Text(store.saveBlockers.joined(separator: "；"))
                                .font(.caption).foregroundStyle(.red).lineLimit(2)
                            Spacer()
                        }
                        .padding(.horizontal, 12).padding(.vertical, 6)
                        .background(Color.red.opacity(0.08))
                    }
                    Divider()
                    Picker("", selection: $store.selectedTab) {
                        Text("逻辑").tag(0)
                        Text("列表").tag(1)
                        Text("初次调整").tag(2)
                        Text("动态数值").tag(3)
                        Text("公式").tag(4)
                        Text("自定义").tag(5)
                        Text("最终调整").tag(6)
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .padding(.horizontal, 12)
                    .padding(.vertical, 8)
                    switch store.selectedTab {
                    case 0: RulesTab(store: store)
                    case 1: NumberArraysTab(store: store)
                    case 2: ValueAdjustmentsTab(store: store, mode: .pre)
                    case 3: UnitsTab(store: store)
                    case 4: ValueAdjustmentsTab(store: store, mode: .formula)
                    case 5: ValueAdjustmentsTab(store: store, mode: .custom)
                    default: ValueAdjustmentsTab(store: store, mode: .post)
                    }
                } else {
                    ContentUnavailableView("请在左侧选择模块", systemImage: "square.stack.3d.up", description: Text("或点击「新建」创建一个 \(store.version.displayName) 模块"))
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                }
                Divider()
                footer
            }
            .frame(minWidth: Layout.moduleEditorMin)
        }
        .alert("模块操作失败", isPresented: Binding(get: { store.errorMessage != nil }, set: { if !$0 { store.errorMessage = nil } })) {
            Button("好") { store.errorMessage = nil }
        } message: { Text(store.errorMessage ?? "") }
        .alert("提示", isPresented: Binding(get: { store.infoMessage != nil }, set: { if !$0 { store.infoMessage = nil } })) {
            Button("好") { store.infoMessage = nil }
        } message: { Text(store.infoMessage ?? "") }
        .confirmationDialog("删除模块「\(store.pendingDeleteName ?? "")」？", isPresented: Binding(get: { store.pendingDeleteName != nil }, set: { if !$0 { store.pendingDeleteName = nil } }), titleVisibility: .visible) {
            Button("删除", role: .destructive) { store.confirmDelete() }
            Button("取消", role: .cancel) { store.pendingDeleteName = nil }
        } message: { Text("模块文件将从模块目录中删除，此操作不可撤销。") }
        .task(id: store.modules.map(\.id)) {
            var newCache: [String: String] = [:]
            for module in store.modules {
                newCache[module.id] = matchText(module)
            }
            cachedMatchTexts = newCache
        }
    }

    private var moduleList: some View {
        VStack(spacing: 0) {
            HStack(spacing: 6) {
                VersionBadge(version: store.version)
                Spacer()
                StatusPill(String(localized: "\(store.modules.count) 个模块"), tone: .neutral)
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 8)
            .background(.bar)
            Divider()
            List(selection: Binding(get: { store.selectedId }, set: { if let id = $0 { store.select(id) } })) {
                ForEach(store.modules) { module in
                    ModuleListRow(module: module, store: store, matchText: cachedMatchTexts[module.id] ?? "")
                }
            }
            .listStyle(.inset)
            Divider()
            HStack(spacing: 8) {
                Button { model.reloadModules(version: store.version) } label: { Label("刷新", systemImage: "arrow.clockwise") }
                    .controlSize(.small)
                    .help("重新加载模块目录并导入依赖（⌘R）")
                Spacer()
                Link(destination: ReferenceData.moduleSiteURL) { Label("获取模块", systemImage: "arrow.up.right.square") }
                    .font(.caption)
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 8)
            .background(.bar)
        }
    }

    private func matchText(_ module: ModuleDefinition) -> String {
        let m = module.match
        let cls = m.classId.map { ClassNames.className($0).map(localizedReferenceText) ?? String(localized: "职业\($0)") } ?? "*"
        if store.isForever {
            return "\(cls) / \(m.partyType ?? "*")"
        }
        let spec = m.specId.flatMap { s in m.classId.map { ClassNames.specName(classId: $0, specId: s).map(localizedReferenceText) ?? String(localized: "专精\(s)") } } ?? "*"
        return "\(cls) / \(spec) / \(m.partyType ?? "*") / \(m.heroTalent.map(String.init) ?? "*")"
    }

    private var header: some View {
        VStack(alignment: .leading, spacing: 8) {
            // 第一行：名称、作者、推荐天赋、版本状态
            HStack(spacing: 8) {
                TextField("模块名称", text: $store.draft.name)
                    .textFieldStyle(.roundedBorder)
                    .frame(minWidth: 120, maxWidth: 190)
                TextField("作者", text: $store.draft.author)
                    .textFieldStyle(.roundedBorder)
                    .frame(minWidth: 72, maxWidth: 120)
                TextField("推荐天赋（仅说明，不参与匹配）", text: $store.draft.recommendedTalent)
                    .textFieldStyle(.roundedBorder)
                    .frame(minWidth: 120, maxWidth: .infinity)
                StatusPill(
                    String(localized: "v\(store.draft.version.isEmpty ? String(localized: "未知") : store.draft.version)"),
                    tone: store.draft.hasCompatibleVersion ? .neutral : .danger
                )
                .help(store.draft.hasCompatibleVersion
                      ? (store.draft.fileURL?.lastPathComponent ?? String(localized: "尚未保存"))
                      : String(localized: "模块版本与当前版本 \(AppInfo.version) 不一致，不参与选择和运行；保存后升级"))
            }

            // 第二行：匹配条件（使用 FixedPopUpPicker 防止下拉按最长项撑爆最小宽度）
            HStack(spacing: 10) {
                matchPopUp("职业", options: classOptions, selection: Binding(get: { store.draft.match.classId }, set: { store.setClass($0) }))
                if !store.isForever {
                    matchPopUp("专精", options: specOptions, selection: Binding(get: { store.draft.match.specId }, set: { store.setSpec($0) }))
                    matchPopUp("英雄天赋", options: heroTalentOptions, selection: $store.draft.match.heroTalent)
                }
                matchPopUp("队伍", options: partyTypeOptions, selection: Binding(
                    get: { ModuleMatch.normalizePartyType(store.draft.match.partyType) ?? "" },
                    set: { store.draft.match.partyType = $0.isEmpty ? nil : $0 }
                ))
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
        .background(Color(nsColor: .controlBackgroundColor).opacity(0.45))
    }

    private func matchPopUp<Tag: Hashable>(_ title: LocalizedStringResource, options: [PopUpOption<Tag>], selection: Binding<Tag>) -> some View {
        HStack(spacing: 5) {
            Text(title)
                .font(.caption)
                .foregroundStyle(.secondary)
                .fixedSize()
            FixedPopUpPicker(options: options, selection: selection)
                .frame(minWidth: 72, maxWidth: .infinity)
        }
    }

    private var classOptions: [PopUpOption<Int?>] {
        [PopUpOption(Int?.none, String(localized: "任意 (*)"))]
            + ClassNames.allClasses(isForever: store.isForever).map { PopUpOption(Int?.some($0.id), "\($0.name) (\($0.id))") }
    }

    private var specOptions: [PopUpOption<Int?>] {
        var opts = [PopUpOption(Int?.none, String(localized: "任意 (*)"))]
        if let classId = store.draft.match.classId {
            opts += ClassNames.specs(of: classId).map { PopUpOption(Int?.some($0.id), "\($0.name) (\($0.id))") }
        }
        return opts
    }

    private var heroTalentOptions: [PopUpOption<Int?>] {
        var opts = [PopUpOption(Int?.none, String(localized: "任意 (*)"))]
        if let classId = store.draft.match.classId, let specId = store.draft.match.specId {
            opts += ClassNames.heroTalents(classId: classId, specId: specId).map { PopUpOption(Int?.some($0.id), "\($0.name) (\($0.id))") }
        }
        return opts
    }

    private var partyTypeOptions: [PopUpOption<String>] {
        var opts = [
            PopUpOption("", String(localized: "任意 (*)")),
            PopUpOption("0", String(localized: "单人 (0)")),
            PopUpOption("1-40", String(localized: "团队 (1-40)")),
            PopUpOption("46", String(localized: "队伍 (46)"))
        ]
        if let custom = ModuleMatch.normalizePartyType(store.draft.match.partyType), !["0", "1-40", "46"].contains(custom) {
            opts.append(PopUpOption(custom, String(localized: "自定义 (\(custom))")))
        }
        return opts
    }

    private var footer: some View {
        HStack(spacing: 10) {
            Button { store.revealFile() } label: { Label("打开目录", systemImage: "folder") }
            if store.isDirty {
                StatusPill(String(localized: "未保存"), tone: .warning, showDot: true)
                Button("放弃修改") { store.discardChanges() }
            }
            if let filename = store.draft.fileURL?.lastPathComponent, store.hasSelection {
                Text(filename)
                    .font(.caption2.monospaced())
                    .foregroundStyle(.tertiary)
                    .lineLimit(1)
                    .truncationMode(.middle)
            }
            Spacer(minLength: 8)
            Button { store.newModule() } label: { Label("新建", systemImage: "plus") }
                .keyboardShortcut("n", modifiers: [.command])
            Button(role: .destructive) { store.requestDelete() } label: { Label("删除", systemImage: "trash") }
                .disabled(!store.hasSelection)
            Button { store.save() } label: { Label("保存", systemImage: "square.and.arrow.down") }
                .keyboardShortcut("s", modifiers: [.command])
                .disabled(!store.hasSelection)
                .buttonStyle(.borderedProminent)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 9)
        .background(.bar)
    }
}

struct ModuleListRow: View {
    @Environment(AppModel.self) private var model
    let module: ModuleDefinition
    @Bindable var store: ModuleEditorStore
    let matchText: String

    var body: some View {
        HStack(spacing: 8) {
            ModuleIconView(classId: module.match.classId, specId: store.isForever ? nil : module.match.specId)
            VStack(alignment: .leading, spacing: 2) {
                Text(module.name).lineLimit(1)
                Text(matchText).font(.caption).foregroundStyle(.secondary).lineLimit(1)
            }
        }
        .foregroundStyle(store.hasImportIssue(module) ? Color.red : Color.primary)
        .help(store.hasImportIssue(module) ? (module.hasCompatibleVersion ? String(localized: "模块依赖导入存在问题，详情见日志") : String(localized: "模块版本 \(module.version.isEmpty ? String(localized: "未知") : module.version) 与当前版本不一致，保存后升级")) : "")
        .tag(module.id)
    }
}

struct ModuleIconView: View {
    @Environment(AppModel.self) private var model
    let classId: Int?
    let specId: Int?

    var body: some View {
        let image: NSImage? = {
            if let classId, let specId, let img = model.iconCatalog.specImage(classId: classId, specId: specId) { return img }
            if let classId { return model.iconCatalog.classImage(classId) }
            return nil
        }()
        Group {
            if let image {
                Image(nsImage: image).resizable().aspectRatio(contentMode: .fill)
            } else {
                Image(systemName: "asterisk.circle").resizable().foregroundStyle(.secondary)
            }
        }
        .frame(width: 28, height: 28)
        .clipShape(RoundedRectangle(cornerRadius: 6))
    }
}
