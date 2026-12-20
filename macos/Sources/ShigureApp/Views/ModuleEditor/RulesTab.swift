import SwiftUI
import UniformTypeIdentifiers
import ShigureCore

/// 规则列表（支持主逻辑 + 次逻辑切换、紧凑/舒展视图、按键录制、调用/运行次逻辑、拖拽排序与 ⌘D 复制）。
struct RulesTab: View {
    @Environment(AppModel.self) private var model
    @Bindable var store: ModuleEditorStore
    @State private var conditionRuleId: String?
    @State private var commentRuleId: String?
    @State private var selection: String?
    @State private var renamingSubLogic: ModuleSubLogic?
    @State private var subLogicNameInput = ""
    @State private var addingSubLogic = false
    @State private var recordingRuleId: String?
    @FocusState private var rulesFocused: Bool
    @Environment(\.undoManager) private var undoManager

    static let columnSpacing: CGFloat = 8
    static let enabledWidth: CGFloat = 36
    static let actionsWidth: CGFloat = 88
    static let conditionMinWidth: CGFloat = 54
    static let spellWidth: CGFloat = 140
    static let unitWidth: CGFloat = 112
    static let macroWidth: CGFloat = 104

    var body: some View {
        VStack(spacing: 0) {
            aplBar
            Divider()
            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: RulesTab.columnSpacing) {
                    Text("启用").frame(width: RulesTab.enabledWidth)
                    Text("图标").frame(width: 32)
                    Text("技能 / 动作").frame(width: RulesTab.spellWidth, alignment: .leading)
                    Text("目标 / 按键 / 次逻辑").frame(width: RulesTab.unitWidth, alignment: .leading)
                    Text("宏条件").frame(width: RulesTab.macroWidth, alignment: .leading)
                    Text("条件（点击编辑）").frame(minWidth: RulesTab.conditionMinWidth, maxWidth: .infinity, alignment: .leading)
                    Text("操作").frame(width: RulesTab.actionsWidth, alignment: .trailing)
                }
            }
            Divider()
            ruleList
            Divider()
            HStack {
                Button { store.addRule() } label: { Label("添加规则", systemImage: "plus") }
                Button {
                    if let id = selection, let index = store.activeRules.firstIndex(where: { $0.id == id }) { store.duplicateRule(at: index) }
                } label: { Label("复制", systemImage: "doc.on.doc") }
                .keyboardShortcut("d", modifiers: [.command])
                .disabled(selection == nil)
                Button {
                    if let id = selection, let index = store.activeRules.firstIndex(where: { $0.id == id }) { store.moveRule(from: index, by: -1) }
                } label: { Image(systemName: "arrow.up") }
                .keyboardShortcut(.upArrow, modifiers: [.command, .option])
                .disabled(selection == nil)
                Button {
                    if let id = selection, let index = store.activeRules.firstIndex(where: { $0.id == id }) { store.moveRule(from: index, by: 1) }
                } label: { Image(systemName: "arrow.down") }
                .keyboardShortcut(.downArrow, modifiers: [.command, .option])
                .disabled(selection == nil)
                Spacer()
                Text("当前：\(store.activeLogicName)（\(store.activeRules.count) 条规则）；拖动行可排序").font(.caption).foregroundStyle(.secondary)
            }
            .padding(8)
        }
        .onChange(of: store.selectedId) { _, _ in selection = nil; cancelHotkeyRecording() }
        .onChange(of: store.activeSubLogicId) { _, _ in selection = nil; cancelHotkeyRecording() }
        .onAppear { store.undoManager = undoManager }
        .onChange(of: undoManager) { _, new in store.undoManager = new }
        .sheet(item: Binding(get: { conditionRuleId.map { RuleSheetTarget(id: $0) } }, set: { conditionRuleId = $0?.id })) { target in
            if let index = store.activeRules.firstIndex(where: { $0.id == target.id }) {
                let rule = store.activeRules[index]
                ConditionEditorSheet(
                    context: ConditionEditorContext(store: store, allowRuleSettings: true, currentRuleId: rule.id),
                    initial: ConditionEditorInitial(
                        condition: rule.condition,
                        delayMs: rule.delayMs,
                        logicDelayMs: rule.logicDelayMs,
                        hitDelayMs: rule.hitDelayMs,
                        matchDelayMs: rule.matchDelayMs,
                        continueLogic: rule.continueLogic
                    )
                ) { result in
                    var rules = store.activeRules
                    guard rules.indices.contains(index) else { return }
                    rules[index].condition = result.condition
                    rules[index].delayMs = result.delayMs
                    rules[index].logicDelayMs = result.logicDelayMs
                    rules[index].hitDelayMs = result.hitDelayMs
                    rules[index].matchDelayMs = result.matchDelayMs
                    rules[index].continueLogic = result.continueLogic
                    store.activeRules = rules
                    store.invalidateValidation()
                }
            }
        }
        .sheet(item: Binding(get: { commentRuleId.map { RuleSheetTarget(id: $0) } }, set: { commentRuleId = $0?.id })) { target in
            if let index = store.activeRules.firstIndex(where: { $0.id == target.id }) {
                TextEditorSheet(title: "编辑规则注释", text: store.activeRules[index].comment, confirmTitle: "保存") { text in
                    var rules = store.activeRules
                    guard rules.indices.contains(index) else { return }
                    rules[index].comment = text.trimmed()
                    store.activeRules = rules
                }
            }
        }
        .alert("新建次逻辑", isPresented: $addingSubLogic) {
            TextField("次逻辑名称", text: $subLogicNameInput)
            Button("取消", role: .cancel) { subLogicNameInput = "" }
            Button("创建") {
                store.addSubLogic(name: subLogicNameInput)
                subLogicNameInput = ""
            }
        }
        .alert("重命名次逻辑", isPresented: Binding(get: { renamingSubLogic != nil }, set: { if !$0 { renamingSubLogic = nil } })) {
            TextField("新名称", text: $subLogicNameInput)
            Button("取消", role: .cancel) { renamingSubLogic = nil }
            Button("保存") {
                if let target = renamingSubLogic {
                    store.renameSubLogic(id: target.id, to: subLogicNameInput)
                }
                renamingSubLogic = nil
            }
        }
    }

    private var aplBar: some View {
        HStack(spacing: 8) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 6) {
                    logicPill(title: String(localized: "主逻辑"), count: store.draft.rules.count, selected: store.activeSubLogicId == nil) {
                        store.activeSubLogicId = nil
                    }
                    ForEach(store.draft.subLogics) { sub in
                        logicPill(title: sub.name, count: sub.rules.count, selected: store.activeSubLogicId == sub.id) {
                            store.activeSubLogicId = sub.id
                        }
                        .contextMenu {
                            Button("重命名…") {
                                subLogicNameInput = sub.name
                                renamingSubLogic = sub
                            }
                            Button("删除次逻辑", role: .destructive) {
                                store.deleteSubLogic(id: sub.id)
                            }
                        }
                    }
                    Button {
                        subLogicNameInput = ""
                        addingSubLogic = true
                    } label: {
                        Label("新建次逻辑", systemImage: "plus")
                            .font(.caption)
                    }
                    .controlSize(.small)
                }
            }
            Spacer(minLength: 8)
            Toggle(isOn: $store.isCompactRules) {
                Text(store.isCompactRules ? "紧凑" : "舒展").font(.caption)
            }
            .toggleStyle(.button)
            .controlSize(.small)
        }
        .padding(.horizontal, 12).padding(.vertical, 6)
    }

    private func logicPill(title: String, count: Int, selected: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 4) {
                Text(title).font(.caption).fontWeight(selected ? .semibold : .regular)
                Text("\(count)").font(.caption2.monospacedDigit()).opacity(0.75)
            }
            .padding(.horizontal, 10).padding(.vertical, 4)
            .background(selected ? Color.accentColor : Color.secondary.opacity(0.12), in: Capsule())
            .foregroundStyle(selected ? .white : .primary)
        }
        .buttonStyle(.plain)
    }

    private var ruleList: some View {
        ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(spacing: 0, pinnedViews: []) {
                    ForEach(Array(store.activeRules.enumerated()), id: \.element.id) { index, rule in
                        listRow(index: index, rule: rule)
                        Divider()
                    }
                }
            }
            .focusable()
            .focusEffectDisabled()
            .focused($rulesFocused)
            .onKeyPress(keys: [.upArrow]) { press in
                guard press.modifiers.isEmpty else { return .ignored }
                moveSelection(by: -1)
                return .handled
            }
            .onKeyPress(keys: [.downArrow]) { press in
                guard press.modifiers.isEmpty else { return .ignored }
                moveSelection(by: 1)
                return .handled
            }
            .onChange(of: selection) { _, id in
                if let id {
                    withAnimation(.easeInOut(duration: 0.2)) {
                        proxy.scrollTo(id, anchor: .center)
                    }
                }
            }
        }
    }

    private func listRow(index: Int, rule: ModuleRule) -> some View {
        let isSelected = selection == rule.id
        return RuleRow(
            store: store,
            index: index,
            rule: rule,
            isCompact: store.isCompactRules,
            isRecordingHotkey: recordingRuleId == rule.id,
            onToggleRecordHotkey: { toggleHotkeyRecording(ruleId: rule.id, index: index) },
            onEditCondition: { conditionRuleId = rule.id },
            onEditComment: { commentRuleId = rule.id },
            onSelect: { selection = $0 }
        )
        .padding(.horizontal, 16)
        .padding(.vertical, store.isCompactRules ? 4 : 8)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(isSelected ? Color.accentColor.opacity(0.12) : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { selection = rule.id; rulesFocused = true }
        .id(rule.id)
        .contextMenu { ruleActions(index: index) }
    }

    private func toggleHotkeyRecording(ruleId: String, index: Int) {
        if recordingRuleId == ruleId {
            cancelHotkeyRecording()
            return
        }
        recordingRuleId = ruleId
        model.keyRecorder.beginHotkey { [weak store] outcome in
            Task { @MainActor in
                recordingRuleId = nil
                guard let store else { return }
                if case .captured(let key) = outcome {
                    var rules = store.activeRules
                    if rules.indices.contains(index), rules[index].id == ruleId {
                        rules[index].hotkey = key
                        store.activeRules = rules
                    }
                }
            }
        }
    }

    private func cancelHotkeyRecording() {
        if recordingRuleId != nil {
            model.keyRecorder.end()
            recordingRuleId = nil
        }
    }

    @ViewBuilder
    private func ruleActions(index: Int) -> some View {
        Button("复制到下一行") { store.duplicateRule(at: index) }
        Button("在下一行添加空白条件") { store.insertBlankRule(after: index) }
        Button("上移") { store.moveRule(from: index, by: -1) }.disabled(index == 0)
        Button("下移") { store.moveRule(from: index, by: 1) }.disabled(index == store.activeRules.count - 1)
        Divider()
        Button("删除", role: .destructive) { store.deleteRule(at: index) }
    }

    private func moveSelection(by delta: Int) {
        let rules = store.activeRules
        guard !rules.isEmpty else { return }
        let current = selection.flatMap { id in rules.firstIndex { $0.id == id } }
        let next = current.map { min(max(0, $0 + delta), rules.count - 1) } ?? 0
        selection = rules[next].id
    }
}

