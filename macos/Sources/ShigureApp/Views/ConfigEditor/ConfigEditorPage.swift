import SwiftUI
import ShigureCore

/// 整合后的配置与宏页面（参考 Windows 版 ClassConfigEditorControl + ClassMacrosEditorControl）。
struct ConfigEditorPage: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        let configStore = model.configEditor()
        let macroStore = model.macroEditor()
        ConfigEditorContent(configStore: configStore, macroStore: macroStore)
            .onAppear {
                configStore.synchronizeVersionIfNeeded()
                macroStore.synchronizeVersionIfNeeded()
                if let classId = configStore.selectedClassId, macroStore.selectedClassId != classId {
                    macroStore.forceSelectClass(classId)
                }
            }
            .onChange(of: model.editingVersion) { _, _ in
                configStore.synchronizeVersionIfNeeded()
                macroStore.synchronizeVersionIfNeeded()
                if let classId = configStore.selectedClassId {
                    macroStore.forceSelectClass(classId)
                }
            }
    }
}

struct ConfigEditorContent: View {
    @Environment(AppModel.self) private var model
    @Bindable var configStore: ConfigEditorStore
    @Bindable var macroStore: MacroEditorStore

    @State private var selection: ConfigTreeNodeId = .state(ClassStateCatalog.categoryState)
    @State private var pendingClassSwitch: Int?

    private var showingMacros: Bool { selection.isMacro }

    var body: some View {
        VStack(spacing: 0) {
            ClassSpecStripBar(
                configStore: configStore,
                showingMacros: showingMacros,
                onSelectClass: handleSelectClass
            )
            Divider()

            HSplitView {
                ConfigTreeSidebar(
                    configStore: configStore,
                    macroStore: macroStore,
                    selection: $selection
                )
                .frame(minWidth: Layout.configTreeMin, idealWidth: Layout.configTreeIdeal, maxWidth: Layout.configTreeMax)

                VStack(spacing: 0) {
                    workspaceHeader
                    Divider()
                    workspaceBody
                    Divider()
                    workspaceFooter
                }
                .frame(minWidth: Layout.editorMin)
            }
        }
        .onChange(of: configStore.loadedVersion) { _, _ in
            // 无限服没有时间轴页，切换版本时自动回到默认状态页。
            if configStore.isForever && selection == .timeline {
                selection = .state(ClassStateCatalog.categoryState)
            }
            if case .state(let cat) = selection, !configStore.stateCategories.contains(cat) {
                selection = .state(ClassStateCatalog.categoryState)
            }
            if let classId = configStore.selectedClassId {
                macroStore.forceSelectClass(classId)
            }
        }
        .onChange(of: configStore.selectedClassId) { _, newClassId in
            if let newClassId, macroStore.selectedClassId != newClassId {
                macroStore.forceSelectClass(newClassId)
            }
        }
        // 配置与宏共用统一提示弹窗
        .alert("保存失败", isPresented: Binding(
            get: { configStore.errorMessage != nil || macroStore.errorMessage != nil },
            set: { if !$0 { configStore.errorMessage = nil; macroStore.errorMessage = nil } }
        )) {
            Button("好") { configStore.errorMessage = nil; macroStore.errorMessage = nil }
        } message: {
            Text(configStore.errorMessage ?? macroStore.errorMessage ?? "")
        }
        .alert("已保存", isPresented: Binding(
            get: { configStore.infoMessage != nil || macroStore.infoMessage != nil },
            set: { if !$0 { configStore.infoMessage = nil; macroStore.infoMessage = nil } }
        )) {
            Button("好") { configStore.infoMessage = nil; macroStore.infoMessage = nil }
        } message: {
            Text(configStore.infoMessage ?? macroStore.infoMessage ?? "")
        }
        .confirmationDialog(
            "当前职业存在未保存的修改，确定丢弃并切换职业吗？",
            isPresented: Binding(
                get: { pendingClassSwitch != nil },
                set: { if !$0 { pendingClassSwitch = nil } }
            ),
            titleVisibility: .visible
        ) {
            Button("丢弃并切换", role: .destructive) {
                if let target = pendingClassSwitch {
                    configStore.forceLoad(classId: target)
                    macroStore.forceSelectClass(target)
                }
                pendingClassSwitch = nil
            }
            Button("取消", role: .cancel) { pendingClassSwitch = nil }
        }
    }

    private func handleSelectClass(_ classId: Int) {
        guard classId != configStore.selectedClassId else { return }
        if configStore.isDirty || macroStore.isDirty {
            pendingClassSwitch = classId
        } else {
            configStore.forceLoad(classId: classId)
            macroStore.forceSelectClass(classId)
        }
    }

    // MARK: 工作区顶栏（面包屑 + 当前职业/专精 + 像素预算）

