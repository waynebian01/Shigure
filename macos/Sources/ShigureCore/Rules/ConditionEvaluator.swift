import Foundation

/// 条件比较节点与缩进布尔树（全部满足 / 任意满足 / 非），支持文本 ⇄ 树双向互转。
public enum ConditionGroupKind: String, Sendable, CaseIterable, Codable {
    case all = "All"
    case any = "Any"
    case not = "Not"

    public var displayName: String {
        switch self {
        case .all: return "全部满足"
        case .any: return "任意满足"
        case .not: return "非"
        }
    }
}

public struct ConditionTerm: Sendable, Equatable, Identifiable {
    public var id = UUID()
    public var field: String
    public var op: String
    public var value: String

    public init(field: String = "", op: String = "==", value: String = "") {
        self.field = field
        self.op = op
        self.value = value
    }

    public static func == (lhs: ConditionTerm, rhs: ConditionTerm) -> Bool {
        lhs.field == rhs.field && lhs.op == rhs.op && lhs.value == rhs.value
    }

    public func format() -> String {
        let f = field.trimmed()
        let o = op.trimmed()
        let v = value.trimmed()
        if f.isEmpty { return "" }
        if o == "in" || o == "not in" {
            if v.hasPrefix("(") && v.hasSuffix(")") { return "\(f) \(o) \(v)" }
            if !v.contains(",") && !v.contains(" ") && !v.isEmpty && InvariantNumber.parseDouble(v) == nil {
                // 模块数组引用
                return "\(f) \(o) \(v)"
            }
            return "\(f) \(o) (\(v))"
        }
        return "\(f) \(o) \(v)"
    }
}

public indirect enum ConditionTreeNode: Sendable, Equatable, Identifiable {
    case term(ConditionTerm)
    case group(id: UUID = UUID(), kind: ConditionGroupKind, children: [ConditionTreeNode])

    public var id: UUID {
        switch self {
        case .term(let t): return t.id
        case .group(let id, _, _): return id
        }
    }

    public static func == (lhs: ConditionTreeNode, rhs: ConditionTreeNode) -> Bool {
        switch (lhs, rhs) {
        case (.term(let a), .term(let b)): return a == b
        case (.group(_, let ka, let ca), .group(_, let kb, let cb)): return ka == kb && ca == cb
        default: return false
        }
    }

    public func format(isRoot: Bool = true) -> String {
        switch self {
        case .term(let t):
            return t.format()
        case .group(_, let kind, let children):
            let parts = children.map { $0.format(isRoot: false) }.filter { !$0.isBlank }
            if parts.isEmpty { return "" }
            switch kind {
            case .not:
                let inner = parts[0]
                return "!(\(inner))"
            case .all:
                let joined = parts.joined(separator: " && ")
                return (!isRoot && parts.count > 1) ? "(\(joined))" : joined
            case .any:
                let joined = parts.joined(separator: " || ")
                return (!isRoot && parts.count > 1) ? "(\(joined))" : joined
            }
        }
    }
}

/// 辅助识别 `$field[...]` 与 `$calc[...]` 显式操作数。
public enum ConditionOperand {
    private static let fieldPrefix = "$field["
    private static let calcPrefix = "$calc["

    public static func wrapField(_ name: String) -> String { "\(fieldPrefix)\(name.trimmed())]" }
    public static func unwrapField(_ text: String?) -> String? {
        let s = text?.trimmed() ?? ""
        guard s.hasPrefix(fieldPrefix), s.hasSuffix("]") else { return nil }
        return String(s.dropFirst(fieldPrefix.count).dropLast()).trimmed()
    }

    public static func wrapCalc(_ expr: String) -> String { "\(calcPrefix)\(expr.trimmed())]" }
    public static func unwrapCalc(_ text: String?) -> String? {
        let s = text?.trimmed() ?? ""
        guard s.hasPrefix(calcPrefix), s.hasSuffix("]") else { return nil }
        return String(s.dropFirst(calcPrefix.count).dropLast()).trimmed()
    }

    public static func isRuleReference(_ field: String) -> Bool {
        let s = field.trimmed()
        guard s.hasPrefix("rule."), s.count > 5 else { return false }
        return s.dropFirst(5).allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "_" || $0 == "-") }
    }

    public static func ruleId(from field: String) -> String? {
        isRuleReference(field) ? String(field.trimmed().dropFirst(5)) : nil
    }

    public static func ruleField(id: String) -> String { "rule.\(id)" }
}

