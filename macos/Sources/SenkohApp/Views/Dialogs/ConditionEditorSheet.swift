import AppKit
import SwiftUI
import ShigureCore

/// 条件编辑器上下文：字段目录、技能/物品选项与模块数组。
@MainActor
struct ConditionEditorContext {
    let fields: [ConditionField]
    let spells: [ConditionSpell]
    let items: [ConditionItem]
    let numberArrays: [ModuleNumberArray]
    let allowRuleSettings: Bool
    let currentRuleId: String?

    init(store: ModuleEditorStore, allowRuleSettings: Bool, currentRuleId: String?) {
        let all = store.support.conditionFields(module: store.draft, includeRuleSettings: false, includeRuleReferences: true)
        self.fields = all.filter { f in
            if let currentRuleId, ConditionOperand.ruleId(from: f.name) == currentRuleId { return false }
            return true
        }
        self.spells = store.support.catalog.conditionSpells(classId: store.draft.match.classId)
        self.items = store.support.catalog.conditionItems(classId: store.draft.match.classId)
        self.numberArrays = store.draft.numberArrays
        self.allowRuleSettings = allowRuleSettings
        self.currentRuleId = currentRuleId
    }

    func field(named name: String) -> ConditionField? {
        let norm = ModuleEditorSupport.normalizeFieldName(name)
        return fields.first { $0.name == name || $0.name == norm }
    }

    var defaultFieldName: String {
        fields.first(where: { $0.name != BuiltinConditionFields.alwaysMatch })?.name
            ?? fields.first?.name
            ?? "生命值"
    }

    var defaultFlagField: ConditionField? {
        fields.first(where: { Self.isFlagField($0) && $0.name != BuiltinConditionFields.alwaysMatch })
            ?? fields.first(where: { Self.isFlagField($0) })
    }

    static func isAuraPresence(_ field: ConditionField) -> Bool {
        field.category == .aura
            && (field.name.hasSuffix(".\(SpellFieldKey.auraExists)")
                || (field.name.hasPrefix("nameplates.") && field.name.hasSuffix("存在")))
    }

    static func isNumericFlag(_ field: ConditionField) -> Bool {
        if field.name.hasPrefix("talent.") || isAuraPresence(field) { return true }
        if field.category == .state && field.type == .int {
            let bare = SpellFieldKey.stripRoot(field.name)
            if bare == "爆发开关" || bare == "次要爆发" || bare == "爆发药水开关" || bare == "收割者战刃" {
                return true
            }
            if let cls = field.classification, ClassStateCatalog.isUnitPrefixCategory(cls),
               bare == "\(cls)施法可打断" || bare == "\(cls)引导可打断" {
                return true
            }
        }
        return false
    }

    static func isFlagField(_ field: ConditionField) -> Bool {
        field.type == .bool || isNumericFlag(field)
    }

    static func compactTitle(for field: ConditionField?, active: Bool) -> String {
        if field?.category == .talent || field?.classification == "天赋" {
            return active ? String(localized: "天赋已启用") : String(localized: "天赋未启用")
        }
        if field?.category == .aura {
            return active ? String(localized: "光环已启用") : String(localized: "光环未启用")
        }
        return active ? String(localized: "条件成立") : String(localized: "条件不成立")
    }
}

struct ConditionEditorInitial {
    var condition: String
    var delayMs: Int? = nil
    var logicDelayMs: Int? = nil
    var hitDelayMs: Int? = nil
    var matchDelayMs: Int? = nil
    var continueLogic: Bool? = nil
}

struct ConditionEditorResult {
    var condition: String
    var delayMs: Int?
    var logicDelayMs: Int?
    var hitDelayMs: Int?
    var matchDelayMs: Int?
    var continueLogic: Bool?
}

// MARK: - 主弹窗（对齐 Windows 树状条件编辑器）

struct ConditionEditorSheet: View {
    @Environment(\.dismiss) private var dismiss
    let context: ConditionEditorContext
    let initial: ConditionEditorInitial
    let onConfirm: (ConditionEditorResult) -> Void

    @State private var rootNode: ConditionTreeNode = .group(kind: .all, children: [])
    @State private var expandedLeafIds: Set<UUID> = []
    @State private var rawMode = false
    @State private var rawText = ""
    @State private var parseError: String?

    // 规则级时间/流控制
    @State private var delayMsText = ""
    @State private var logicDelayMsText = ""
    @State private var hitDelayMsText = ""
    @State private var matchDelayMsText = ""
    @State private var continueLogic = false

    static let allOperators = ["==", "!=", ">", ">=", "<", "<=", "in", "not in"]
    static let boolOperators = ["==", "!="]

    var body: some View {
        VStack(spacing: 0) {
            headerBar
            Divider()

            if rawMode {
                rawEditorBody
            } else {
                treeEditorBody
            }

            if context.allowRuleSettings {
                Divider()
                ruleTimingControls
            }

            Divider()
            previewBar

            Divider()
            footerBar
        }
        .frame(minWidth: 880, idealWidth: 1020, minHeight: context.allowRuleSettings ? 620 : 520)
        .onAppear(perform: seed)
    }

