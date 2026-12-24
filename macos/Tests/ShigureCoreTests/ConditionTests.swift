import Foundation
import Testing
@testable import ShigureCore

@Suite("条件语言与 v1.2.4.1 扩展")
struct ConditionTests {
    static func state(
        _ values: [String: StateValue] = [:],
        spells: [String: StateValue] = [:],
        auras: [String: StateValue] = [:],
        group: [String: [String: StateValue?]] = [:]
    ) -> GameState {
        var s = GameState()
        for (k, v) in values { s.setValue(k, v) }
        for (k, v) in spells { s.setSpell(k, v) }
        for (k, v) in auras { s.setAura(k, v) }
        s.group = group
        return s
    }

    static func matched(
        _ expr: String,
        _ state: GameState,
        failedSpells: [Int: Int64]? = nil,
        spellIndices: [Int64: Int]? = nil,
        itemIndices: [Int64: Int]? = nil,
        insertItems: [Int: Int64]? = nil,
        numberArrays: [String: Set<Int64>] = [:]
    ) -> Bool? {
        switch ModuleConditionEvaluator.evaluate(
            expr,
            state: state,
            failedSpells: failedSpells,
            spellIndices: spellIndices,
            itemIndices: itemIndices,
            insertItems: insertItems,
            numberArrays: numberArrays
        ) {
        case .success(let m): return m
        case .failure: return nil
        }
    }

    @Test("比较运算符与数值")
    func comparisons() {
        let s = Self.state(["生命值": .int(45), "战斗时间": .int(0), "名字": .string("Abc")])
        #expect(Self.matched("生命值 < 50", s) == true)
        #expect(Self.matched("生命值 <= 45", s) == true)
        #expect(Self.matched("生命值 > 45", s) == false)
        #expect(Self.matched("生命值 >= 46", s) == false)
        #expect(Self.matched("生命值 == 45", s) == true)
        #expect(Self.matched("生命值 != 45", s) == false)
        #expect(Self.matched("战斗时间 > 0", s) == false)
        #expect(Self.matched("名字 == 'abc'", s) == true)
        #expect(Self.matched("名字 > 1", s) == false)
        #expect(Self.matched("不存在 < 50", s) == false)
        #expect(Self.matched("不存在 == 空", s) == true)
    }

    @Test("&&、||、! 与括号嵌套优先级")
    func precedenceAndParens() {
        let s = Self.state(["a": .int(1), "b": .int(0), "c": .int(1)])
        #expect(Self.matched("a == 1 && b == 1 || c == 1", s) == true)
        #expect(Self.matched("a == 1 && (b == 1 || c == 1)", s) == true)
        #expect(Self.matched("!(a == 1 && b == 1)", s) == true)
        #expect(Self.matched("!(a == 1 && c == 1)", s) == false)
        #expect(Self.matched("a == 0 || b == 0 && c == 0", s) == false)
        #expect(Self.matched("   ", s) == true)
        #expect(Self.matched("", s) == true)
        #expect(Self.matched("始终命中", s) == true)
    }

    @Test("裸布尔与字面量转换")
    func booleans() {
        let s = Self.state(["移动": .bool(true), "静止": .bool(false), "零": .int(0), "字符串零": .string("0"), "假串": .string("false")])
        #expect(Self.matched("移动", s) == true)
        #expect(Self.matched("!移动", s) == false)
        #expect(Self.matched("静止", s) == false)
        #expect(Self.matched("!零", s) == true)
        #expect(Self.matched("字符串零", s) == false)
        #expect(Self.matched("假串", s) == false)
        #expect(Self.matched("移动 == true", s) == true)
        #expect(Self.matched("移动 == 是", s) == true)
        #expect(Self.matched("静止 == 否", s) == true)
        #expect(Self.matched("移动 == 1", s) == true)
    }