/// 模块条件语言求值器（完整对齐 Shigure-Forever 1.2.4.0）：
/// 支持 `&&`/`||`/`!`/`(...)`、`== != > >= < <= in not in`、模块数组、`$field[...]`、`$calc[...]`、
/// `rule.<id>` 规则引用、`timeline.any.*` 同槽存在量词、spellId/itemId 本地索引转换与 `始终命中`。
public enum ModuleConditionEvaluator {
    public struct EvalError: Error, CustomStringConvertible, Sendable {
        public let message: String
        public var description: String { message }
        public init(_ message: String) { self.message = message }
    }

    public typealias RuleReferenceResolver = (String) -> Result<Bool, EvalError>

    public static func evaluateRule(
        _ rule: ModuleRule,
        state: GameState,
        failedSpells: [Int: Int64]? = nil,
        spellIndices: [Int64: Int]? = nil,
        itemIndices: [Int64: Int]? = nil,
        insertItems: [Int: Int64]? = nil,
        module: ModuleDefinition? = nil
    ) -> Result<Bool, EvalError> {
        let numberArrays = module?.numberArrayMap() ?? [:]
        if !hasRuleReferences(rule.condition) {
            return evaluate(rule.condition, state: state, failedSpells: failedSpells,
                            spellIndices: spellIndices, itemIndices: itemIndices,
                            insertItems: insertItems, numberArrays: numberArrays)
        }

        // 构建无重复 ID 的规则表（重复 ID 禁止引用）
        var rulesById: [String: ModuleRule] = [:]
        var duplicateIds = Set<String>()
        if let module {
            for entry in ModuleApl.entries(of: module) {
                let rid = entry.rule.id
                if rulesById[rid] != nil { duplicateIds.insert(rid) }
                else { rulesById[rid] = entry.rule }
            }
            for dup in duplicateIds { rulesById.removeValue(forKey: dup) }
        }

        var visiting = Set<String>()
        func resolveRule(_ target: ModuleRule) -> Result<Bool, EvalError> {
            if !target.enabled { return .success(false) }
            guard visiting.insert(target.id).inserted else {
                return .failure(EvalError("规则引用存在循环。"))
            }
            defer { visiting.remove(target.id) }
            return evaluate(target.condition, state: state, failedSpells: failedSpells,
                            spellIndices: spellIndices, itemIndices: itemIndices,
                            insertItems: insertItems, numberArrays: numberArrays) { fieldName in
                guard let refId = ConditionOperand.ruleId(from: fieldName),
                      let targetRule = rulesById[refId] else {
                    return .failure(EvalError("引用的规则已删除、不存在或 ID 重复：\(fieldName)。"))
                }
                return resolveRule(targetRule)
            }
        }
        return resolveRule(rule)
    }

    public static func evaluate(
        _ condition: String?,
        state: GameState,
        failedSpells: [Int: Int64]? = nil,
        spellIndices: [Int64: Int]? = nil,
        itemIndices: [Int64: Int]? = nil,
        insertItems: [Int: Int64]? = nil,
        numberArrays: [String: Set<Int64>] = [:],
        ruleResolver: RuleReferenceResolver? = nil
    ) -> Result<Bool, EvalError> {
        let text = condition?.trimmed() ?? ""
        if text.isEmpty { return .success(true) }
        do {
            let ast = try parseAST(text)
            let usesAnyTimeline = astReferencesAnyTimeline(ast)
            let ctx = EvalContext(
                state: state,
                failedSpells: failedSpells,
                spellIndices: spellIndices,
                itemIndices: itemIndices,
                insertItems: insertItems,
                numberArrays: numberArrays,
                ruleResolver: ruleResolver
            )
            if !usesAnyTimeline {
                return .success(try evalNode(ast, ctx: ctx, timelineSlot: nil))
            }
            // timeline.any.*：寻找某个有效事件槽（1..5，spellID > 0）使整条条件成立；若无有效槽，槽=0 使普通或分支仍可独立命中。
            var activeSlots: [Int] = []
            for slot in 1...EncounterTimelineStateLayout.slotCount {
                if state.getInt(EncounterTimelineStateLayout.spellIdField(slot: slot)) > 0 {
                    activeSlots.append(slot)
                }
            }
            if activeSlots.isEmpty {
                return .success(try evalNode(ast, ctx: ctx, timelineSlot: 0))
            }
            for slot in activeSlots {
                if try evalNode(ast, ctx: ctx, timelineSlot: slot) { return .success(true) }
            }
            return .success(false)
        } catch let err as EvalError {
            return .failure(err)
        } catch {
            return .failure(EvalError("\(error)"))
        }
    }

