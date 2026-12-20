import Foundation

// MARK: - 主逻辑 / 次逻辑结构与校验

public struct ModuleRuleEntry: Sendable {
    public let rule: ModuleRule
    public let logicId: String
    public let logicName: String
    public let localIndex: Int
    public let index: Int
    public let key: String
}

public enum ModuleApl {
    public static func isCall(_ rule: ModuleRule) -> Bool { ModuleSpecialActions.isCallSubLogic(rule.spell) }
    public static func isRun(_ rule: ModuleRule) -> Bool { ModuleSpecialActions.isRunSubLogic(rule.spell) }
    public static func isInvocation(_ rule: ModuleRule) -> Bool { isCall(rule) || isRun(rule) }

    public static func entries(of module: ModuleDefinition) -> [ModuleRuleEntry] {
        var result: [ModuleRuleEntry] = []
        var idx = 0
        for (i, rule) in module.rules.enumerated() {
            result.append(ModuleRuleEntry(rule: rule, logicId: "", logicName: "主逻辑", localIndex: i, index: idx, key: "\(module.id):\(i)"))
            idx += 1
        }
        for logic in module.subLogics {
            for (i, rule) in logic.rules.enumerated() {
                result.append(ModuleRuleEntry(rule: rule, logicId: logic.id, logicName: logic.name, localIndex: i, index: idx, key: "\(module.id):apl:\(logic.id):\(i)"))
                idx += 1
            }
        }
        return result
    }

    public static func callError(in module: ModuleDefinition, sourceId: String, targetId: String?) -> String? {
        guard let targetId, !targetId.isEmpty, module.subLogics.contains(where: { $0.id == targetId }) else {
            return "目标已删除或不存在"
        }
        if sourceId.isEmpty { return nil }
        var visited = Set<String>()
        var stack = [targetId]
        while let id = stack.popLast() {
            if id == sourceId { return "不允许自调或循环调用" }
            guard visited.insert(id).inserted else { continue }
            guard let logic = module.subLogics.first(where: { $0.id == id }) else { continue }
            for r in logic.rules where isInvocation(r) {
                if let tid = r.callTargetId, !tid.isEmpty { stack.append(tid) }
            }
        }
        return nil
    }

    public static func validationError(in module: ModuleDefinition) -> String? {
        var names: Set<String> = ["主逻辑"]
        var ids = Set<String>()
        for logic in module.subLogics {
            let trimmed = logic.name.trimmed()
            if trimmed.isEmpty || !names.insert(trimmed).inserted || logic.id.isBlank || !ids.insert(logic.id).inserted {
                return "次逻辑“\(logic.name)”的名称或 ID 为空、重复或使用了保留名称。"
            }
        }
        for entry in entries(of: module) where entry.rule.enabled && isInvocation(entry.rule) {
            if let err = callError(in: module, sourceId: entry.logicId, targetId: entry.rule.callTargetId) {
                return "\(entry.logicName)第 \(entry.localIndex + 1) 行：\(err)。"
            }
        }
        return nil
    }

    public static func reachableLogics(module: ModuleDefinition, state: GameState, keymap: any KeymapResolver) -> Set<String> {
        var reachable: Set<String> = [""]
        var stack: [(String, [ModuleRule])] = [("", module.rules)]
        while let (id, rules) = stack.popLast() {
            for rule in rules where rule.enabled && isInvocation(rule) {
                if callError(in: module, sourceId: id, targetId: rule.callTargetId) != nil { continue }
                let eval = ModuleConditionEvaluator.evaluateRule(
                    rule, state: state,
                    failedSpells: keymap.currentFailedSpells,
                    spellIndices: keymap.currentSpellIndices,
                    itemIndices: keymap.currentItemIndices,
                    insertItems: keymap.currentInsertItems,
                    module: module
                )
                guard case .success(true) = eval,
                      let tid = rule.callTargetId,
                      let target = module.subLogics.first(where: { $0.id == tid }) else { continue }
                if reachable.insert(target.id).inserted {
                    stack.append((target.id, target.rules))
                }
            }
        }
        return reachable
    }
}

public enum ModuleRuleReferences {
    public static func cycleError(in module: ModuleDefinition) -> String? {
        var rules: [String: ModuleRule] = [:]
        for entry in ModuleApl.entries(of: module) {
            if rules[entry.rule.id] != nil { return "规则 ID 重复，无法确定引用目标。" }
            rules[entry.rule.id] = entry.rule
        }
        var visiting = Set<String>()
        var done = Set<String>()
        func visit(_ id: String) -> Bool {
            if done.contains(id) { return false }
            if !visiting.insert(id).inserted { return true }
            if let rule = rules[id] {
                for ref in ModuleConditionEvaluator.referencedFields(rule.condition) {
                    if let targetId = ConditionOperand.ruleId(from: ref), rules[targetId] != nil, visit(targetId) {
                        return true
                    }
                }
            }
            visiting.remove(id)
            done.insert(id)
            return false
        }
        return rules.keys.contains(where: visit) ? "规则引用存在循环，请检查相关条件。" : nil
    }
}

// MARK: - 7 阶段 DAG 派生计算（Units / Counts / EnemyCounts / AverageHealth / Formulas / Custom）