struct RuleSheetTarget: Identifiable { let id: String }

struct RuleRow: View {
    @Environment(AppModel.self) private var model
    @Bindable var store: ModuleEditorStore
    let index: Int
    let rule: ModuleRule
    let isCompact: Bool
    let isRecordingHotkey: Bool
    let onToggleRecordHotkey: () -> Void
    let onEditCondition: () -> Void
    let onEditComment: () -> Void
    let onSelect: (String) -> Void
    @State private var dropTargeted = false
    @State private var cachedIcon: NSImage?

    var body: some View {
        let presentation = store.rulePresentation(for: rule)
        let issues = presentation.issues
        VStack(alignment: .leading, spacing: 4) {
            HStack(spacing: RulesTab.columnSpacing) {
                Toggle("", isOn: Binding(
                    get: { rule.enabled },
                    set: {
                        var rules = store.activeRules
                        if rules.indices.contains(index) { rules[index].enabled = $0; store.activeRules = rules }
                    }
                ))
                .labelsHidden().frame(width: RulesTab.enabledWidth)
                Group {
                    if let image = cachedIcon {
                        Image(nsImage: image).resizable().clipShape(RoundedRectangle(cornerRadius: 4))
                    } else if ModuleSpecialActions.isKeyAction(rule.spell) {
                        Image(systemName: "keyboard").foregroundStyle(.secondary)
                    } else if ModuleSpecialActions.isSubLogicAction(rule.spell) {
                        Image(systemName: "arrow.triangle.branch").foregroundStyle(Color.accentColor)
                    } else {
                        Text("\(index + 1)").font(.caption2).foregroundStyle(.secondary)
                    }
                }
                .frame(width: 24, height: 24)
                .frame(width: 32)
                .task(id: rule.spell) {
                    cachedIcon = model.iconCatalog.image(named: rule.spell)
                }
                DeferredRulePicker(
                    title: String(localized: "技能"),
                    selection: rule.spell,
                    label: ModuleSpecialActions.displaySpell(rule.spell),
                    options: { [(tag: "", label: "")] + store.spellOptions.map { (tag: $0, label: ModuleSpecialActions.displaySpell($0)) } }
                ) { newSpell in
                    var rules = store.activeRules
                    if rules.indices.contains(index) {
                        rules[index].spell = newSpell
                        store.activeRules = rules
                        store.applySpellChange(ruleIndex: index)
                    }
                }
                .frame(width: RulesTab.spellWidth)

                targetOrActionColumn.frame(width: RulesTab.unitWidth)

                if ModuleSpecialActions.isKeyAction(rule.spell) || ModuleSpecialActions.isSubLogicAction(rule.spell) || ModuleSpecialActions.isPauseSpell(rule.spell) {
                    Text("-").foregroundStyle(.tertiary).frame(width: RulesTab.macroWidth, alignment: .leading)
                } else {
                    DeferredRulePicker(
                        title: String(localized: "宏条件"),
                        selection: MacroConditionText.displayText(rule.macroCondition),
                        label: MacroConditionText.displayText(rule.macroCondition),
                        options: { store.macroConditionOptions(for: rule).map { (tag: $0, label: $0) } }
                    ) { newCond in
                        var rules = store.activeRules
                        if rules.indices.contains(index) { rules[index].macroCondition = newCond; store.activeRules = rules }
                    }
                    .frame(width: RulesTab.macroWidth)
                }

                Button(action: onEditCondition) {
                    Text(presentation.conditionDisplay)
                        .lineLimit(isCompact ? 2 : 5)
                        .frame(minWidth: RulesTab.conditionMinWidth, maxWidth: .infinity, alignment: .leading)
                        .foregroundStyle(issues.isEmpty ? Color.primary : Color.red)
                }
                .buttonStyle(.plain)
                .help(issues.isEmpty ? String(localized: "点击编辑条件") : issues.joined(separator: "\n"))

                HStack(spacing: 8) {
                    Button(action: onEditComment) {
                        Image(systemName: rule.comment.isBlank ? "text.bubble" : "text.bubble.fill")
                            .foregroundStyle(rule.comment.isBlank ? Color.secondary : Color.accentColor)
                    }
                    .buttonStyle(.borderless)
                    .frame(width: 22)
                    .help(rule.comment.isBlank ? String(localized: "点击编辑注释") : rule.comment)

                    Menu {
                        Button("复制到下一行") { store.duplicateRule(at: index) }
                        Button("在下一行添加空白条件") { store.insertBlankRule(after: index) }
                        Button("上移") { store.moveRule(from: index, by: -1) }.disabled(index == 0)
                        Button("下移") { store.moveRule(from: index, by: 1) }.disabled(index == store.activeRules.count - 1)
                        Divider()
                        Button("删除", role: .destructive) { store.deleteRule(at: index) }
                    } label: {
                        Image(systemName: "ellipsis.circle")
                            .foregroundStyle(.secondary)
                    }
                    .menuStyle(.borderlessButton)
                    .menuIndicator(.hidden)
                    .frame(width: 22)
                    .help("更多规则操作")

                    Image(systemName: "line.3.horizontal")
                        .foregroundStyle(.tertiary)
                        .frame(width: 18)
                        .help("拖动调整顺序")
                        .draggable(ModuleRuleDrag(moduleId: store.draft.id, logicId: store.activeLogicId, ruleId: rule.id))
                }
                .frame(width: RulesTab.actionsWidth, alignment: .trailing)
            }
            if !isCompact && !rule.comment.isBlank {
                Text("注释：\(rule.comment)").font(.caption).foregroundStyle(.secondary).padding(.leading, 44)
            }
            if !issues.isEmpty {
                Text(issues.joined(separator: String(localized: "；"))).font(.caption).foregroundStyle(.red).padding(.leading, 44)
            }
        }
        .padding(.vertical, 2)
        .background(issues.isEmpty ? Color.clear : Color.red.opacity(0.08))
        .overlay(alignment: .bottom) {
            if dropTargeted { Rectangle().fill(Color.accentColor).frame(height: 2) }
        }
        .dropDestination(for: ModuleRuleDrag.self) { items, _ in
            guard let dragged = items.first,
                  dragged.moduleId == store.draft.id,
                  dragged.logicId == store.activeLogicId,
                  let source = store.activeRules.firstIndex(where: { $0.id == dragged.ruleId }),
                  let target = store.activeRules.firstIndex(where: { $0.id == rule.id }),
                  source != target else { return false }
            store.moveRules(from: IndexSet(integer: source), to: source < target ? target + 1 : target)
            onSelect(dragged.ruleId)
            return true
        } isTargeted: { dropTargeted = $0 }
    }