    private var headerBar: some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text("编辑条件").font(.title3.bold())
                Text("按分组逐层添加条件；全部满足为“且”，任意满足为“或”，“非”反转整个分组。")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            Spacer()
            Picker("", selection: $rawMode) {
                Text("条件树").tag(false)
                Text("表达式文本").tag(true)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
            .onChange(of: rawMode) { _, isRaw in
                if isRaw {
                    rawText = rootNode.format(isRoot: true)
                    parseError = nil
                } else {
                    do {
                        rootNode = try ModuleConditionEvaluator.parseTree(rawText)
                        expandedLeafIds.removeAll()
                        parseError = nil
                    } catch {
                        parseError = String(localized: "语法解析失败，已保留文本模式：\(error.localizedDescription)")
                        rawMode = true
                    }
                }
            }
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 10)
        .background(.bar)
    }

    private var rawEditorBody: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("支持 && / || / ! / ()、== != > >= < <= in not in、模块数组、$field[字段]、$calc[公式]、rule.<id>、timeline.any.*")
                .font(.caption)
                .foregroundStyle(.secondary)
            TextEditor(text: $rawText)
                .font(.system(.body, design: .monospaced))
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(Color.secondary.opacity(0.25)))
        }
        .padding(14)
    }

    private var treeEditorBody: some View {
        ScrollView([.vertical, .horizontal]) {
            VStack(alignment: .leading, spacing: 0) {
                ConditionTreeGroupView(
                    node: $rootNode,
                    expandedLeafIds: $expandedLeafIds,
                    context: context,
                    isRoot: true,
                    onDeleteSelf: nil
                )
            }
            .padding(16)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .background(Color(nsColor: .textBackgroundColor).opacity(0.35))
    }

    private var ruleTimingControls: some View {
        FlowLayout(horizontalSpacing: 16, verticalSpacing: 8) {
            Text("规则设置").font(.caption.weight(.semibold)).foregroundStyle(.secondary)
            timingField("动作延迟", text: $delayMsText)
            timingField("逻辑延迟", text: $logicDelayMsText)
            timingField("延迟命中", text: $hitDelayMsText)
            timingField("持续命中", text: $matchDelayMsText)
            Toggle("继续逻辑", isOn: $continueLogic)
                .controlSize(.small)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.horizontal, 16)
        .padding(.vertical, 8)
    }

    private func timingField(_ label: String, text: Binding<String>) -> some View {
        HStack(spacing: 4) {
            Text(label).font(.caption).foregroundStyle(.secondary)
            TextField("0", text: text)
                .textFieldStyle(.roundedBorder)
                .controlSize(.small)
                .frame(width: 60)
            Text("ms").font(.caption2).foregroundStyle(.tertiary)
        }
    }

    private var previewBar: some View {
        HStack(spacing: 8) {
            let preview = currentFormatted
            Text("预览")
                .font(.caption.weight(.medium))
                .foregroundStyle(.tertiary)
            Text(preview.isBlank ? String(localized: "始终命中") : preview)
                .font(.caption.monospaced())
                .foregroundStyle(.secondary)
                .lineLimit(2)
                .textSelection(.enabled)
                .help(preview)
            Spacer()
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 7)
        .background(Color(nsColor: .controlBackgroundColor).opacity(0.5))
    }

    private var footerBar: some View {
        HStack {
            if let parseError {
                Label(parseError, systemImage: "exclamationmark.triangle.fill")
                    .font(.caption)
                    .foregroundStyle(.red)
                    .lineLimit(2)
            }
            Spacer()
            Button("取消") { dismiss() }.keyboardShortcut(.cancelAction)
            Button("确定") { confirm() }.keyboardShortcut(.defaultAction).buttonStyle(.borderedProminent)
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 10)
    }

    private var currentFormatted: String {
        rawMode ? rawText.trimmed() : rootNode.format(isRoot: true)
    }

    private func seed() {
        delayMsText = initial.delayMs.map(String.init) ?? ""
        logicDelayMsText = initial.logicDelayMs.map(String.init) ?? ""
        hitDelayMsText = initial.hitDelayMs.map(String.init) ?? ""
        matchDelayMsText = initial.matchDelayMs.map(String.init) ?? ""
        continueLogic = initial.continueLogic == true
        rawText = initial.condition
        expandedLeafIds.removeAll()
        do {
            rootNode = try ModuleConditionEvaluator.parseTree(initial.condition)
            rawMode = false
            parseError = nil
        } catch {
            rawMode = true
            parseError = String(localized: "表达式使用了复杂结构，已自动切换到文本模式")
        }
    }

    private func hasEmptySubgroup(_ node: ConditionTreeNode, isRoot: Bool) -> Bool {
        guard case .group(_, let kind, let children) = node else { return false }
        if children.isEmpty && (!isRoot || kind != .all) { return true }
        return children.contains { hasEmptySubgroup($0, isRoot: false) }
    }

    private func confirm() {
        if !rawMode && hasEmptySubgroup(rootNode, isRoot: true) {
            parseError = String(localized: "分组中还没有条件，请添加条件或删除空分组。")
            return
        }
        let finalCondition = currentFormatted
        if !finalCondition.isBlank {
            do {
                _ = try ModuleConditionEvaluator.parseTree(finalCondition)
            } catch {
                parseError = String(localized: "条件语法有误：\(error.localizedDescription)")
                return
            }
        }
        func parseMs(_ s: String) -> Int? {
            guard let v = Int(s.trimmed()), v > 0 else { return nil }
            return v
        }
        onConfirm(ConditionEditorResult(
            condition: finalCondition,
            delayMs: context.allowRuleSettings ? parseMs(delayMsText) : nil,
            logicDelayMs: context.allowRuleSettings ? parseMs(logicDelayMsText) : nil,
            hitDelayMs: context.allowRuleSettings ? parseMs(hitDelayMsText) : nil,
            matchDelayMs: context.allowRuleSettings ? parseMs(matchDelayMsText) : nil,
            continueLogic: context.allowRuleSettings ? (continueLogic ? true : nil) : nil
        ))
        dismiss()
    }
}

// MARK: - 树状分支连线（├─ / └─）

private enum TreeMetrics {
    static let indent: CGFloat = 28
    static let trunkX: CGFloat = 12
    static let rowHeight: CGFloat = 30
    static let headerCenterY: CGFloat = 15
    static let rowSpacing: CGFloat = 6
}