    /// 提取条件表达式中引用的所有字段名（用于 DAG 依赖排序与规则引用环检测）。
    public static func referencedFields(_ condition: String?) -> [String] {
        let text = condition?.trimmed() ?? ""
        if text.isEmpty { return [] }
        guard let ast = try? parseAST(text) else { return [] }
        var out: [String] = []
        collectFields(ast, into: &out)
        return out
    }

    public static func hasRuleReferences(_ condition: String?) -> Bool {
        guard let text = condition, text.contains("rule.") else { return false }
        return referencedFields(text).contains { ConditionOperand.isRuleReference($0) }
    }

    /// 将条件文本解析为可视化缩进布尔树（供 ConditionEditorSheet 双向编辑）。
    public static func parseTree(_ condition: String?) throws -> ConditionTreeNode {
        let text = condition?.trimmed() ?? ""
        if text.isEmpty { return .group(kind: .all, children: []) }
        let ast = try parseAST(text)
        let node = astToTree(ast)
        if case .group = node { return node }
        return .group(kind: .all, children: [node])
    }

    // MARK: - 字段解析（供条件与公式共用）

    public static func resolveFieldValue(_ rawField: String, in state: GameState, timelineSlot: Int? = nil) -> StateValue? {
        let field = SpellFieldKey.stripRoot(rawField)
        if field.isEmpty { return nil }
        if field == BuiltinConditionFields.alwaysMatch { return .bool(true) }

        if EncounterTimelineStateLayout.isAnyField(field) {
            guard let slot = timelineSlot, (1...EncounterTimelineStateLayout.slotCount).contains(slot) else { return nil }
            let targetKey = field.equalsIgnoringCase(EncounterTimelineStateLayout.anyRemainingField)
                ? EncounterTimelineStateLayout.remainingField(slot: slot)
                : EncounterTimelineStateLayout.spellIdField(slot: slot)
            return state.getValue(targetKey)
        }

        // 动态单位、值名称、数量、公式/自定义动态值
        if let v = state.dynamicValues?[field] ?? nil { return v }
        if let c = state.dynamicCounts?[field] { return .int(c) }
        if let h = state.dynamicUnitHealth?[field] ?? nil { return h }
        if let u = state.dynamicUnits, u.keys.contains(field) {
            return .bool((u[field] ?? nil) != nil)
        }

        // 动态单位成员字段：`动态单位名.生命值` / `动态单位名.auras.123.value`
        if let dot = field.firstIndex(of: ".") {
            let prefix = String(field[..<dot])
            let rest = String(field[field.index(after: dot)...])
            if let u = state.dynamicUnits, u.keys.contains(prefix) {
                guard let slot = u[prefix] ?? nil, let member = state.group[slot] else { return nil }
                return member[rest] ?? nil
            }
        }

        return state.getValue(field)
    }

    // MARK: - 内部 AST & 解析器

    private indirect enum ASTNode {
        case or([ASTNode])
        case and([ASTNode])
        case not(ASTNode)
        case comparison(lhs: String, op: String, rhs: String)
        case bare(String)
    }

    private struct EvalContext {
        let state: GameState
        let failedSpells: [Int: Int64]?
        let spellIndices: [Int64: Int]?
        let itemIndices: [Int64: Int]?
        let insertItems: [Int: Int64]?
        let numberArrays: [String: Set<Int64>]
        let ruleResolver: RuleReferenceResolver?
    }