    @Test("in / not in 字面量列表与模块数组")
    func inListsAndArrays() {
        let s = Self.state(["目标类型": .int(2), "职业": .int(4), "目标施法": .int(12345)])
        let arrays: [String: Set<Int64>] = ["可打断": [12345, 67890]]
        #expect(Self.matched("目标类型 in (1, 2)", s) == true)
        #expect(Self.matched("目标类型 not in (1, 2)", s) == false)
        #expect(Self.matched("职业 NOT IN (1)", s) == true)
        #expect(Self.matched("目标施法 in 可打断", s, numberArrays: arrays) == true)
        #expect(Self.matched("目标施法 not in 可打断", s, numberArrays: arrays) == false)
        #expect(Self.matched("目标施法 in 未定义数组", s, numberArrays: arrays) == false)
    }

    @Test("$field[...] 与 $calc[...] 操作数")
    func fieldAndCalcOperands() {
        let s = Self.state(["生命值": .int(45), "阈值": .int(50), "急速": .int(20)])
        #expect(Self.matched("生命值 < $field[阈值]", s) == true)
        #expect(Self.matched("生命值 >= $field[阈值]", s) == false)
        #expect(Self.matched("$calc[生命值 + 10] > $field[阈值]", s) == true)
        #expect(Self.matched("生命值 < $calc[阈值 - 10]", s) == false)
        #expect(Self.matched("$calc[生命值 * 2] == $calc[阈值 + 40]", s) == true)
    }

    @Test("timeline.any.* 同槽存在量词")
    func timelineAnyQuantifier() {
        let s = Self.state([
            EncounterTimelineStateLayout.spellIdField(slot: 1): .int(1001),
            EncounterTimelineStateLayout.remainingField(slot: 1): .double(15.0),
            EncounterTimelineStateLayout.spellIdField(slot: 2): .int(2002),
            EncounterTimelineStateLayout.remainingField(slot: 2): .double(3.5)
        ])
        // 同槽同时满足 2002 且剩余 < 5 -> true
        #expect(Self.matched("timeline.any.spellID == 2002 && timeline.any.remaining < 5", s) == true)
        // 1001 的剩余时间是 15，没有任何单个槽位同时满足 1001 且剩余 < 5 -> false
        #expect(Self.matched("timeline.any.spellID == 1001 && timeline.any.remaining < 5", s) == false)
    }

    @Test("rule.<id> 规则引用与循环保护")
    func ruleReferences() {
        let s = Self.state(["生命值": .int(30)])
        var m = ModuleDefinition.createDefault(name: "引用测试")
        let r1 = ModuleRule(id: "r1", enabled: true, condition: "生命值 < 50", spell: "真言术：盾")
        let r2 = ModuleRule(id: "r2", enabled: true, condition: "rule.r1 == true", spell: "苦修")
        let rDisabled = ModuleRule(id: "r3", enabled: false, condition: "生命值 < 50", spell: "x")
        let r4 = ModuleRule(id: "r4", enabled: true, condition: "rule.r3 == true", spell: "y")
        m.rules = [r1, r2, rDisabled, r4]

        #expect((try? ModuleConditionEvaluator.evaluateRule(r2, state: s, module: m).get()) == true)
        #expect((try? ModuleConditionEvaluator.evaluateRule(r4, state: s, module: m).get()) == false, "禁用的目标规则视为 false")

        // 循环引用检测
        let c1 = ModuleRule(id: "c1", enabled: true, condition: "rule.c2 == true", spell: "a")
        let c2 = ModuleRule(id: "c2", enabled: true, condition: "rule.c1 == true", spell: "b")
        m.rules = [c1, c2]
        #expect(ModuleRuleReferences.cycleError(in: m) != nil)
        if case .failure = ModuleConditionEvaluator.evaluateRule(c1, state: s, module: m) {
            // expected
        } else {
            Issue.record("循环引用应返回错误")
        }
    }

    @Test("结构化字段缺失 → false")
    func structuredMissing() {
        let s = Self.state(spells: ["633.cooldown": .int(0)], auras: ["player.1.value": .int(5)])
        #expect(Self.matched("spells.633.cooldown == 0", s) == true)
        #expect(Self.matched("spells.999.cooldown == 0", s) == false)
        #expect(Self.matched("spells.999.cooldown != 0", s) == false)
        #expect(Self.matched("auras.player.1.value > 0", s) == true)
        #expect(Self.matched("auras.target.harmful.2.value > 0", s) == false)
    }