/// 在子分支左侧绘制 1.5pt 竖向主干与横向折线；通过 `.overlay(alignment: .leading)` 精确贴合任意高度的子树。
private struct TreeBranchGutter: View {
    let isLast: Bool
    var headerCenterY: CGFloat = TreeMetrics.headerCenterY

    var body: some View {
        Canvas { ctx, size in
            let x = TreeMetrics.trunkX
            let y = min(headerCenterY, size.height)
            var path = Path()
            // 竖向主干：非末项贯通整棵子树底部，末项在拐点处收口
            path.move(to: CGPoint(x: x, y: 0))
            path.addLine(to: CGPoint(x: x, y: isLast ? y : size.height))
            // 横向连接线指向子项左侧
            path.move(to: CGPoint(x: x, y: y))
            path.addLine(to: CGPoint(x: TreeMetrics.indent - 3, y: y))
            ctx.stroke(
                path,
                with: .color(Color(nsColor: .separatorColor).opacity(0.9)),
                style: StrokeStyle(lineWidth: 1.25, lineCap: .square, lineJoin: .miter)
            )
        }
        .frame(width: TreeMetrics.indent)
        .allowsHitTesting(false)
    }
}

/// 分组标题底部到第一个子项顶部之间的短竖线衔接段。
private struct TreeTrunkStub: View {
    var height: CGFloat = 6

    var body: some View {
        Canvas { ctx, size in
            var path = Path()
            path.move(to: CGPoint(x: TreeMetrics.trunkX, y: 0))
            path.addLine(to: CGPoint(x: TreeMetrics.trunkX, y: size.height))
            ctx.stroke(
                path,
                with: .color(Color(nsColor: .separatorColor).opacity(0.9)),
                style: StrokeStyle(lineWidth: 1.25, lineCap: .square)
            )
        }
        .frame(width: TreeMetrics.indent, height: height)
        .allowsHitTesting(false)
    }
}

// MARK: - 树状分组节点（全部满足 / 任意满足 / 非）

private struct ConditionTreeGroupView: View {
    @Binding var node: ConditionTreeNode
    @Binding var expandedLeafIds: Set<UUID>
    let context: ConditionEditorContext
    let isRoot: Bool
    let onDeleteSelf: (() -> Void)?

    var body: some View {
        if case .group(let groupId, let kind, let children) = node {
            let canAdd = kind != .not || children.isEmpty
            VStack(alignment: .leading, spacing: 0) {
                // 分组标题行：[×] [全部满足 ▾] (N 项)
                HStack(spacing: 6) {
                    if let onDeleteSelf {
                        TreeRemoveButton(action: onDeleteSelf)
                    }
                    FixedPopUpPicker(
                        options: ConditionGroupKind.allCases.map { PopUpOption($0, $0.displayName) },
                        selection: Binding(
                            get: { kind },
                            set: { newKind in
                                switchGroupKind(groupId: groupId, from: kind, to: newKind, children: children)
                            }
                        )
                    )
                    .frame(width: 118)

                    Text("\(children.count) 项")
                        .font(.caption2.monospacedDigit())
                        .foregroundStyle(.tertiary)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 2)
                        .background(Color.secondary.opacity(0.1), in: Capsule())
                }
                .frame(height: TreeMetrics.rowHeight)

                if !children.isEmpty || canAdd {
                    TreeTrunkStub(height: TreeMetrics.rowSpacing)

                    ForEach(Array(children.enumerated()), id: \.element.id) { idx, child in
                        let isLastItem = !canAdd && idx == children.count - 1
                        let childBinding = makeChildBinding(groupId: groupId, kind: kind, index: idx, fallback: child)
                        let deleteChild: () -> Void = {
                            if case .group(let gid, let gkind, var cur) = node, cur.indices.contains(idx) {
                                cur.remove(at: idx)
                                node = .group(id: gid, kind: gkind, children: cur)
                            }
                        }
                        let wrapChild: (ConditionGroupKind) -> Void = { wrapKind in
                            if case .group(let gid, let gkind, var cur) = node, cur.indices.contains(idx) {
                                cur[idx] = .group(kind: wrapKind, children: [cur[idx]])
                                node = .group(id: gid, kind: gkind, children: cur)
                            }
                        }

                        Group {
                            switch child {
                            case .term:
                                ConditionTreeLeafView(
                                    term: Binding(
                                        get: {
                                            if case .term(let t) = childBinding.wrappedValue { return t }
                                            return ConditionTerm()
                                        },
                                        set: { childBinding.wrappedValue = .term($0) }
                                    ),
                                    expandedLeafIds: $expandedLeafIds,
                                    context: context,
                                    onDelete: deleteChild,
                                    onWrapInGroup: wrapChild
                                )
                            case .group:
                                ConditionTreeGroupView(
                                    node: childBinding,
                                    expandedLeafIds: $expandedLeafIds,
                                    context: context,
                                    isRoot: false,
                                    onDeleteSelf: deleteChild
                                )
                            }
                        }
                        .padding(.bottom, isLastItem ? 0 : TreeMetrics.rowSpacing)
                        .padding(.leading, TreeMetrics.indent)
                        .overlay(alignment: .leading) {
                            TreeBranchGutter(isLast: isLastItem)
                        }
                    }

                    if canAdd {
                        TreeAddNodeButton(context: context) { newNode in
                            if case .group(let gid, let gkind, var cur) = node {
                                cur.append(newNode)
                                node = .group(id: gid, kind: gkind, children: cur)
                            }
                        }
                        .padding(.leading, TreeMetrics.indent)
                        .overlay(alignment: .leading) {
                            TreeBranchGutter(isLast: true)
                        }
                    }
                }
            }
        }
    }

    /// 切换分组类型；当多子项分组切换为「非」时自动把原子项包进子分组，避免丢失已有条件（与 Windows 一致）。
    private func switchGroupKind(groupId: UUID, from oldKind: ConditionGroupKind, to newKind: ConditionGroupKind, children: [ConditionTreeNode]) {
        guard oldKind != newKind else { return }
        if newKind == .not && children.count > 1 {
            let wrapped: ConditionTreeNode = .group(kind: oldKind, children: children)
            node = .group(id: groupId, kind: .not, children: [wrapped])
        } else {
            node = .group(id: groupId, kind: newKind, children: children)
        }
    }

    private func makeChildBinding(groupId: UUID, kind: ConditionGroupKind, index: Int, fallback: ConditionTreeNode) -> Binding<ConditionTreeNode> {
        Binding(
            get: {
                if case .group(_, _, let cur) = node, cur.indices.contains(index) { return cur[index] }
                return fallback
            },
            set: { updated in
                if case .group(let gid, let gkind, var cur) = node, cur.indices.contains(index) {
                    cur[index] = updated
                    node = .group(id: gid, kind: gkind, children: cur)
                }
            }
        )
    }
}