    private static func astReferencesAnyTimeline(_ node: ASTNode) -> Bool {
        switch node {
        case .or(let list), .and(let list): return list.contains { astReferencesAnyTimeline($0) }
        case .not(let inner): return astReferencesAnyTimeline(inner)
        case .bare(let f): return EncounterTimelineStateLayout.isAnyField(f)
        case .comparison(let lhs, _, let rhs):
            if EncounterTimelineStateLayout.isAnyField(lhs) || EncounterTimelineStateLayout.isAnyField(rhs) { return true }
            if let expr = ConditionOperand.unwrapCalc(lhs), FormulaEvaluator.referencedFields(expr).contains(where: EncounterTimelineStateLayout.isAnyField) { return true }
            if let expr = ConditionOperand.unwrapCalc(rhs), FormulaEvaluator.referencedFields(expr).contains(where: EncounterTimelineStateLayout.isAnyField) { return true }
            if let ref = ConditionOperand.unwrapField(rhs), EncounterTimelineStateLayout.isAnyField(ref) { return true }
            return false
        }
    }

    private static func collectFields(_ node: ASTNode, into out: inout [String]) {
        switch node {
        case .or(let list), .and(let list):
            for n in list { collectFields(n, into: &out) }
        case .not(let inner):
            collectFields(inner, into: &out)
        case .bare(let f):
            if !f.isEmpty { out.append(f) }
        case .comparison(let lhs, _, let rhs):
            if let expr = ConditionOperand.unwrapCalc(lhs) { out.append(contentsOf: FormulaEvaluator.referencedFields(expr)) }
            else if InvariantNumber.parseDouble(lhs) == nil && !lhs.isEmpty { out.append(lhs) }
            if let expr = ConditionOperand.unwrapCalc(rhs) { out.append(contentsOf: FormulaEvaluator.referencedFields(expr)) }
            else if let ref = ConditionOperand.unwrapField(rhs) { out.append(ref) }
        }
    }

    private static func astToTree(_ node: ASTNode) -> ConditionTreeNode {
        switch node {
        case .or(let list): return .group(kind: .any, children: list.map(astToTree))
        case .and(let list): return .group(kind: .all, children: list.map(astToTree))
        case .not(let inner): return .group(kind: .not, children: [astToTree(inner)])
        case .bare(let f): return .term(ConditionTerm(field: f, op: "==", value: "true"))
        case .comparison(let lhs, let op, let rhs): return .term(ConditionTerm(field: lhs, op: op, value: rhs))
        }
    }

    private static func evalNode(_ node: ASTNode, ctx: EvalContext, timelineSlot: Int?) throws -> Bool {
        switch node {
        case .or(let list):
            for child in list {
                if try evalNode(child, ctx: ctx, timelineSlot: timelineSlot) { return true }
            }
            return false
        case .and(let list):
            for child in list {
                if !(try evalNode(child, ctx: ctx, timelineSlot: timelineSlot)) { return false }
            }
            return true
        case .not(let inner):
            return !(try evalNode(inner, ctx: ctx, timelineSlot: timelineSlot))
        case .bare(let rawField):
            let f = rawField.trimmed()
            if f == BuiltinConditionFields.alwaysMatch { return true }
            if ConditionOperand.isRuleReference(f) {
                guard let resolver = ctx.ruleResolver else { return false }
                return try resolver(f).get()
            }
            let stripped = SpellFieldKey.stripRoot(f)
            if ModuleSpecialActions.isFailedSpell(stripped) {
                return ModuleSpecialActions.failedSpell(in: ctx.state, map: ctx.failedSpells) != nil
            }
            if ModuleSpecialActions.isFailedItem(stripped) {
                return ModuleSpecialActions.failedItem(in: ctx.state, map: ctx.insertItems) != nil
            }
            if let lit = parseBoolLiteral(f) { return lit }
            return resolveFieldValue(f, in: ctx.state, timelineSlot: timelineSlot)?.isTruthy ?? false
        case .comparison(let rawLhs, let op, let rawRhs):
            return try evalComparison(lhs: rawLhs, op: op, rhs: rawRhs, ctx: ctx, timelineSlot: timelineSlot)
        }
    }