public final class ModuleDerivedComputation: @unchecked Sendable {
    private final class Node: Hashable {
        let id = UUID()
        let names: [String]
        var unit: ModuleUnit?
        var count: ModuleCountField?
        var enemyCount: ModuleEnemyCountField?
        var average: ModuleAverageHealthField?
        var values: [ModuleValueAdjustment] = []
        var dependencies: Set<Node> = []
        var error: String?

        var isCustom: Bool { !values.isEmpty && values[0].isCustom && values[0].formula.isBlank }
        var filters: [ModuleCountConditionGroup] {
            unit?.filterGroups ?? count?.filterGroups ?? enemyCount?.filterGroups ?? average?.filterGroups ?? []
        }

        init(names: [String]) { self.names = names }
        static func == (lhs: Node, rhs: Node) -> Bool { lhs.id == rhs.id }
        func hash(into hasher: inout Hasher) { hasher.combine(id) }
    }

    private var nodes: [Node] = []
    private var ordered: [Node] = []
    private var producers: [String: Node] = [:]
    private var unitNodes: [String: Node] = [:]
    private let numberArrays: [String: Set<Int64>]

    public init(module: ModuleDefinition) {
        self.numberArrays = module.numberArrayMap()
        for unit in module.units {
            let names = Self.cleanNames([unit.name, unit.valueName])
            let node = Node(names: names)
            node.unit = unit
            add(node)
            if !unit.name.isBlank, unitNodes[unit.name] == nil { unitNodes[unit.name] = node }
        }
        for c in module.counts {
            let node = Node(names: Self.cleanNames([c.name]))
            node.count = c
            add(node)
        }
        for ec in module.enemyCounts {
            let node = Node(names: Self.cleanNames([ec.name]))
            node.enemyCount = ec
            add(node)
        }
        for avg in module.averageHealthFields {
            let node = Node(names: Self.cleanNames([avg.name]))
            node.average = avg
            add(node)
        }

        // 合并同名公式/自定义行（保留首次出现顺序）
        var groupedOrder: [String] = []
        var grouped: [String: [ModuleValueAdjustment]] = [:]
        for adj in module.valueAdjustments where adj.isCustom || adj.isFormula {
            let key = adj.field.trimmed()
            guard !key.isEmpty else { continue }
            if grouped[key] == nil { groupedOrder.append(key) }
            grouped[key, default: []].append(adj)
        }
        for key in groupedOrder {
            let list = grouped[key]!
            let node = Node(names: [key])
            node.values = list
            if node.isCustom && list.contains(where: { $0.isCustomNumeric != list[0].isCustomNumeric }) {
                node.error = "自定义字段“\(key)”的同名行不能混用布尔值和数值。"
            }
            add(node)
        }

        // 建立依赖边
        for node in nodes {
            for group in node.filters {
                for cond in group.conditions where cond.enabled && cond.valueKind == .stateField {
                    depend(node, on: cond.valueField ?? "")
                }
            }
            for val in node.values where val.enabled {
                for ref in ModuleConditionEvaluator.referencedFields(val.condition) { depend(node, on: ref) }
                for ref in FormulaEvaluator.referencedFields(val.formula) { depend(node, on: ref) }
            }
        }

        // 拓扑排序与环检测
        var visited = Set<Node>()
        var path: [Node] = []
        for node in nodes { visit(node, visited: &visited, path: &path) }
    }

    private static func cleanNames(_ raw: [String?]) -> [String] {
        var out: [String] = []
        for item in raw {
            let t = item?.trimmed() ?? ""
            if !t.isEmpty && !out.contains(t) { out.append(t) }
        }
        return out
    }

    private func add(_ node: Node) {
        guard !node.names.isEmpty else { return }
        nodes.append(node)
        for name in node.names {
            if let existing = producers[name] {
                let err = "计算字段“\(name)”名称重复。"
                node.error = err
                existing.error = err
            } else {
                producers[name] = node
            }
        }
    }

    private func producer(for reference: String) -> Node? {
        let name = SpellFieldKey.stripRoot(reference)
        if let exact = producers[name] { return exact }
        if let dot = name.firstIndex(of: ".") {
            let prefix = String(name[..<dot])
            if let u = unitNodes[prefix] { return u }
        }
        return nil
    }

    private func depend(_ node: Node, on reference: String) {
        guard let dep = producer(for: reference) else { return }
        if dep == node && node.isCustom { return }
        node.dependencies.insert(dep)
    }

    private func visit(_ node: Node, visited: inout Set<Node>, path: inout [Node]) {
        if visited.contains(node) { return }
        if let start = path.firstIndex(of: node) {
            let cycle = (path[start...] + [node]).map { $0.names[0] }.joined(separator: " → ")
            let err = "循环引用：\(cycle)"
            for n in path[start...] { n.error = err }
            return
        }
        path.append(node)
        for dep in node.dependencies {
            visit(dep, visited: &visited, path: &path)
            if let depErr = dep.error, node.error == nil {
                node.error = "依赖“\(dep.names[0])”不可用：\(depErr)"
            }
        }
        path.removeLast()
        visited.insert(node)
        ordered.append(node)
    }

    public func error(for reference: String) -> String? {
        producer(for: reference)?.error
    }