// MARK: - 树状叶节点（紧凑单行布尔 / 展开「左・右」比较）

private struct ConditionTreeLeafView: View {
    @Binding var term: ConditionTerm
    @Binding var expandedLeafIds: Set<UUID>
    let context: ConditionEditorContext
    let onDelete: () -> Void
    let onWrapInGroup: (ConditionGroupKind) -> Void

    private var matchedField: ConditionField? { context.field(named: term.field) }

    private var isCompactFlag: Bool {
        if expandedLeafIds.contains(term.id) { return false }
        guard term.op == "==", let field = matchedField else { return false }
        let val = term.value.trimmed().lowercased()
        if field.type == .bool {
            return val == "true" || val == "false" || val == "1" || val == "0"
        }
        if ConditionEditorContext.isNumericFlag(field) {
            return val == "1" || val == "0" || val == "true" || val == "false"
        }
        return false
    }

    private var flagIsActive: Bool {
        let v = term.value.trimmed().lowercased()
        return v == "true" || v == "1"
    }

    var body: some View {
        if isCompactFlag {
            compactFlagRow
        } else {
            expandedComparisonTree
        }
    }

    /// 紧凑单行模式：[×] [条件成立 ▾] [字段选择 ▾] [成立 / 不成立 ▾]
    private var compactFlagRow: some View {
        HStack(spacing: 6) {
            TreeRemoveButton(action: onDelete)
            leafKindMenu(title: ConditionEditorContext.compactTitle(for: matchedField, active: flagIsActive), isCompact: true)
            OperandPickerButton(
                side: .flagOnly,
                value: term.field,
                operatorSymbol: term.op,
                context: context
            ) { newField in
                term.field = newField
                if let f = context.field(named: newField), ConditionEditorContext.isNumericFlag(f), f.type != .bool {
                    term.value = flagIsActive ? "1" : "0"
                }
            }
            .frame(width: 240)

            FixedPopUpPicker(
                options: [
                    PopUpOption(true, String(localized: "成立")),
                    PopUpOption(false, String(localized: "不成立"))
                ],
                selection: Binding(
                    get: { flagIsActive },
                    set: { setFlagActive($0) }
                )
            )
            .frame(width: 92)
        }
        .frame(height: TreeMetrics.rowHeight)
    }

    /// 展开比较模式：
    /// [×] [比较 ▾] [运算符 ▾]
    ///   ├─ 左  [操作数选择 ▾]  [文本/公式]
    ///   └─ 右  [操作数选择 ▾]  [文本/公式/列表/布尔]
    private var expandedComparisonTree: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 6) {
                TreeRemoveButton(action: onDelete)
                leafKindMenu(title: String(localized: "比较"), isCompact: false)
                FixedPopUpPicker(
                    options: ConditionEditorSheet.allOperators.map { PopUpOption($0, $0) },
                    selection: $term.op
                )
                .frame(width: 86)
            }
            .frame(height: TreeMetrics.rowHeight)

            TreeTrunkStub(height: TreeMetrics.rowSpacing)

            // ├─ 左
            ConditionOperandRow(
                sideLabel: String(localized: "左"),
                side: .left,
                text: $term.field,
                operatorSymbol: term.op,
                leftField: matchedField,
                context: context
            )
            .padding(.bottom, TreeMetrics.rowSpacing)
            .padding(.leading, TreeMetrics.indent)
            .overlay(alignment: .leading) {
                TreeBranchGutter(isLast: false)
            }

            // └─ 右
            ConditionOperandRow(
                sideLabel: String(localized: "右"),
                side: .right,
                text: $term.value,
                operatorSymbol: term.op,
                leftField: matchedField,
                context: context
            )
            .padding(.leading, TreeMetrics.indent)
            .overlay(alignment: .leading) {
                TreeBranchGutter(isLast: true)
            }
        }
    }

    private func leafKindMenu(title: String, isCompact: Bool) -> some View {
        Menu {
            Button("比较") {
                expandedLeafIds.insert(term.id)
            }
            Divider()
            Button("条件成立 / 已启用") {
                switchToFlag(active: true)
            }
            .disabled(!canSwitchToFlag)
            Button("条件不成立 / 未启用") {
                switchToFlag(active: false)
            }
            .disabled(!canSwitchToFlag)
            Divider()
            Button("包裹为「非」") { onWrapInGroup(.not) }
            Button("包裹为「全部满足」") { onWrapInGroup(.all) }
            Button("包裹为「任意满足」") { onWrapInGroup(.any) }
        } label: {
            HStack(spacing: 4) {
                Text(title)
                    .font(.system(size: 12, weight: .medium))
                    .lineLimit(1)
                Spacer(minLength: 4)
                Image(systemName: "chevron.down")
                    .font(.system(size: 8, weight: .semibold))
                    .foregroundStyle(.tertiary)
            }
            .padding(.horizontal, 8)
            .frame(width: 118, height: 26)
            .background(
                (isCompact ? Color.accentColor.opacity(0.12) : Color.secondary.opacity(0.10)),
                in: RoundedRectangle(cornerRadius: 6, style: .continuous)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 6, style: .continuous)
                    .strokeBorder(
                        isCompact ? Color.accentColor.opacity(0.32) : Color(nsColor: .separatorColor).opacity(0.55),
                        lineWidth: 0.5
                    )
            )
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
    }

    private var canSwitchToFlag: Bool {
        if let f = matchedField, ConditionEditorContext.isFlagField(f) { return true }
        return context.defaultFlagField != nil
    }

    private func switchToFlag(active: Bool) {
        expandedLeafIds.remove(term.id)
        if matchedField == nil || !ConditionEditorContext.isFlagField(matchedField!) {
            if let fallback = context.defaultFlagField {
                term.field = fallback.name
            }
        }
        term.op = "=="
        setFlagActive(active)
    }

    private func setFlagActive(_ active: Bool) {
        let trimmed = term.value.trimmed().lowercased()
        let useBoolLiteral = (trimmed == "true" || trimmed == "false") && matchedField?.type == .bool
        if useBoolLiteral {
            term.value = active ? "true" : "false"
        } else {
            term.value = active ? "1" : "0"
        }
    }
}