    private static func evalComparison(lhs: String, op: String, rhs: String, ctx: EvalContext, timelineSlot: Int?) throws -> Bool {
        let lhsTrim = lhs.trimmed()
        let rhsTrim = rhs.trimmed()

        // 1. 规则引用比较（rule.<id> == true/false）
        if ConditionOperand.isRuleReference(lhsTrim) {
            guard let resolver = ctx.ruleResolver else { return false }
            let matched = try resolver(lhsTrim).get()
            guard let expected = parseBoolLiteral(rhsTrim) else { return false }
            return op == "!=" ? (matched != expected) : (op == "==" ? (matched == expected) : false)
        }

        // 2. 自动插入法术 / 自动插入物品 及 spellId / itemId 索引转换字段
        let strippedLhs = SpellFieldKey.stripRoot(lhsTrim)
        if ModuleSpecialActions.isFailedSpell(strippedLhs), ConditionOperand.unwrapCalc(lhsTrim) == nil {
            let active = ModuleSpecialActions.failedSpell(in: ctx.state, map: ctx.failedSpells)
            return evalResolvedId(active, op: op, rhs: rhsTrim, ctx: ctx)
        }
        if ModuleSpecialActions.isFailedItem(strippedLhs), ConditionOperand.unwrapCalc(lhsTrim) == nil {
            let active = ModuleSpecialActions.failedItem(in: ctx.state, map: ctx.insertItems)
            return evalResolvedId(active, op: op, rhs: rhsTrim, ctx: ctx)
        }
        if SpellIdConditionFields.contains(strippedLhs), ConditionOperand.unwrapCalc(lhsTrim) == nil {
            return evalIndexedField(strippedLhs, op: op, rhs: rhsTrim, ctx: ctx, isItem: false)
        }
        if ItemIdConditionFields.contains(strippedLhs), ConditionOperand.unwrapCalc(lhsTrim) == nil {
            return evalIndexedField(strippedLhs, op: op, rhs: rhsTrim, ctx: ctx, isItem: true)
        }

        // 3. 解析左值（$calc[...] / 常数 / 字段）
        let leftValue: StateValue?
        let isExplicitLeftField: Bool
        if let calcExpr = ConditionOperand.unwrapCalc(lhsTrim) {
            isExplicitLeftField = false
            switch FormulaEvaluator.evaluateDouble(calcExpr, state: ctx.state, fieldResolver: { resolveFieldValue($0, in: ctx.state, timelineSlot: timelineSlot) }) {
            case .success(let d): leftValue = .double(d)
            case .failure(let e): throw EvalError(e.message)
            }
        } else if let num = InvariantNumber.parseDouble(lhsTrim) {
            isExplicitLeftField = false
            leftValue = .double(num)
        } else {
            isExplicitLeftField = true
            leftValue = resolveFieldValue(lhsTrim, in: ctx.state, timelineSlot: timelineSlot)
        }

        // 4. in / not in（支持模块数组与括号列表）
        if op == "in" || op == "not in" {
            let isIn: Bool
            if !rhsTrim.hasPrefix("("), let set = ctx.numberArrays[rhsTrim] {
                guard let leftInt = leftValue?.int64Value else { return false }
                isIn = set.contains(leftInt)
            } else {
                let items = parseListItems(rhsTrim)
                guard let lv = leftValue else { return false }
                isIn = items.contains { itemMatches(lv, literal: $0) }
            }
            return op == "in" ? isIn : !isIn
        }

        // 5. 解析右值（$calc[...] / $field[...] / 字面量 / 隐式数字字段）
        let rightValue: StateValue?
        let isExplicitRightField: Bool
        if let calcExpr = ConditionOperand.unwrapCalc(rhsTrim) {
            isExplicitRightField = false
            switch FormulaEvaluator.evaluateDouble(calcExpr, state: ctx.state, fieldResolver: { resolveFieldValue($0, in: ctx.state, timelineSlot: timelineSlot) }) {
            case .success(let d): rightValue = .double(d)
            case .failure(let e): throw EvalError(e.message)
            }
        } else if let refField = ConditionOperand.unwrapField(rhsTrim) {
            isExplicitRightField = true
            rightValue = resolveFieldValue(refField, in: ctx.state, timelineSlot: timelineSlot)
        } else if isNullLiteral(rhsTrim) {
            if op == "==" { return leftValue == nil }
            if op == "!=" { return leftValue != nil }
            return false
        } else if let b = parseBoolLiteral(rhsTrim) {
            isExplicitRightField = false
            rightValue = .bool(b)
        } else if let num = InvariantNumber.parseDouble(rhsTrim) {
            isExplicitRightField = false
            rightValue = .double(num)
        } else if isQuotedString(rhsTrim) {
            isExplicitRightField = false
            rightValue = .string(unquote(rhsTrim))
        } else if let resolved = resolveFieldValue(rhsTrim, in: ctx.state, timelineSlot: timelineSlot), resolved.doubleValue != nil {
            isExplicitRightField = false
            rightValue = resolved
        } else {
            isExplicitRightField = false
            rightValue = .string(rhsTrim)
        }

        // 任一显式字段缺失：光环 .value 允许按 0 参与数字比较，其余缺失按不命中处理。
        var effLeft = leftValue
        if effLeft == nil && isExplicitLeftField && strippedLhs.hasSuffix(".\(SpellFieldKey.auraValue)") {
            effLeft = .int(0)
        }
        if isExplicitRightField && rightValue == nil { return false }
        guard let lv = effLeft, let rv = rightValue else { return false }

        // 布尔比较
        if case .bool(let lb) = lv, case .bool(let rb) = rv {
            if op == "==" { return lb == rb }
            if op == "!=" { return lb != rb }
            return false
        }
        if case .bool(let rb) = rv {
            let lb = lv.boolValue ?? lv.isTruthy
            if op == "==" { return lb == rb }
            if op == "!=" { return lb != rb }
            return false
        }
        // 数值比较
        if let ld = lv.doubleValue, let rd = rv.doubleValue {
            let eps = 1e-9
            switch op {
            case "==": return abs(ld - rd) <= eps
            case "!=": return abs(ld - rd) > eps
            case ">": return ld > rd + eps
            case ">=": return ld >= rd - eps
            case "<": return ld < rd - eps
            case "<=": return ld <= rd + eps
            default: return false
            }
        }
        // 字符串比较（大小写不敏感）
        let ls = lv.comparableText
        let rs = rv.comparableText
        if op == "==" { return ls.equalsIgnoringCase(rs) }
        if op == "!=" { return !ls.equalsIgnoringCase(rs) }
        return false
    }