    @ViewBuilder
    private var targetOrActionColumn: some View {
        if ModuleSpecialActions.isKeyAction(rule.spell) {
            Button(action: onToggleRecordHotkey) {
                Text(isRecordingHotkey ? String(localized: "请按键…") : (rule.hotkey.isBlank ? String(localized: "点击录制") : rule.hotkey))
                    .font(.caption.monospaced())
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 3)
            }
            .buttonStyle(.bordered)
            .tint(isRecordingHotkey ? .orange : nil)
        } else if ModuleSpecialActions.isSubLogicAction(rule.spell) {
            let subOptions = [(tag: "", label: String(localized: "选择次逻辑"))]
                + store.draft.subLogics.filter { $0.id != store.activeSubLogicId }.map { (tag: $0.id, label: $0.name) }
            DeferredRulePicker(
                title: String(localized: "次逻辑"),
                selection: rule.callTargetId ?? "",
                label: rule.callTargetName ?? store.draft.subLogics.first(where: { $0.id == rule.callTargetId })?.name ?? String(localized: "选择次逻辑"),
                options: { subOptions }
            ) { newId in
                var rules = store.activeRules
                if rules.indices.contains(index) {
                    rules[index].callTargetId = newId.isEmpty ? nil : newId
                    rules[index].callTargetName = store.draft.subLogics.first { $0.id == newId }?.name
                    store.activeRules = rules
                    store.invalidateValidation()
                }
            }
        } else {
            DeferredRulePicker(
                title: String(localized: "目标"),
                selection: store.targetTag(rule),
                label: localizedReferenceText(store.targetLabel(rule)),
                options: { store.targetOptions(for: rule).map { (tag: $0.tag, label: localizedReferenceText($0.label)) } }
            ) { store.setTarget(ruleIndex: index, tag: $0) }
        }
    }
}