    public var allErrors: [String: String] {
        var map: [String: String] = [:]
        for n in nodes {
            if let err = n.error {
                for name in n.names { map[name] = err }
            }
        }
        return map
    }

    public func resolve(
        into state: inout GameState,
        spellIndices: [Int64: Int]? = nil,
        itemIndices: [Int64: Int]? = nil
    ) -> [String: String?] {
        var units: [String: String?] = [:]
        var unitValues: [String: StateValue?] = [:]
        var counts: [String: Int] = [:]
        var errors: [String: String] = [:]

        state.dynamicUnits = units
        state.dynamicUnitHealth = unitValues
        state.dynamicCounts = counts
        if state.dynamicValues == nil { state.dynamicValues = [:] }

        for node in ordered {
            var err = node.error
            for dep in node.dependencies where dep != node && dep.names.contains(where: { errors[$0] != nil }) {
                if err == nil { err = "依赖“\(dep.names[0])”本帧计算失败。" }
            }
            if err == nil {
                err = evaluate(node, state: &state, units: &units, unitValues: &unitValues, counts: &counts,
                               spellIndices: spellIndices, itemIndices: itemIndices)
                state.dynamicUnits = units
                state.dynamicUnitHealth = unitValues
                state.dynamicCounts = counts
            }
            if let err {
                for name in node.names { errors[name] = err }
            }
        }
        if errors.isEmpty {
            state.values.removeValue(forKey: "动态计算错误")
        } else {
            let joined = errors.sorted { $0.key < $1.key }.map { "\($0.key)：\($0.value)" }.joined(separator: "；")
            state.values["动态计算错误"] = .string(joined)
        }
        return units
    }

    private func evaluate(
        _ node: Node,
        state: inout GameState,
        units: inout [String: String?],
        unitValues: inout [String: StateValue?],
        counts: inout [String: Int],
        spellIndices: [Int64: Int]?,
        itemIndices: [Int64: Int]?
    ) -> String? {
        if let unit = node.unit {
            let slot = UnitSelector.resolve(unit, in: state, numberArrays: numberArrays)
            units[unit.name] = slot
            if let vn = unit.valueName, !vn.isBlank {
                unitValues[vn] = .some(UnitSelector.resolveValue(unit, slot: slot, in: state))
            }
            return nil
        }
        if let c = node.count {
            counts[c.name] = UnitSelector.resolve(c, in: state, numberArrays: numberArrays)
            return nil
        }
        if let ec = node.enemyCount {
            counts[ec.name] = UnitSelector.resolve(ec, in: state, numberArrays: numberArrays)
            return nil
        }
        if let avg = node.average {
            counts[avg.name] = UnitSelector.resolve(avg, in: state, numberArrays: numberArrays)
            return nil
        }
        // 公式或自定义字段
        if node.isCustom {
            let initial: StateValue = node.values[0].isCustomNumeric ? .int(0) : .bool(false)
            ModuleLogic.setDynamicValue(&state, field: node.names[0], value: initial)
        } else if !node.values.contains(where: \.enabled) {
            return "公式未启用。"
        }
        for row in node.values where row.enabled {
            let condRes = ModuleConditionEvaluator.evaluate(row.condition, state: state,
                                                            spellIndices: spellIndices, itemIndices: itemIndices,
                                                            numberArrays: numberArrays)
            let matched: Bool
            switch condRes {
            case .success(let m): matched = m
            case .failure(let e): return e.message
            }
            if !matched && !row.isConditionBoolean { continue }
            if node.isCustom {
                guard let opVal = row.parsedOperand() else { return "自定义数值必须是整数。" }
                if row.isCustomNumeric {
                    guard case .int = opVal else { return "自定义数值必须是整数。" }
                    ModuleLogic.setDynamicValue(&state, field: row.field, value: opVal)
                } else {
                    ModuleLogic.setDynamicValue(&state, field: row.field, value: .bool(matched))
                }
            } else {
                switch FormulaEvaluator.evaluateInt(row.formula, state: state) {
                case .success(let num):
                    let val: StateValue = FormulaEvaluator.isBooleanExpression(row.formula) ? .bool(num != 0) : .int(num)
                    ModuleLogic.setDynamicValue(&state, field: row.field, value: val)
                case .failure(let e):
                    return e.message
                }
            }
        }
        return nil
    }
}

// MARK: - 持续命中（MatchDelayMs）与延迟命中（HitDelayMs）追踪器

public final class RuleMatchTracker: @unchecked Sendable {
    private struct MatchState {
        var missedAt: Duration?
    }
    private var matches: [String: MatchState] = [:]
    public private(set) var lockedRuleKey: String?

    public init() {}

    public func apply(key: String, delayMs: Int?, matched: Bool, now: Duration) -> Bool {
        guard let delayMs, delayMs > 0 else {
            forget(key: key)
            return matched
        }
        if matched {
            matches[key] = MatchState(missedAt: nil)
            return true
        }
        guard let prev = matches[key] else { return false }
        let missedAt = prev.missedAt ?? now
        if now - missedAt >= .milliseconds(delayMs) {
            forget(key: key)
            return false
        }
        matches[key] = MatchState(missedAt: missedAt)
        return true
    }