    private static func evalResolvedId(_ active: Int64?, op: String, rhs: String, ctx: EvalContext) -> Bool {
        if op == "in" || op == "not in" {
            let ids: Set<Int64>
            if !rhs.hasPrefix("("), let set = ctx.numberArrays[rhs] {
                ids = set
            } else {
                ids = Set(parseListItems(rhs).compactMap { InvariantNumber.parseInt64($0) })
            }
            let hit = active.map { ids.contains($0) } ?? false
            return op == "in" ? hit : !hit
        }
        if let b = parseBoolLiteral(rhs) {
            let hasActive = active != nil
            return op == "==" ? (hasActive == b) : (op == "!=" ? (hasActive != b) : false)
        }
        guard let targetId = InvariantNumber.parseInt64(rhs) else { return false }
        let eq = (active ?? 0) == targetId
        return op == "==" ? eq : (op == "!=" ? !eq : false)
    }

    private static func evalIndexedField(_ field: String, op: String, rhs: String, ctx: EvalContext, isItem: Bool) -> Bool {
        let actualIndex = ctx.state.getInt(field)
        let indexMap = isItem ? ctx.itemIndices : ctx.spellIndices
        if op == "in" || op == "not in" {
            let ids: [Int64]
            if !rhs.hasPrefix("("), let set = ctx.numberArrays[rhs] {
                ids = Array(set)
            } else {
                ids = parseListItems(rhs).compactMap { InvariantNumber.parseInt64($0) }
            }
            let mappedIndices = Set(ids.compactMap { indexMap?[$0] })
            let hit = actualIndex > 0 && mappedIndices.contains(actualIndex)
            return op == "in" ? hit : !hit
        }
        guard let targetId = InvariantNumber.parseInt64(rhs) else { return false }
        if targetId == 0 {
            return op == "==" ? (actualIndex == 0) : (op == "!=" ? (actualIndex != 0) : false)
        }
        guard let expectedIndex = indexMap?[targetId] else { return false }
        switch op {
        case "==": return actualIndex == expectedIndex
        case "!=": return actualIndex != expectedIndex
        default: return false
        }
    }

    private static func parseListItems(_ rhs: String) -> [String] {
        var inner = rhs.trimmed()
        if inner.hasPrefix("(") && inner.hasSuffix(")") {
            inner = String(inner.dropFirst().dropLast())
        }
        return inner.split(separator: ",").map { unquote(String($0).trimmed()) }.filter { !$0.isEmpty }
    }