private struct ModuleRuleDrag: Codable, Transferable {
    let moduleId: String
    let logicId: String
    let ruleId: String

    static var transferRepresentation: some TransferRepresentation {
        CodableRepresentation(contentType: .shigureModuleRule)
    }
}

private extension UTType {
    static let shigureModuleRule = UTType(exportedAs: "club.shigure.module-rule")
}

/// 延迟弹出选择器：仅在用户点击时构建选项列表，使用可滚动画布（长列表附带搜索过滤），
/// 避免 SwiftUI Menu 在长技能列表下无法上下滚动，同时保证几百条规则时主线程流畅。
struct DeferredRulePicker: View {
    let title: String
    let selection: String
    let label: String
    let options: () -> [(tag: String, label: String)]
    let onSelect: (String) -> Void

    @State private var isPresented = false

    var body: some View {
        Button {
            isPresented.toggle()
        } label: {
            HStack(spacing: 4) {
                Text(label.isEmpty ? " " : label)
                    .lineLimit(1)
                    .truncationMode(.tail)
                    .frame(maxWidth: .infinity, alignment: .leading)
                Image(systemName: "chevron.up.chevron.down")
                    .font(.system(size: 8, weight: .semibold))
                    .foregroundStyle(.tertiary)
            }
            .padding(.horizontal, 7).padding(.vertical, 4)
            .background(Color.secondary.opacity(0.08), in: RoundedRectangle(cornerRadius: 6, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 6, style: .continuous).strokeBorder(Color(nsColor: .separatorColor).opacity(0.45), lineWidth: 0.5))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .popover(isPresented: $isPresented, arrowEdge: .bottom) {
            RulePickerPopoverContent(
                title: title,
                selection: selection,
                options: options()
            ) { chosen in
                onSelect(chosen)
                isPresented = false
            }
        }
    }
}

private struct RulePickerOption: Identifiable {
    let tag: String
    let label: String
    var id: String { tag }
    var displayText: String { label.isEmpty ? String(localized: "（无）") : label }
}

private struct RulePickerPopoverContent: View {
    let title: String
    let selection: String
    let items: [RulePickerOption]
    let onPick: (String) -> Void