// MARK: - 比较节点的「左 / 右」操作数行

private enum OperandSide {
    case left
    case right
    case flagOnly
}

private struct ConditionOperandRow: View {
    let sideLabel: String
    let side: OperandSide
    @Binding var text: String
    let operatorSymbol: String
    let leftField: ConditionField?
    let context: ConditionEditorContext

    @State private var showCalcSheet = false

    private var isCalc: Bool { ConditionOperand.unwrapCalc(text) != nil }
    private var isFieldRef: Bool { side == .right && ConditionOperand.unwrapField(text) != nil }
    private var isArrayOp: Bool { side == .right && (operatorSymbol == "in" || operatorSymbol == "not in") }
    private var isLeftKnownField: Bool { side == .left && !isCalc && context.field(named: text) != nil }

    var body: some View {
        HStack(spacing: 6) {
            Text(sideLabel)
                .font(.caption.weight(.medium))
                .foregroundStyle(.secondary)
                .frame(width: 18, alignment: .leading)

            OperandPickerButton(
                side: side,
                value: text,
                operatorSymbol: operatorSymbol,
                context: context,
                onOpenCalc: { showCalcSheet = true }
            ) { newValue in
                text = newValue
            }
            .frame(width: 240)

            operandValueControl
                .frame(width: 220)
        }
        .frame(height: TreeMetrics.rowHeight)
        .sheet(isPresented: $showCalcSheet) {
            TextEditorSheet(
                title: "编辑计算表达式 ($calc[...])",
                text: ConditionOperand.unwrapCalc(text) ?? "",
                confirmTitle: "确定",
                monospaced: true,
                hint: "输入算术表达式（无需外层 $calc[...]），例如：生命值 + 10"
            ) { expr in
                let trimmed = expr.trimmed()
                if !trimmed.isEmpty {
                    text = ConditionOperand.wrapCalc(trimmed)
                }
            }
        }
    }

    @ViewBuilder
    private var operandValueControl: some View {
        if isCalc {
            Button { showCalcSheet = true } label: {
                HStack(spacing: 4) {
                    Image(systemName: "function")
                        .font(.caption2)
                        .foregroundStyle(Color.accentColor)
                    Text(ConditionOperand.unwrapCalc(text).flatMap { $0.isEmpty ? nil : $0 } ?? String(localized: "点击编辑公式…"))
                        .font(.caption.monospaced())
                        .lineLimit(1)
                        .truncationMode(.tail)
                    Spacer(minLength: 0)
                }
                .padding(.horizontal, 8)
                .frame(maxWidth: .infinity, minHeight: 24)
            }
            .buttonStyle(.bordered)
            .controlSize(.small)
        } else if isFieldRef {
            let refName = ConditionOperand.unwrapField(text) ?? ""
            Text(refName)
                .font(.caption.monospaced())
                .foregroundStyle(Color.accentColor)
                .lineLimit(1)
                .truncationMode(.middle)
                .padding(.horizontal, 8)
                .frame(maxWidth: .infinity, minHeight: 24, alignment: .leading)
                .background(Color.accentColor.opacity(0.08), in: RoundedRectangle(cornerRadius: 5, style: .continuous))
                .help(refName)
        } else if isLeftKnownField {
            Text(text)
                .font(.caption.monospaced())
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .truncationMode(.middle)
                .padding(.horizontal, 8)
                .frame(maxWidth: .infinity, minHeight: 24, alignment: .leading)
                .background(Color.secondary.opacity(0.07), in: RoundedRectangle(cornerRadius: 5, style: .continuous))
                .help(text)
        } else if isArrayOp && context.numberArrays.contains(where: { $0.name == text.trimmed() }) {
            let opts = [PopUpOption("", String(localized: "手动输入列表"))]
                + context.numberArrays.map { PopUpOption($0.name, "\($0.name) (\($0.numbers.count))") }
            FixedPopUpPicker(options: opts, selection: $text)
        } else if side == .right && leftField?.type == .bool && (operatorSymbol == "==" || operatorSymbol == "!=") {
            FixedPopUpPicker(
                options: [
                    PopUpOption("true", "true (是)"),
                    PopUpOption("false", "false (否)"),
                    PopUpOption("1", "1 (是)"),
                    PopUpOption("0", "0 (否)")
                ],
                selection: Binding(
                    get: {
                        let v = text.trimmed().lowercased()
                        return ["true", "false", "1", "0"].contains(v) ? v : "true"
                    },
                    set: { text = $0 }
                )
            )
        } else {
            TextField(side == .left ? "字段名或原始表达式" : (isArrayOp ? "如 1, 2, 3 或列表名" : "数值 / 文本"), text: $text)
                .textFieldStyle(.roundedBorder)
                .controlSize(.small)
        }
    }
}