    public func lock(key: String) {
        if matches[key] != nil { lockedRuleKey = key }
    }

    public func forget(key: String) {
        matches.removeValue(forKey: key)
        if lockedRuleKey == key { lockedRuleKey = nil }
    }

    public func clear() {
        matches.removeAll()
        lockedRuleKey = nil
    }
}

public final class RuleHitDelayTracker: @unchecked Sendable {
    private struct WaitState {
        var startedAt: Duration
        var delayMs: Int
    }
    private var waits: [String: WaitState] = [:]
    private var singleRules = Set<String>()
    private var capturing = false

    public private(set) var isSingleTrigger = false
    public var hasPending: Bool { isSingleTrigger ? !singleRules.isEmpty : !waits.isEmpty }

    public init() {}

    public func canEvaluate(key: String) -> Bool {
        !isSingleTrigger || capturing || singleRules.contains(key)
    }

    public func beginSingleTrigger() {
        clear()
        isSingleTrigger = true
        capturing = true
    }

    public func endEvaluation() { capturing = false }

    public func waitRemainingMs(key: String, delayMs: Int?, now: Duration) -> Int {
        if isSingleTrigger && capturing { singleRules.insert(key) }
        guard let delayMs, delayMs > 0 else { return 0 }
        let state = waits[key] ?? {
            let s = WaitState(startedAt: now, delayMs: delayMs)
            waits[key] = s
            return s
        }()
        let elapsed = now - state.startedAt
        let elapsedMs = Double(elapsed.components.seconds) * 1000.0 + Double(elapsed.components.attoseconds) / 1e15
        return Int(ceil(max(0.0, Double(state.delayMs) - elapsedMs)))
    }

    public func decisionSent(key: String, now: Duration) {
        if isSingleTrigger {
            forget(key: key)
        } else if var existing = waits[key] {
            existing.startedAt = now
            waits[key] = existing
        }
    }

    public func forget(key: String) {
        waits.removeValue(forKey: key)
        singleRules.remove(key)
    }

    public func clear() {
        waits.removeAll()
        singleRules.removeAll()
        isSingleTrigger = false
        capturing = false
    }
}

// MARK: - 决策与规则执行

public struct LogicDecision: Sendable, Equatable {
    public let hotkey: String?
    public let step: String
    public let unitInfo: [String: StateValue]
    public let moduleName: String?
    public let delayMs: Int
    public let rateLimitKey: String?
    public let logicDelayMs: Int

    public init(hotkey: String?, step: String, unitInfo: [String: StateValue], moduleName: String? = nil,
                delayMs: Int = 0, rateLimitKey: String? = nil, logicDelayMs: Int = 0) {
        self.hotkey = hotkey; self.step = step; self.unitInfo = unitInfo; self.moduleName = moduleName
        self.delayMs = delayMs; self.rateLimitKey = rateLimitKey; self.logicDelayMs = logicDelayMs
    }
}

public struct LogicEvaluation: Sendable, Equatable {
    public let moduleName: String?
    public let decisions: [LogicDecision]
    public let matchedModuleId: String?

    public var decision: LogicDecision? { decisions.last }
    public init(moduleName: String?, decisions: [LogicDecision], matchedModuleId: String? = nil) {
        self.moduleName = moduleName
        self.decisions = decisions
        self.matchedModuleId = matchedModuleId
    }
}

public enum ModuleLogic {
    public static func setDynamicValue(_ state: inout GameState, field: String, value: StateValue) {
        if state.dynamicValues == nil { state.dynamicValues = [:] }
        state.dynamicValues?[field] = .some(value)
    }

    /// 完整 7 阶段执行：初次调整 → DAG 派生计算 → 最终调整。
    @discardableResult
    public static func resolveDynamicFields(
        module: ModuleDefinition,
        state: inout GameState,
        spellIndices: [Int64: Int]? = nil,
        itemIndices: [Int64: Int]? = nil
    ) -> [String: String?] {
        let numberArrays = module.numberArrayMap()
        state.dynamicModuleId = module.id
        state.dynamicValues = [:]

        // 1. 初次调整（不能引用派生字段）
        applyAdjustments(module: module, adjustments: module.valueAdjustments.filter(\.isPreAdjustment),
                         state: &state, spellIndices: spellIndices, itemIndices: itemIndices, numberArrays: numberArrays)

        // 2. DAG 派生计算（Units / Counts / EnemyCounts / AverageHealth / Formulas / Custom）
        let dag = ModuleDerivedComputation(module: module)
        let units = dag.resolve(into: &state, spellIndices: spellIndices, itemIndices: itemIndices)

        // 3. 最终调整（可修改基础、派生与动态队友字段）
        applyAdjustments(module: module, adjustments: module.valueAdjustments.filter(\.isPostOnly),
                         state: &state, spellIndices: spellIndices, itemIndices: itemIndices, numberArrays: numberArrays)

        return units
    }