    @State private var query = ""
    @State private var hoveredTag: String?
    @FocusState private var searchFocused: Bool

    private static let rowHeight: CGFloat = 26
    private static let maxListHeight: CGFloat = 320

    init(title: String, selection: String, options: [(tag: String, label: String)], onPick: @escaping (String) -> Void) {
        self.title = title
        self.selection = selection
        var seen = Set<String>()
        var deduplicated: [RulePickerOption] = []
        deduplicated.reserveCapacity(options.count)
        for opt in options where seen.insert(opt.tag).inserted {
            deduplicated.append(RulePickerOption(tag: opt.tag, label: opt.label))
        }
        self.items = deduplicated
        self.onPick = onPick
    }

    private var showsSearch: Bool { items.count > 10 }

    private var filteredItems: [RulePickerOption] {
        let trimmed = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return items }
        return items.filter {
            $0.displayText.localizedCaseInsensitiveContains(trimmed)
                || $0.tag.localizedCaseInsensitiveContains(trimmed)
        }
    }

    private var listHeight: CGFloat {
        let count = max(1, filteredItems.count)
        return min(Self.maxListHeight, CGFloat(count) * Self.rowHeight + 8)
    }

    var body: some View {
        VStack(spacing: 0) {
            if showsSearch {
                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass")
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                    TextField(String(localized: "搜索\(title)…"), text: $query)
                        .textFieldStyle(.plain)
                        .font(.system(size: 12))
                        .focused($searchFocused)
                        .onSubmit {
                            if let first = filteredItems.first {
                                onPick(first.tag)
                            }
                        }
                    if !query.isEmpty {
                        Button {
                            query = ""
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .font(.system(size: 11))
                                .foregroundStyle(.tertiary)
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 7)
                Divider()
            }

            if filteredItems.isEmpty {
                Text("无匹配项")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity, minHeight: Self.rowHeight + 16)
            } else {
                ScrollViewReader { proxy in
                    ScrollView(.vertical, showsIndicators: true) {
                        LazyVStack(spacing: 1) {
                            ForEach(filteredItems) { item in
                                let isSelected = item.tag == selection
                                let isHovered = hoveredTag == item.tag
                                Button {
                                    onPick(item.tag)
                                } label: {
                                    HStack(spacing: 6) {
                                        Image(systemName: "checkmark")
                                            .font(.system(size: 10, weight: .semibold))
                                            .opacity(isSelected ? 1 : 0)
                                            .frame(width: 12)
                                        Text(item.displayText)
                                            .font(.system(size: 12.5))
                                            .lineLimit(1)
                                            .truncationMode(.tail)
                                        Spacer(minLength: 4)
                                    }
                                    .padding(.horizontal, 8)
                                    .frame(maxWidth: .infinity, minHeight: Self.rowHeight, alignment: .leading)
                                    .foregroundStyle(isHovered ? Color.white : Color.primary)
                                    .background(
                                        RoundedRectangle(cornerRadius: 5, style: .continuous)
                                            .fill(isHovered ? Color.accentColor : (isSelected ? Color.secondary.opacity(0.12) : Color.clear))
                                    )
                                    .contentShape(Rectangle())
                                }
                                .buttonStyle(.plain)
                                .onHover { inside in
                                    if inside {
                                        hoveredTag = item.tag
                                    } else if hoveredTag == item.tag {
                                        hoveredTag = nil
                                    }
                                }
                                .id(item.tag)
                            }
                        }
                        .padding(4)
                    }
                    .frame(height: listHeight)
                    .onAppear {
                        if !selection.isEmpty {
                            proxy.scrollTo(selection, anchor: .center)
                        }
                    }
                }
            }
        }
        .frame(width: 220)
        .onAppear {
            if showsSearch {
                searchFocused = true
            }
        }
    }
}