// MARK: - 通用按钮：删除节点 & 添加子节点

private struct TreeRemoveButton: View {
    let action: () -> Void
    @State private var hovered = false

    var body: some View {
        Button(role: .destructive, action: action) {
            Image(systemName: "xmark")
                .font(.system(size: 10, weight: .semibold))
                .foregroundStyle(hovered ? Color.red : Color.secondary)
                .frame(width: 24, height: 24)
                .background(
                    RoundedRectangle(cornerRadius: 5, style: .continuous)
                        .fill(hovered ? Color.red.opacity(0.12) : Color.secondary.opacity(0.08))
                )
        }
        .buttonStyle(.plain)
        .onHover { hovered = $0 }
        .help("删除此条件或分组")
    }
}

private struct TreeAddNodeButton: View {
    let context: ConditionEditorContext
    let onAdd: (ConditionTreeNode) -> Void
    @State private var isPresented = false
    @State private var hovered = false

    var body: some View {
        Button {
            isPresented.toggle()
        } label: {
            HStack(spacing: 5) {
                Image(systemName: "plus")
                    .font(.system(size: 10, weight: .semibold))
                Text("添加")
                    .font(.system(size: 12))
                Image(systemName: "chevron.down")
                    .font(.system(size: 8, weight: .semibold))
                    .foregroundStyle(.tertiary)
                Spacer(minLength: 0)
            }
            .foregroundStyle(hovered ? Color.primary : Color.secondary)
            .padding(.horizontal, 10)
            .frame(width: 220, height: 26)
            .background(
                RoundedRectangle(cornerRadius: 6, style: .continuous)
                    .fill(hovered ? Color.secondary.opacity(0.14) : Color.secondary.opacity(0.06))
            )
            .overlay(
                RoundedRectangle(cornerRadius: 6, style: .continuous)
                    .strokeBorder(Color(nsColor: .separatorColor).opacity(0.45), style: StrokeStyle(lineWidth: 0.75, dash: [3, 2]))
            )
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { hovered = $0 }
        .frame(height: TreeMetrics.rowHeight)
        .popover(isPresented: $isPresented, arrowEdge: .bottom) {
            TreeAddMenuPopover(context: context) { node in
                onAdd(node)
                isPresented = false
            }
        }
    }
}

private struct TreeAddMenuPopover: View {
    let context: ConditionEditorContext
    let onAdd: (ConditionTreeNode) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 2) {
            menuItem(symbol: "equal.square", title: "比较", subtitle: "左值 运算符 右值") {
                onAdd(.term(ConditionTerm(field: context.defaultFieldName, op: "==", value: "0")))
            }
            if let flag = context.defaultFlagField {
                menuItem(symbol: "checkmark.circle", title: "条件成立 / 已启用", subtitle: "布尔、光环存在、天赋开关") {
                    let v = flag.type == .bool ? "1" : "1"
                    onAdd(.term(ConditionTerm(field: flag.name, op: "==", value: v)))
                }
                menuItem(symbol: "xmark.circle", title: "条件不成立 / 未启用", subtitle: "布尔、光环缺失、天赋未点") {
                    onAdd(.term(ConditionTerm(field: flag.name, op: "==", value: "0")))
                }
            }
            Divider().padding(.vertical, 3)
            menuItem(symbol: "checklist", title: "全部满足（且 &&）", subtitle: "组内所有条件同时满足") {
                onAdd(.group(kind: .all, children: [
                    .term(ConditionTerm(field: context.defaultFieldName, op: "==", value: "0"))
                ]))
            }
            menuItem(symbol: "list.bullet.circle", title: "任意满足（或 ||）", subtitle: "组内任一条件满足即可") {
                onAdd(.group(kind: .any, children: [
                    .term(ConditionTerm(field: context.defaultFieldName, op: "==", value: "0"))
                ]))
            }
            menuItem(symbol: "exclamationmark.circle", title: "非（!）", subtitle: "反转单个子条件或分组") {
                onAdd(.group(kind: .not, children: [
                    .term(ConditionTerm(field: context.defaultFieldName, op: "==", value: "0"))
                ]))
            }
        }
        .padding(6)
        .frame(width: 240)
    }

    private func menuItem(symbol: String, title: String, subtitle: String, action: @escaping () -> Void) -> some View {
        TreePopoverActionRow(symbol: symbol, title: title, subtitle: subtitle, action: action)
    }
}

private struct TreePopoverActionRow: View {
    let symbol: String
    let title: String
    let subtitle: String
    let action: () -> Void
    @State private var hovered = false