    private static func applyAdjustments(
        module: ModuleDefinition,
        adjustments: [ModuleValueAdjustment],
        state: inout GameState,
        spellIndices: [Int64: Int]?,
        itemIndices: [Int64: Int]?,
        numberArrays: [String: Set<Int64>]
    ) {
        for adj in adjustments where adj.enabled && !adj.field.isBlank {
            let condRes = ModuleConditionEvaluator.evaluate(adj.condition, state: state,
                                                            spellIndices: spellIndices, itemIndices: itemIndices,
                                                            numberArrays: numberArrays)
            guard case .success(let matched) = condRes else { continue }
            if !matched && !adj.isConditionBoolean { continue }
            if adj.teammateTarget != nil {
                TeammateValueAdjustment.apply(module: module, state: &state, adjustment: adj, matched: matched)
                continue
            }
            guard let operand = adj.parsedOperand() else { continue }
            let targetField = SpellFieldKey.stripRoot(adj.field)
            let op = adj.effectiveOperation
            let current = ModuleConditionEvaluator.resolveFieldValue(targetField, in: state)

            let updated: StateValue
            if op == "=" {
                updated = adj.isConditionBoolean ? .bool(matched) : operand
            } else if case .int(let delta) = operand, case .double(let d)? = current {
                updated = .double(op == "-" ? d - Double(delta) : d + Double(delta))
            } else if case .int(let delta) = operand, let curInt = current?.intValue {
                updated = .int(op == "-" ? curInt - delta : curInt + delta)
            } else {
                continue
            }

            // 写回对应存储槽
            if let rest = targetField.dropPrefixIgnoringCase("spells.") {
                state.spells[rest] = .some(updated)
            } else if let rest = targetField.dropPrefixIgnoringCase("auras.") {
                state.auras[rest] = .some(updated)
            } else if state.dynamicValues?[targetField] != nil {
                state.dynamicValues?[targetField] = .some(updated)
            } else if state.dynamicCounts?[targetField] != nil, let n = updated.intValue {
                state.dynamicCounts?[targetField] = n
            } else if state.dynamicUnitHealth?[targetField] != nil {
                state.dynamicUnitHealth?[targetField] = .some(updated)
            } else {
                state.values[targetField] = .some(updated)
            }
        }
    }

    public static func run(module: ModuleDefinition, state: inout GameState, keymap: any KeymapResolver) -> [LogicDecision] {
        runTracked(module: module, state: &state, keymap: keymap, matchTracker: nil, hitDelays: nil, now: .zero)
    }