    private static func itemMatches(_ lv: StateValue, literal: String) -> Bool {
        if let ld = lv.doubleValue, let rd = InvariantNumber.parseDouble(literal) {
            return abs(ld - rd) <= 1e-9
        }
        return lv.comparableText.equalsIgnoringCase(literal)
    }

    private static func parseBoolLiteral(_ s: String) -> Bool? {
        switch s.lowercased() {
        case "true", "yes", "是": return true
        case "false", "no", "否": return false
        default: return nil
        }
    }

    private static func isNullLiteral(_ s: String) -> Bool {
        let l = s.lowercased()
        return l == "null" || l == "nil" || l == "空"
    }

    private static func isQuotedString(_ s: String) -> Bool {
        (s.hasPrefix("\"") && s.hasSuffix("\"") && s.count >= 2)
            || (s.hasPrefix("'") && s.hasSuffix("'") && s.count >= 2)
    }

    private static func unquote(_ s: String) -> String {
        isQuotedString(s) ? String(s.dropFirst().dropLast()) : s
    }

    // MARK: - 递归下降条件语法解析

    private static func parseAST(_ text: String) throws -> ASTNode {
        var parser = ConditionParser(Array(text))
        let node = try parser.parseOr()
        parser.skipWhitespace()
        if !parser.isEnd { throw EvalError("条件语法错误：无法解析剩余内容「\(String(parser.chars[parser.pos...]))」") }
        return node
    }

    private struct ConditionParser {
        let chars: [Character]
        var pos = 0

        init(_ chars: [Character]) { self.chars = chars }
        var isEnd: Bool { pos >= chars.count }
        var current: Character { isEnd ? "\0" : chars[pos] }

        mutating func parseOr() throws -> ASTNode {
            var items = [try parseAnd()]
            while true {
                skipWhitespace()
                if match("||") { items.append(try parseAnd()) }
                else { break }
            }
            return items.count == 1 ? items[0] : .or(items)
        }

        mutating func parseAnd() throws -> ASTNode {
            var items = [try parseUnary()]
            while true {
                skipWhitespace()
                if match("&&") { items.append(try parseUnary()) }
                else { break }
            }
            return items.count == 1 ? items[0] : .and(items)
        }

        mutating func parseUnary() throws -> ASTNode {
            skipWhitespace()
            if match("!") {
                skipWhitespace()
                if match("(") {
                    let inner = try parseOr()
                    skipWhitespace()
                    guard match(")") else { throw EvalError("条件缺少右括号。") }
                    return .not(inner)
                }
                return .not(try parseUnary())
            }
            if match("(") {
                let inner = try parseOr()
                skipWhitespace()
                guard match(")") else { throw EvalError("条件缺少右括号。") }
                return inner
            }
            return try parseAtom()
        }

        mutating func parseAtom() throws -> ASTNode {
            skipWhitespace()
            let lhs = try readOperand(stopBeforeOp: true)
            guard !lhs.isEmpty else { throw EvalError("条件缺少字段或操作数。") }
            skipWhitespace()
            if let op = matchOperator() {
                skipWhitespace()
                let rhs: String
                if op == "in" || op == "not in" {
                    rhs = try readListOrIdentifier()
                } else {
                    rhs = try readOperand(stopBeforeOp: false)
                }
                guard !rhs.isEmpty else { throw EvalError("条件运算符「\(op)」右侧缺少值。") }
                return .comparison(lhs: lhs, op: op, rhs: rhs)
            }
            return .bare(lhs)
        }

        mutating func matchOperator() -> String? {
            for op in ["==", "!=", ">=", "<=", ">", "<"] {
                if match(op) { return op }
            }
            if matchKeyword("not") {
                let saved = pos
                skipWhitespace()
                if matchKeyword("in") { return "not in" }
                pos = saved
            }
            if matchKeyword("in") { return "in" }
            return nil
        }

        mutating func matchKeyword(_ word: String) -> Bool {
            let target = Array(word.lowercased())
            guard pos + target.count <= chars.count else { return false }
            for i in 0..<target.count {
                if String(chars[pos + i]).lowercased() != String(target[i]) { return false }
            }
            let after = pos + target.count
            if after < chars.count && !chars[after].isWhitespace && chars[after] != "(" { return false }
            pos = after
            return true
        }