    private var workspaceHeader: some View {
        HStack(spacing: 10) {
            // 面包屑导航
            HStack(spacing: 5) {
                let parts = selection.breadcrumbParts
                ForEach(Array(parts.enumerated()), id: \.offset) { idx, part in
                    if idx > 0 {
                        Image(systemName: "chevron.right")
                            .font(.caption2.weight(.semibold))
                            .foregroundStyle(.tertiary)
                    }
                    Text(part)
                        .font(idx == parts.count - 1 ? .headline : .subheadline)
                        .foregroundStyle(idx == parts.count - 1 ? .primary : .secondary)
                        .lineLimit(1)
                }
            }

            if let contextLabel = activeClassSpecText {
                StatusPill(contextLabel, tone: showingMacros ? .accent : .neutral)
            }

            Spacer(minLength: 8)

            if !showingMacros, let budget = configStore.pixelBudget {
                PixelBudgetBadges(budget: budget)
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 9)
        .background(Color(nsColor: .controlBackgroundColor).opacity(0.6))
    }

    private var activeClassSpecText: String? {
        guard let cls = configStore.selectedClassName.map(localizedReferenceText) else { return nil }
        if showingMacros {
            return "\(cls) · \(String(localized: "职业宏"))"
        }
        if configStore.isForever {
            return cls
        }
        if let spec = configStore.selectedSpecName.map(localizedReferenceText) {
            return "\(cls) · \(spec)"
        }
        return cls
    }

    // MARK: 工作区正文

    @ViewBuilder
    private var workspaceBody: some View {
        if showingMacros {
            switch selection {
            case .macroDynamic:
                EmbeddedMacroWorkspace(store: macroStore, section: .dynamicMacros)
            case .macroSpecial:
                EmbeddedMacroWorkspace(store: macroStore, section: .specialMacros)
            default:
                EmbeddedMacroWorkspace(store: macroStore, section: .staticMacros)
            }
        } else if configStore.document == nil {
            ContentUnavailableView(
                "请选择职业",
                systemImage: "slider.horizontal.3",
                description: Text(configStore.status)
            )
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else if !configStore.isModern {
            ContentUnavailableView(
                "旧版稀疏索引格式",
                systemImage: "exclamationmark.triangle",
                description: Text("请先把该职业 Lua 迁移到现代结构后再编辑。")
            )
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            switch selection {
            case .state(let cat):
                StatesEditor(store: configStore, category: cat)
            case .aura(let idx):
                AurasEditor(store: configStore, bucketIndex: idx)
            case .spellCooldowns:
                SpellCooldownsEditor(store: configStore)
            case .itemCooldowns:
                ItemCooldownsEditor(store: configStore)
            case .equippedItems:
                EquippedItemsEditor(store: configStore)
            case .totems:
                TotemsEditor(store: configStore)
            case .stats:
                StatsEditor(store: configStore)
            case .talents:
                TalentsAndTraitsEditor(store: configStore)
            case .overrides:
                OverridesEditor(store: configStore)
            case .currentQueue:
                CurrentQueueEditor(store: configStore)
            case .usableSpells:
                UsableSpellsEditor(store: configStore)
            case .timeline:
                TimelineEditor(store: configStore)
            case .group:
                GroupEditor(store: configStore)
            case .nameplates:
                NameplatesEditor(store: configStore)
            case .spellsList:
                SpellsListEditor(store: configStore)
            case .itemsList:
                ItemsListEditor(store: configStore)
            case .macroStatic, .macroDynamic, .macroSpecial:
                EmptyView()
            }
        }
    }

    // MARK: 工作区底栏

    @ViewBuilder
    private var workspaceFooter: some View {
        if showingMacros {
            EditorFooterBar(
                statusText: macroStore.isDirty ? String(localized: "已修改（未保存）") : macroStore.status,
                isDirty: macroStore.isDirty,
                isSaving: macroStore.isSaving,
                canSave: macroStore.isDirty && !macroStore.slotOverflow && macroStore.document != nil,
                filePath: macroStore.fileURL.path,
                onDiscard: { macroStore.discard() },
                onReload: { macroStore.reload() },
                onSave: { macroStore.save() }
            )
        } else {
            EditorFooterBar(
                statusText: configStore.isDirty ? String(localized: "已修改（未保存）") : configStore.status,
                isDirty: configStore.isDirty,
                isSaving: configStore.isSaving,
                canSave: configStore.isDirty && configStore.isModern && configStore.document != nil,
                filePath: configStore.document?.fileURL.path,
                onDiscard: { configStore.discard() },
                onReload: { configStore.refreshClassList() },
                onSave: { configStore.save() }
            )
        }
    }
}

struct PixelBudgetBadges: View {
    let budget: PixelBudgetSummary

    var body: some View {
        HStack(spacing: 6) {
            StatusPill(
                String(localized: "主行 \(budget.mainRowUsed)/\(budget.mainRowMax)"),
                tone: budget.isMainOverflow ? .danger : .neutral
            )
            StatusPill(
                String(localized: "队伍行 \(budget.groupRowUsed)/\(budget.groupRowMax)"),
                tone: budget.isGroupOverflow ? .danger : .neutral
            )
        }
    }
}

struct SpellIconView: View {
    @Environment(AppModel.self) private var model
    var spellId: Int64? = nil
    var name: String? = nil
    var isItem: Bool = false

    var body: some View {
        let image: NSImage? = {
            if let id = spellId, id > 0, let img = model.iconCatalog.image(id: id, isItem: isItem) { return img }
            if let name, !name.isBlank, let img = model.iconCatalog.image(named: name) { return img }
            return nil
        }()
        Group {
            if let image {
                Image(nsImage: image)
                    .resizable()
                    .aspectRatio(contentMode: .fill)
                    .clipShape(RoundedRectangle(cornerRadius: 5, style: .continuous))
            } else {
                RoundedRectangle(cornerRadius: 5, style: .continuous)
                    .fill(Color.secondary.opacity(0.14))
                    .overlay(
                        Image(systemName: isItem ? "shippingbox" : "sparkle")
                            .font(.system(size: 10))
                            .foregroundStyle(.tertiary)
                    )
            }
        }
        .frame(width: 24, height: 24)
        .frame(width: 32)
    }
}