    public static func runTracked(
        module: ModuleDefinition,
        state: inout GameState,
        keymap: any KeymapResolver,
        matchTracker: RuleMatchTracker?,
        hitDelays: RuleHitDelayTracker?,
        now: Duration
    ) -> [LogicDecision] {
        let unitSlots = resolveDynamicFields(module: module, state: &state,
                                             spellIndices: keymap.currentSpellIndices,
                                             itemIndices: keymap.currentItemIndices)
        var info = createInfo(module: module, state: state)
        var decisions: [LogicDecision] = []

        // 清理不可达次逻辑的延迟/锁定状态
        if matchTracker != nil || hitDelays != nil {
            let reachable = ModuleApl.reachableLogics(module: module, state: state, keymap: keymap)
            for entry in ModuleApl.entries(of: module) where !reachable.contains(entry.logicId) {
                matchTracker?.forget(key: entry.key)
                hitDelays?.forget(key: entry.key)
            }
        }

        let allEntries = ModuleApl.entries(of: module)
        var entryByPos: [String: ModuleRuleEntry] = [:]
        for e in allEntries { entryByPos["\(e.logicId)#\(e.localIndex)"] = e }

        var activeLogics: Set<String> = [""]

        @discardableResult
        func evaluateRules(_ rules: [ModuleRule], logicId: String, path: String) -> Bool {
            for (ruleIndex, rule) in rules.enumerated() {
                guard let entry = entryByPos["\(logicId)#\(ruleIndex)"] else { continue }
                let rateLimitKey = entry.key
                let isCall = ModuleApl.isInvocation(rule)
                info["所属逻辑"] = .string(entry.logicName)
                info["调用路径"] = .string(path)

                if !rule.enabled || (!isCall && hitDelays?.canEvaluate(key: rateLimitKey) == false) {
                    continue
                }
                if !isCall, let locked = matchTracker?.lockedRuleKey, locked != rateLimitKey {
                    continue
                }

                let eval = ModuleConditionEvaluator.evaluateRule(
                    rule, state: state,
                    failedSpells: keymap.currentFailedSpells,
                    spellIndices: keymap.currentSpellIndices,
                    itemIndices: keymap.currentItemIndices,
                    insertItems: keymap.currentInsertItems,
                    module: module
                )
                let rawMatched: Bool
                switch eval {
                case .success(let m):
                    rawMatched = m
                case .failure(let err):
                    info["条件错误"] = .string(err.message)
                    info["规则条件"] = .string(rule.condition)
                    addRuleInfo(&info, rule: rule, index: ruleIndex, hotkey: nil)
                    hitDelays?.clear()
                    decisions = [LogicDecision(hotkey: nil, step: "\(module.name): 条件错误", unitInfo: info, moduleName: module.name)]
                    return true
                }

                let matched = isCall
                    ? rawMatched
                    : (matchTracker?.apply(key: rateLimitKey, delayMs: rule.matchDelayMs, matched: rawMatched, now: now) ?? rawMatched)

                if !matched {
                    hitDelays?.forget(key: rateLimitKey)
                    continue
                }

                // 调用 / 运行次逻辑
                if isCall {
                    if let callErr = ModuleApl.callError(in: module, sourceId: logicId, targetId: rule.callTargetId)
                        ?? (activeLogics.contains(rule.callTargetId ?? "") ? "不允许循环调用" : nil) {
                        info["调用错误"] = .string(callErr)
                        info["动作技能"] = .string("\(ModuleApl.isRun(rule) ? "运行" : "调用")：\(rule.callTargetName ?? "")")
                        addRuleInfo(&info, rule: rule, index: ruleIndex, hotkey: nil)
                        decisions.append(LogicDecision(hotkey: nil, step: "\(module.name): 次逻辑调用错误", unitInfo: info, moduleName: module.name))
                        info.removeValue(forKey: "调用错误")
                        continue
                    }
                    guard let tid = rule.callTargetId, let targetLogic = module.subLogics.first(where: { $0.id == tid }) else { continue }
                    activeLogics.insert(targetLogic.id)
                    let stopped = evaluateRules(targetLogic.rules, logicId: targetLogic.id, path: "\(path) → \(targetLogic.name)")
                    activeLogics.remove(targetLogic.id)
                    if stopped || ModuleApl.isRun(rule) { return true }
                    continue
                }

                func lockMatchedRule() {
                    if let md = rule.matchDelayMs, md > 0, rule.continueLogic != true {
                        matchTracker?.lock(key: rateLimitKey)
                    }
                }

                func waitingForHitDelay(hotkey: String?) -> Bool {
                    let remaining = hitDelays?.waitRemainingMs(key: rateLimitKey, delayMs: rule.hitDelayMs, now: now) ?? 0
                    guard remaining > 0 else { return false }
                    addRuleInfo(&info, rule: rule, index: ruleIndex, hotkey: hotkey)
                    info["延迟命中剩余"] = .string("\(remaining)ms")
                    decisions.append(LogicDecision(hotkey: nil, step: "\(module.name): 延迟命中等待 (\(remaining)ms)",
                                                   unitInfo: info, moduleName: module.name))
                    return true
                }

                // 特殊动作：暂停
                if ModuleSpecialActions.isPauseSpell(rule.spell) {
                    lockMatchedRule()
                    if waitingForHitDelay(hotkey: nil) {
                        if rule.continueLogic != true { return true }
                        continue
                    }
                    hitDelays?.forget(key: rateLimitKey)
                    info["命中条件"] = .string(rule.condition.isBlank ? "始终" : rule.condition)
                    info["动作技能"] = .string(ModuleSpecialActions.pauseSpell)
                    info["动作按键"] = .string("-")
                    info["动作单位"] = .string("-")
                    addRuleInfo(&info, rule: rule, index: ruleIndex, hotkey: nil)
                    decisions.append(LogicDecision(hotkey: nil, step: "\(module.name): 暂停", unitInfo: info, moduleName: module.name))
                    return true
                }

                // 特殊动作：按键（直接发送录制按键，跳过 keymap）
                if ModuleSpecialActions.isKeyAction(rule.spell) {
                    let directKey = rule.hotkey.trimmed()
                    guard !directKey.isEmpty else { continue }
                    lockMatchedRule()
                    if waitingForHitDelay(hotkey: directKey) {
                        if rule.continueLogic != true { return true }
                        continue
                    }
                    info["命中条件"] = .string(rule.condition.isBlank ? "始终" : rule.condition)
                    info["动作技能"] = .string(ModuleSpecialActions.keyAction)
                    info["动作按键"] = .string(directKey)
                    info["动作单位"] = .string("-")
                    addRuleInfo(&info, rule: rule, index: ruleIndex, hotkey: directKey)
                    decisions.append(LogicDecision(hotkey: directKey, step: "\(module.name): 按键 \(directKey)",
                                                   unitInfo: info, moduleName: module.name,
                                                   delayMs: rule.delayMs ?? 0, rateLimitKey: rateLimitKey,
                                                   logicDelayMs: rule.logicDelayMs ?? 0))
                    if rule.continueLogic != true { return true }
                    continue
                }

                // 解析目标单位（静态或动态单位名）
                var resolvedUnit = rule.unit
                if let unitName = rule.unitName, !unitName.isBlank {
                    guard let slot = unitSlots[unitName] ?? nil else {
                        hitDelays?.forget(key: rateLimitKey)
                        continue
                    }
                    resolvedUnit = Int(slot) ?? 0
                }

                // 解析动作技能（自动插入法术 / 自动插入物品 / 一键法术 / 普通技能）
                var actionSpellId: Int64?
                var actionSpellName = rule.spell.trimmed()
                var isOneKey = false
                var isFailedItem = false

                if ModuleSpecialActions.isFailedSpell(rule.spell) {
                    guard let sid = ModuleSpecialActions.failedSpell(in: state, map: keymap.currentFailedSpells),
                          let name = keymap.currentSpellNames[sid] else {
                        hitDelays?.forget(key: rateLimitKey)
                        continue
                    }
                    actionSpellId = sid; actionSpellName = name
                } else if ModuleSpecialActions.isFailedItem(rule.spell) {
                    isFailedItem = true
                    guard let iid = ModuleSpecialActions.failedItem(in: state, map: keymap.currentInsertItems),
                          let name = keymap.currentItemNames[iid] else {
                        hitDelays?.forget(key: rateLimitKey)
                        continue
                    }
                    actionSpellId = iid; actionSpellName = name
                } else if ModuleSpecialActions.isOneKeySpell(rule.spell) {
                    isOneKey = true
                    guard let sid = ModuleSpecialActions.oneKeySpell(in: state, map: keymap.currentOneKeySpells),
                          let name = keymap.currentSpellNames[sid] else {
                        hitDelays?.forget(key: rateLimitKey)
                        continue
                    }
                    actionSpellId = sid; actionSpellName = name; resolvedUnit = ReservedUnit.none
                }

                var resolvedMacroCond = rule.macroCondition
                var hotkey: String?
                if !rule.hotkey.isBlank {
                    hotkey = rule.hotkey.trimmed()
                } else if let sid = actionSpellId, !isFailedItem {
                    hotkey = keymap.hotkey(unit: resolvedUnit, spellId: sid, macroCondition: resolvedMacroCond)
                } else {
                    hotkey = keymap.hotkey(unit: resolvedUnit, spell: actionSpellName, macroCondition: resolvedMacroCond)
                }

                if isOneKey && rule.hotkey.isBlank && (hotkey?.isBlank ?? true), let sid = actionSpellId {
                    if let fallback = keymap.hotkey(unit: ReservedUnit.none, spellId: sid, macroCondition: MacroConditionText.noChanneling) {
                        hotkey = fallback
                        resolvedUnit = ReservedUnit.none
                        resolvedMacroCond = MacroConditionText.noChanneling
                    }
                }

                guard let finalHotkey = hotkey, !finalHotkey.isBlank else {
                    hitDelays?.forget(key: rateLimitKey)
                    continue
                }

                lockMatchedRule()
                if waitingForHitDelay(hotkey: finalHotkey) {
                    if rule.continueLogic != true { return true }
                    continue
                }

                let stepText = rule.comment.isBlank
                    ? "\(module.name): \(actionSpellName.isEmpty ? finalHotkey : actionSpellName)"
                    : "\(module.name): \(rule.comment)"
                info["命中条件"] = .string(rule.condition.isBlank ? "始终" : rule.condition)
                info["动作技能"] = .string(actionSpellId.map { "\(actionSpellName) / \($0)" } ?? (actionSpellName.isEmpty ? "-" : actionSpellName))
                info["宏条件"] = .string(resolvedMacroCond.isBlank ? "-" : MacroConditionText.displayText(resolvedMacroCond))
                info["动作按键"] = .string(finalHotkey)
                info["动作单位"] = .string(rule.unitName.map { "\($0) → \(resolvedUnit ?? 0)" } ?? ReservedUnit.displayText(resolvedUnit ?? 0))
                addRuleInfo(&info, rule: rule, index: ruleIndex, hotkey: finalHotkey)

                decisions.append(LogicDecision(
                    hotkey: finalHotkey, step: stepText, unitInfo: info, moduleName: module.name,
                    delayMs: rule.delayMs ?? 0, rateLimitKey: rateLimitKey, logicDelayMs: rule.logicDelayMs ?? 0
                ))
                if rule.continueLogic != true { return true }
            }
            return false
        }

        _ = evaluateRules(module.rules, logicId: "", path: "主逻辑")
        hitDelays?.endEvaluation()
        if decisions.isEmpty {
            decisions.append(LogicDecision(hotkey: nil, step: "\(module.name): 无匹配规则", unitInfo: info, moduleName: module.name))
        }
        return decisions
    }