        mutating func readListOrIdentifier() throws -> String {
            skipWhitespace()
            if !isEnd && current == "(" {
                let start = pos
                var depth = 0
                var quote: Character? = nil
                while !isEnd {
                    let c = current
                    if let q = quote {
                        if c == "\\" && pos + 1 < chars.count { pos += 2; continue }
                        if c == q { quote = nil }
                    } else if c == "\"" || c == "'" {
                        quote = c
                    } else if c == "(" {
                        depth += 1
                    } else if c == ")" {
                        depth -= 1
                        if depth == 0 { pos += 1; return String(chars[start..<pos]) }
                    }
                    pos += 1
                }
                throw EvalError("列表缺少右括号。")
            }
            return try readOperand(stopBeforeOp: false)
        }

        mutating func readOperand(stopBeforeOp: Bool) throws -> String {
            skipWhitespace()
            if isEnd { return "" }
            // 引号字符串
            if current == "\"" || current == "'" {
                let quote = current
                let start = pos
                pos += 1
                while !isEnd {
                    if current == "\\" && pos + 1 < chars.count { pos += 2; continue }
                    if current == quote { pos += 1; return String(chars[start..<pos]) }
                    pos += 1
                }
                throw EvalError("字符串缺少结束引号。")
            }
            // $calc[...] 或 $field[...]（允许内部嵌套括号与空白）
            if peek("$calc[") || peek("$field[") {
                let start = pos
                var bracketDepth = 0
                var quote: Character? = nil
                while !isEnd {
                    let c = current
                    if let q = quote {
                        if c == "\\" && pos + 1 < chars.count { pos += 2; continue }
                        if c == q { quote = nil }
                    } else if c == "\"" || c == "'" {
                        quote = c
                    } else if c == "[" {
                        bracketDepth += 1
                    } else if c == "]" {
                        bracketDepth -= 1
                        if bracketDepth == 0 { pos += 1; return String(chars[start..<pos]) }
                    }
                    pos += 1
                }
                throw EvalError("表达式缺少右中括号。")
            }

            let start = pos
            var parenDepth = 0
            while !isEnd {
                let c = current
                if c == "(" {
                    parenDepth += 1
                    pos += 1
                    continue
                }
                if c == ")" {
                    if parenDepth > 0 { parenDepth -= 1; pos += 1; continue }
                    break
                }
                if parenDepth == 0 {
                    if peek("&&") || peek("||") { break }
                    if stopBeforeOp && (peek("==") || peek("!=") || peek(">=") || peek("<=") || c == ">" || c == "<") { break }
                    if c.isWhitespace {
                        // 允许字段名内部的空格仅在后方紧跟非逻辑/非运算符的文本（如「减益1 剩余时间」），遇到 && || in not in 比较符或 ) 时停止
                        var look = pos
                        while look < chars.count && chars[look].isWhitespace { look += 1 }
                        if look >= chars.count { break }
                        let restChar = chars[look]
                        if restChar == ")" || restChar == "&" || restChar == "|" || restChar == "=" || restChar == "!" || restChar == ">" || restChar == "<" {
                            break
                        }
                        if stopBeforeOp && (peekKeyword(at: look, "in") || peekKeyword(at: look, "not")) {
                            break
                        }
                    }
                }
                pos += 1
            }
            return String(chars[start..<pos]).trimmed()
        }

        private func peek(_ s: String) -> Bool {
            let target = Array(s)
            guard pos + target.count <= chars.count else { return false }
            for i in 0..<target.count where chars[pos + i] != target[i] { return false }
            return true
        }

        private func peekKeyword(at start: Int, _ word: String) -> Bool {
            let target = Array(word.lowercased())
            guard start + target.count <= chars.count else { return false }
            for i in 0..<target.count {
                if String(chars[start + i]).lowercased() != String(target[i]) { return false }
            }
            let after = start + target.count
            return after >= chars.count || chars[after].isWhitespace || chars[after] == "("
        }

        mutating func skipWhitespace() {
            while !isEnd && current.isWhitespace { pos += 1 }
        }

        mutating func match(_ s: String) -> Bool {
            guard peek(s) else { return false }
            pos += s.count
            return true
        }
    }
}