    @Test("spellId 与自动插入法术/物品")
    func spellIdAndAutoInsert() {
        var st = Self.state(["一键辅助": .int(12), "插入法术": .int(2), "插入物品": .int(1), "治疗石": .int(0)], spells: ["47540.cooldown": .int(0)])
        st.itemIds = ["治疗石": 5512]
        #expect(Self.matched("一键辅助 == 8122", st, spellIndices: [8122: 12]) == true)
        #expect(Self.matched("自动插入法术", st, failedSpells: [2: 47540]) == true)
        #expect(Self.matched("自动插入法术 == 47540", st, failedSpells: [2: 47540]) == true)
        #expect(Self.matched("自动插入物品 == 5512", st, insertItems: [1: 5512]) == true)
    }

    @Test("布尔树解析与格式化 round-trip")
    func treeRoundTrip() throws {
        let text = "(生命值 < 50 && spells.633.cooldown == 0) || !(移动 == true)"
        let tree = try ModuleConditionEvaluator.parseTree(text)
        let formatted = tree.format()
        let reparsed = try ModuleConditionEvaluator.parseTree(formatted)
        #expect(reparsed == tree)
    }
}

@Suite("公式")
struct FormulaTests {
    static let state: GameState = {
        var s = GameState()
        s.setValue("生命值", .int(45))
        s.setValue("法力值", .int(80))
        s.setSpell("633.cooldown", .int(3))
        s.dynamicCounts = ["人数": 4]
        return s
    }()

    static func eval(_ expr: String) -> Int? {
        if case .success(let v) = FormulaEvaluator.evaluateInt(expr, state: state) { return v }
        return nil
    }

    static func error(_ expr: String) -> String? {
        if case .failure(let e) = FormulaEvaluator.evaluateInt(expr, state: state) { return e.message }
        return nil
    }

    @Test("算术、优先级、括号、一元与 $field[...]")
    func arithmetic() {
        #expect(Self.eval("1 + 2 * 3") == 7)
        #expect(Self.eval("(1 + 2) * 3") == 9)
        #expect(Self.eval("-生命值 + 100") == 55)
        #expect(Self.eval("+法力值 / 2") == 40)
        #expect(Self.eval("7 / 2") == 3)
        #expect(Self.eval("-7 / 2") == -3)
        #expect(Self.eval("spells.633.cooldown * 人数") == 12)
        #expect(Self.eval("$field[生命值] + $field[法力值]") == 125)
    }

    @Test("函数：银行家舍入、截断、floor/ceil/min/max")
    func functions() {
        #expect(Self.eval("round(2.5)") == 2)
        #expect(Self.eval("round(3.5)") == 4)
        #expect(Self.eval("round(-2.5)") == -2)
        #expect(Self.eval("int(2.9)") == 2)
        #expect(Self.eval("int(-2.9)") == -2)
        #expect(Self.eval("floor(-2.1)") == -3)
        #expect(Self.eval("ceil(2.1)") == 3)
        #expect(Self.eval("min(3, 1, 2)") == 1)
        #expect(Self.eval("MAX(生命值, 法力值)") == 80)
    }

    @Test("注释、赋值拆分（不误拆 ==）与错误")
    func misc() {
        #expect(Self.eval("生命值 + 1 # 注释") == 46)
        #expect(Self.eval("阈值 = 生命值 + 5") == 50)
        let split = FormulaEvaluator.splitAssignment("阈值 = 生命值 + 5")
        #expect(split?.field == "阈值" && split?.formula == "生命值 + 5")
        #expect(FormulaEvaluator.splitAssignment("生命值 + 5") == nil)
        #expect(FormulaEvaluator.splitAssignment("生命值 == 45") == nil)
        #expect(Self.error("") != nil)
        #expect(Self.error("1 / 0") != nil)
        #expect(Self.eval("不存在 + 1") == 1, "缺失字段按 0 参与计算")
        #expect(Self.error("abs(1)") != nil)
        #expect(Self.error("1 +") != nil)
        #expect(Self.error("(1") != nil)
    }
}