    private static func createInfo(module: ModuleDefinition, state: GameState) -> [String: StateValue] {
        var info: [String: StateValue] = [
            "当前模块": .string(module.name),
            "当前职业": .int(state.getInt("职业")),
            "当前专精": .int(state.getInt("专精"))
        ]
        if let err = state.getValue("动态计算错误") { info["动态计算错误"] = err }
        if let err = state.getValue("音量识别错误") { info["音量识别错误"] = err }
        return info
    }

    public static func requiresVolume(_ module: ModuleDefinition) -> Bool {
        func containsVolume(_ text: String?) -> Bool {
            guard let text, !text.isEmpty else { return false }
            return text.contains(BuiltinConditionFields.volumeRecognition)
        }
        if ModuleApl.entries(of: module).contains(where: { $0.rule.enabled && containsVolume($0.rule.condition) }) {
            return true
        }
        if module.valueAdjustments.contains(where: {
            $0.enabled && (containsVolume($0.condition) || containsVolume($0.formula) || containsVolume($0.field))
        }) {
            return true
        }
        let allGroups = module.units.flatMap(\.filterGroups)
            + module.counts.flatMap(\.filterGroups)
            + module.enemyCounts.flatMap(\.filterGroups)
            + module.averageHealthFields.flatMap(\.filterGroups)
        return allGroups.flatMap(\.conditions).contains {
            $0.enabled && containsVolume($0.valueField)
        }
    }