    var body: some View {
        Button(action: action) {
            HStack(spacing: 8) {
                Image(systemName: symbol)
                    .font(.system(size: 13))
                    .foregroundStyle(hovered ? Color.white : Color.accentColor)
                    .frame(width: 18)
                VStack(alignment: .leading, spacing: 1) {
                    Text(title)
                        .font(.system(size: 12.5, weight: .medium))
                        .foregroundStyle(hovered ? Color.white : Color.primary)
                    Text(subtitle)
                        .font(.system(size: 10.5))
                        .foregroundStyle(hovered ? Color.white.opacity(0.85) : Color.secondary)
                }
                Spacer(minLength: 0)
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 5)
            .background(
                RoundedRectangle(cornerRadius: 6, style: .continuous)
                    .fill(hovered ? Color.accentColor : Color.clear)
            )
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { hovered = $0 }
    }
}

// MARK: - 可搜索、按分类筛选的树状操作数选择器（含图标）

private struct OperandPickerButton: View {
    @Environment(AppModel.self) private var model
    let side: OperandSide
    let value: String
    let operatorSymbol: String
    let context: ConditionEditorContext
    var onOpenCalc: (() -> Void)? = nil
    let onSelect: (String) -> Void

    @State private var isPresented = false

    private var resolvedField: ConditionField? {
        switch side {
        case .left, .flagOnly:
            return ConditionOperand.unwrapCalc(value) == nil ? context.field(named: value) : nil
        case .right:
            guard let inner = ConditionOperand.unwrapField(value) else { return nil }
            return context.field(named: inner)
        }
    }

    private var displayTitle: String {
        if ConditionOperand.unwrapCalc(value) != nil { return String(localized: "计算公式") }
        if let f = resolvedField { return f.displayName }
        if side == .right {
            if let inner = ConditionOperand.unwrapField(value) { return inner }
            if (operatorSymbol == "in" || operatorSymbol == "not in"),
               context.numberArrays.contains(where: { $0.name == value.trimmed() }) {
                return String(localized: "列表：\(value.trimmed())")
            }
            if Double(value.trimmed()) != nil {
                return String(localized: "常数")
            }
            return String(localized: "固定值 / 表达式")
        }
        if Double(value.trimmed()) != nil {
            return String(localized: "常数")
        }
        return value.isBlank ? String(localized: "选择字段…") : value
    }

    private var fieldIcon: NSImage? {
        guard let f = resolvedField else { return nil }
        if let itemId = f.itemId, itemId > 0 { return model.iconCatalog.image(id: itemId, isItem: true) }
        if let spellId = f.spellId, spellId > 0 { return model.iconCatalog.image(id: spellId, isItem: false) }
        return nil
    }

    var body: some View {
        Button {
            isPresented.toggle()
        } label: {
            HStack(spacing: 5) {
                if let icon = fieldIcon {
                    Image(nsImage: icon)
                        .resizable()
                        .frame(width: 15, height: 15)
                        .clipShape(RoundedRectangle(cornerRadius: 3))
                } else if ConditionOperand.unwrapCalc(value) != nil {
                    Image(systemName: "function")
                        .font(.system(size: 11))
                        .foregroundStyle(Color.accentColor)
                }
                Text(displayTitle)
                    .font(.system(size: 12))
                    .foregroundStyle(resolvedField != nil ? Color.primary : Color.secondary)
                    .lineLimit(1)
                    .truncationMode(.tail)
                    .frame(maxWidth: .infinity, alignment: .leading)
                Image(systemName: "chevron.up.chevron.down")
                    .font(.system(size: 8, weight: .semibold))
                    .foregroundStyle(.tertiary)
            }
            .padding(.horizontal, 8)
            .frame(height: 26)
            .background(Color.secondary.opacity(0.08), in: RoundedRectangle(cornerRadius: 6, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 6, style: .continuous).strokeBorder(Color(nsColor: .separatorColor).opacity(0.5), lineWidth: 0.5))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(resolvedField?.name ?? value)
        .popover(isPresented: $isPresented, arrowEdge: .bottom) {
            OperandPickerPopover(
                side: side,
                currentValue: value,
                operatorSymbol: operatorSymbol,
                context: context,
                onOpenCalc: {
                    isPresented = false
                    DispatchQueue.main.async { onOpenCalc?() }
                },
                onSelect: { chosen in
                    onSelect(chosen)
                    isPresented = false
                }
            )
        }
    }
}

private struct OperandPickerPopover: View {
    @Environment(AppModel.self) private var model
    let side: OperandSide
    let currentValue: String
    let operatorSymbol: String
    let context: ConditionEditorContext
    let onOpenCalc: () -> Void
    let onSelect: (String) -> Void

    @State private var query = ""
    @State private var selectedCategory: ConditionFieldCategory? = nil
    @State private var hoveredId: String?
    @FocusState private var searchFocused: Bool

    private var candidateFields: [ConditionField] {
        if side == .flagOnly {
            return context.fields.filter { ConditionEditorContext.isFlagField($0) }
        }
        return context.fields
    }

    private var availableCategories: [ConditionFieldCategory] {
        var list: [ConditionFieldCategory] = []
        for f in candidateFields where !list.contains(f.category) {
            list.append(f.category)
        }
        return list
    }

    private var currentFieldName: String {
        switch side {
        case .left, .flagOnly: return currentValue
        case .right: return ConditionOperand.unwrapField(currentValue) ?? ""
        }
    }

    private var filteredFields: [ConditionField] {
        let trimmed = query.trimmingCharacters(in: .whitespacesAndNewlines)
        return candidateFields.filter { f in
            if trimmed.isEmpty, let cat = selectedCategory, f.category != cat {
                return false
            }
            guard !trimmed.isEmpty else { return true }
            return f.displayName.localizedCaseInsensitiveContains(trimmed)
                || f.name.localizedCaseInsensitiveContains(trimmed)
                || (f.classification?.localizedCaseInsensitiveContains(trimmed) ?? false)
        }
    }

    private var isArrayOp: Bool {
        side == .right && (operatorSymbol == "in" || operatorSymbol == "not in")
    }