    private static func addRuleInfo(_ info: inout [String: StateValue], rule: ModuleRule, index: Int, hotkey: String?) {
        info["规则编号"] = .int(index + 1)
        if !rule.comment.isBlank { info["规则说明"] = .string(rule.comment) }
        if let d = rule.delayMs, d > 0 { info["动作延迟"] = .string("\(d)ms") }
        if let ld = rule.logicDelayMs, ld > 0 { info["逻辑延迟"] = .string("\(ld)ms") }
        if let hd = rule.hitDelayMs, hd > 0 { info["延迟命中"] = .string("\(hd)ms") }
        if let md = rule.matchDelayMs, md > 0 { info["持续命中"] = .string("\(md)ms") }
        if let hotkey { info["动作按键"] = .string(hotkey) }
    }
}

/// 顶层逻辑调度：匹配模块（显式选定 → 匹配默认模块 → Specificity 最高）或回退一键辅助。
public final class LogicRegistry: @unchecked Sendable {
    private let keymapService: KeymapService
    private let moduleStore: ModuleStore
    private let selectedModuleId: String?
    private let defaultModules: [DefaultModuleSelection]

    public init(keymapService: KeymapService, moduleStore: ModuleStore,
                selectedModuleId: String? = nil, defaultModules: [DefaultModuleSelection] = []) {
        self.keymapService = keymapService
        self.moduleStore = moduleStore
        self.selectedModuleId = selectedModuleId
        self.defaultModules = defaultModules
    }

    public func requiresVolume(classId: Int?, specId: Int?, state: GameState) -> Bool {
        let partyType = state.getInt("队伍类型")
        let heroTalent = state.getInt("英雄天赋")
        let chosenDefault = Self.selectDefaultModuleId(defaultModules: defaultModules, classId: classId, specId: specId,
                                                       partyType: partyType, heroTalent: heroTalent)
        let preferredId = (selectedModuleId?.isBlank == false) ? selectedModuleId : chosenDefault
        guard let module = moduleStore.findSelectedOrBestMatch(selectedModuleId: preferredId, classId: classId,
                                                               specId: specId, partyType: partyType, heroTalent: heroTalent) else {
            return false
        }
        return ModuleLogic.requiresVolume(module)
    }

    public func evaluate(classId: Int?, specId: Int?, specName: String?, state: inout GameState, runLogic: Bool) -> LogicEvaluation {
        evaluateTracked(classId: classId, specId: specId, specName: specName, state: &state, runLogic: runLogic,
                        matchTracker: nil, hitDelays: nil, now: .zero)
    }

    public func evaluateTracked(
        classId: Int?,
        specId: Int?,
        specName: String?,
        state: inout GameState,
        runLogic: Bool,
        matchTracker: RuleMatchTracker?,
        hitDelays: RuleHitDelayTracker?,
        now: Duration
    ) -> LogicEvaluation {
        let partyType = state.getInt("队伍类型")
        let heroTalent = state.getInt("英雄天赋")
        let keymap = keymapService.select(classId: classId, specId: specId)

        let chosenDefault = Self.selectDefaultModuleId(defaultModules: defaultModules, classId: classId, specId: specId,
                                                       partyType: partyType, heroTalent: heroTalent)
        let preferredId = (selectedModuleId?.isBlank == false) ? selectedModuleId : chosenDefault
        let module = moduleStore.findSelectedOrBestMatch(selectedModuleId: preferredId, classId: classId,
                                                         specId: specId, partyType: partyType, heroTalent: heroTalent)

        guard let module else {
            // 无匹配模块时回退一键辅助
            if runLogic && state.getInt("一键辅助") == 10,
               let hk = keymap.hotkey(unit: 0, spell: "一键辅助", macroCondition: "") {
                let decision = LogicDecision(hotkey: hk, step: "默认逻辑: 一键辅助", unitInfo: ["动作按键": .string(hk)], moduleName: nil)
                return LogicEvaluation(moduleName: nil, decisions: [decision], matchedModuleId: nil)
            }
            return LogicEvaluation(moduleName: nil, decisions: [LogicDecision(hotkey: nil, step: "无匹配模块", unitInfo: [:])], matchedModuleId: nil)
        }

        if !runLogic {
            _ = ModuleLogic.resolveDynamicFields(module: module, state: &state,
                                                 spellIndices: keymap.currentSpellIndices,
                                                 itemIndices: keymap.currentItemIndices)
            return LogicEvaluation(moduleName: module.name, decisions: [], matchedModuleId: module.id)
        }

        let decisions = ModuleLogic.runTracked(module: module, state: &state, keymap: keymap,
                                               matchTracker: matchTracker, hitDelays: hitDelays, now: now)
        return LogicEvaluation(moduleName: module.name, decisions: decisions, matchedModuleId: module.id)
    }

    public static func selectDefaultModuleId(
        defaultModules: [DefaultModuleSelection],
        classId: Int?,
        specId: Int?,
        partyType: Int?,
        heroTalent: Int?
    ) -> String? {
        var best: DefaultModuleSelection?
        for item in defaultModules where item.matches(classId: classId, specId: specId, partyType: partyType, heroTalent: heroTalent) {
            if let current = best {
                if item.specificity >= current.specificity { best = item }
            } else {
                best = item
            }
        }
        return best?.moduleId
    }
}