    var body: some View {
        VStack(spacing: 0) {
            // 搜索框
            HStack(spacing: 6) {
                Image(systemName: "magnifyingglass")
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
                TextField("搜索字段 / 光环 / 技能 / 分类…", text: $query)
                    .textFieldStyle(.plain)
                    .font(.system(size: 12))
                    .focused($searchFocused)
                    .onSubmit {
                        if let first = filteredFields.first {
                            pickField(first)
                        }
                    }
                if !query.isEmpty {
                    Button { query = "" } label: {
                        Image(systemName: "xmark.circle.fill")
                            .font(.system(size: 11))
                            .foregroundStyle(.tertiary)
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 8)
            Divider()

            // 快捷操作栏（常数 / 计算公式 / 列表 / 原始表达式）
            if side != .flagOnly {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        quickChip(symbol: "number", title: "常数") {
                            onSelect("0")
                        }
                        if !isArrayOp {
                            quickChip(symbol: "function", title: "计算公式…") {
                                onOpenCalc()
                            }
                        }
                        quickChip(symbol: "chevron.left.forwardslash.chevron.right", title: "原始表达式") {
                            let bare = ConditionOperand.unwrapField(currentValue)
                                ?? ConditionOperand.unwrapCalc(currentValue)
                                ?? currentValue
                            onSelect(bare)
                        }
                        if isArrayOp {
                            ForEach(context.numberArrays) { arr in
                                quickChip(symbol: "list.number", title: "列表：\(arr.name)") {
                                    onSelect(arr.name)
                                }
                            }
                        }
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 6)
                }
                Divider()
            }

            // 分类筛选胶囊（搜索时自动跨全部分类匹配）
            if query.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && availableCategories.count > 1 {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 4) {
                        categoryPill(title: "全部", active: selectedCategory == nil) { selectedCategory = nil }
                        ForEach(availableCategories, id: \.self) { cat in
                            categoryPill(title: cat.rawValue, active: selectedCategory == cat) { selectedCategory = cat }
                        }
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 6)
                }
                Divider()
            }

            // 字段列表
            if filteredFields.isEmpty {
                Text("无匹配字段")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity, minHeight: 80)
            } else {
                ScrollViewReader { proxy in
                    ScrollView(.vertical, showsIndicators: true) {
                        LazyVStack(spacing: 1) {
                            ForEach(filteredFields) { field in
                                let isSelected = field.name == currentFieldName
                                let isHovered = hoveredId == field.id
                                Button {
                                    pickField(field)
                                } label: {
                                    HStack(spacing: 6) {
                                        Image(systemName: "checkmark")
                                            .font(.system(size: 10, weight: .semibold))
                                            .opacity(isSelected ? 1 : 0)
                                            .frame(width: 12)
                                        if let icon = iconForField(field) {
                                            Image(nsImage: icon)
                                                .resizable()
                                                .frame(width: 16, height: 16)
                                                .clipShape(RoundedRectangle(cornerRadius: 3))
                                        }
                                        Text(field.displayName)
                                            .font(.system(size: 12.5))
                                            .lineLimit(1)
                                            .truncationMode(.tail)
                                        Spacer(minLength: 6)
                                        Text(field.classification ?? field.category.rawValue)
                                            .font(.system(size: 10.5))
                                            .foregroundStyle(isHovered ? Color.white.opacity(0.85) : Color.secondary)
                                            .lineLimit(1)
                                    }
                                    .padding(.horizontal, 8)
                                    .frame(maxWidth: .infinity, minHeight: 26, alignment: .leading)
                                    .foregroundStyle(isHovered ? Color.white : Color.primary)
                                    .background(
                                        RoundedRectangle(cornerRadius: 5, style: .continuous)
                                            .fill(isHovered ? Color.accentColor : (isSelected ? Color.secondary.opacity(0.12) : Color.clear))
                                    )
                                    .contentShape(Rectangle())
                                }
                                .buttonStyle(.plain)
                                .onHover { inside in
                                    if inside { hoveredId = field.id }
                                    else if hoveredId == field.id { hoveredId = nil }
                                }
                                .id(field.id)
                            }
                        }
                        .padding(4)
                    }
                    .frame(height: 300)
                    .onAppear {
                        if !currentFieldName.isEmpty {
                            proxy.scrollTo(currentFieldName, anchor: .center)
                        }
                    }
                }
            }
        }
        .frame(width: 340)
        .onAppear {
            if let current = context.field(named: currentFieldName) {
                selectedCategory = current.category
            }
            searchFocused = true
        }
    }

    private func pickField(_ field: ConditionField) {
        switch side {
        case .left, .flagOnly:
            onSelect(field.name)
        case .right:
            onSelect(ConditionOperand.wrapField(field.name))
        }
    }

    private func iconForField(_ field: ConditionField) -> NSImage? {
        if let itemId = field.itemId, itemId > 0 { return model.iconCatalog.image(id: itemId, isItem: true) }
        if let spellId = field.spellId, spellId > 0 { return model.iconCatalog.image(id: spellId, isItem: false) }
        return nil
    }

    private func quickChip(symbol: String, title: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 4) {
                Image(systemName: symbol).font(.system(size: 10))
                Text(title).font(.system(size: 11, weight: .medium))
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 4)
            .background(Color.accentColor.opacity(0.12), in: Capsule())
            .foregroundStyle(Color.accentColor)
        }
        .buttonStyle(.plain)
    }

    private func categoryPill(title: String, active: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title)
                .font(.system(size: 11, weight: active ? .semibold : .regular))
                .padding(.horizontal, 8)
                .padding(.vertical, 3)
                .background(active ? Color.accentColor : Color.secondary.opacity(0.10), in: Capsule())
                .foregroundStyle(active ? Color.white : Color.primary)
        }
        .buttonStyle(.plain)
    }
}
