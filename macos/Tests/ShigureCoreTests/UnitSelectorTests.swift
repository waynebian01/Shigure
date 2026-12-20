import Foundation
import Testing
@testable import ShigureCore

@Suite("动态单位、队友/敌人数量、平均血量与动态队友调整")
struct UnitSelectorTests {
    static func stateWithGroup(_ members: [Int: [String: StateValue?]], plates: [Int: [String: StateValue?]] = [:]) -> GameState {
        var s = GameState()
        for i in 1...40 {
            s.group[String(i)] = members[i] ?? ["生命值": .int(0), "职责": .int(0), "治疗吸收": .int(0), "魔法": .int(0), "auras.17.value": .int(0)]
        }
        for (slot, plate) in plates {
            s.nameplates[String(slot)] = plate
        }
        return s
    }

    static func member(hp: Int, role: Int = 3, magic: Int = 0, absorb: Int = 0, aura17: Int = 0) -> [String: StateValue?] {
        ["生命值": .int(hp), "职责": .int(role), "魔法": .int(magic), "治疗吸收": .int(absorb), "auras.17.value": .int(aura17)]
    }

    static func enemy(hp: Int, range: Int = 10, combat: Bool = true, threat: Int = 3, castSpell: Int = 0, aura99: Int = 0) -> [String: StateValue?] {
        [
            "存在": .bool(true),
            "生命值": .int(hp),
            "距离": .int(range),
            "战斗": .bool(combat),
            "仇恨值": .int(threat),
            "施法技能": .int(castSpell),
            "auras.99.value": .int(aura99)
        ]
    }

    @Test("动态队友单位：血量最低/最高、筛选条件组、光环与五类驱散")
    func dynamicUnitSelection() {
        let s = Self.stateWithGroup([
            1: Self.member(hp: 30, role: 0), // 无效职责
            2: Self.member(hp: 45, role: 3, magic: 4, aura17: 5),
            3: Self.member(hp: 60, role: 1, absorb: 25, aura17: 12),
            4: Self.member(hp: 85, role: 2, magic: 9, aura17: 0)
        ])

        // 血量最低且 < 80
        let lowUnit = ModuleUnit(
            name: "最低",
            valueName: "最低血",
            filterGroups: [ModuleCountConditionGroup(mode: .all, conditions: [
                ModuleCountCondition(field: .health, comparison: .lessThan, value: 80)
            ])],
            targetField: .health,
            selectionMode: .lowest
        )
        let slot = UnitSelector.resolve(lowUnit, in: s)
        #expect(slot == "2")
        #expect(UnitSelector.resolveValue(lowUnit, slot: slot, in: s) == .int(45))

        // 光环 17 剩余最久
        let auraUnit = ModuleUnit(
            name: "最久盾",
            filterGroups: [ModuleCountConditionGroup(mode: .all, conditions: [
                ModuleCountCondition(field: .aura, auraSpellId: 17, comparison: .greaterThan, value: 0)
            ])],
            targetField: .aura,
            selectionMode: .longest,
            targetAuraSpellId: 17
        )
        #expect(UnitSelector.resolve(auraUnit, in: s) == "3")

        // 魔法驱散最长
        let dispelUnit = ModuleUnit(
            name: "驱散目标",
            filterGroups: [],
            targetField: .dispelMagic,
            selectionMode: .longest
        )
        #expect(UnitSelector.resolve(dispelUnit, in: s) == "4")
    }

    @Test("队友数量、敌人数量与双目标平均血量")
    func countsAndAverageHealth() {
        let s = Self.stateWithGroup(
            [
                1: Self.member(hp: 40, role: 3),
                2: Self.member(hp: 60, role: 3),
                3: Self.member(hp: 100, role: 1),
                4: Self.member(hp: 20, role: 0) // 职责 0 跳过
            ],
            plates: [
                1: Self.enemy(hp: 30, range: 8, combat: true, castSpell: 555),
                2: Self.enemy(hp: 70, range: 8, combat: true, castSpell: 0),
                3: Self.enemy(hp: 50, range: 35, combat: true, castSpell: 555)
            ]
        )

        let lowAllies = ModuleCountField(
            name: "低血队友",
            filterGroups: [ModuleCountConditionGroup(mode: .all, conditions: [
                ModuleCountCondition(field: .health, comparison: .lessThan, value: 80)
            ])]
        )
        #expect(UnitSelector.resolve(lowAllies, in: s) == 2)

        let nearbyCastingEnemies = ModuleEnemyCountField(
            name: "近战施法敌数",
            filterGroups: [ModuleCountConditionGroup(mode: .all, conditions: [
                ModuleCountCondition(field: .range, comparison: .lessThanOrEqual, value: 10),
                ModuleCountCondition(field: .castSpell, comparison: .in, valueKind: .numberArray, valueField: "打断表")
            ])]
        )
        #expect(UnitSelector.resolve(nearbyCastingEnemies, in: s, numberArrays: ["打断表": [555]]) == 1)

        let avgAllies = ModuleAverageHealthField(name: "队友均血", target: .allies)
        #expect(UnitSelector.resolve(avgAllies, in: s) == 67) // (40+60+100)/3 = 66.67 -> 67

        let avgNearEnemies = ModuleAverageHealthField(
            name: "近敌均血",
            target: .enemies,
            filterGroups: [ModuleCountConditionGroup(mode: .all, conditions: [
                ModuleCountCondition(field: .range, comparison: .lessThanOrEqual, value: 10)
            ])]
        )
        #expect(UnitSelector.resolve(avgNearEnemies, in: s) == 50) // (30+70)/2 = 50
    }

    @Test("动态队友数值调整（Slot / StateField / DynamicUnit）")
    func teammateAdjustment() {
        var s = Self.stateWithGroup([
            1: Self.member(hp: 50, role: 3),
            2: Self.member(hp: 80, role: 2)
        ])
        s.dynamicUnits = ["最低": "1"]
        let adj = ModuleValueAdjustment(
            enabled: true,
            condition: "",
            field: "生命值",
            operation: "+",
            value: "15",
            teammateTarget: ModuleTeammateTarget(kind: .dynamicUnit, unitName: "最低")
        )
        TeammateValueAdjustment.apply(module: ModuleDefinition(), state: &s, adjustment: adj, matched: true)
        #expect(s.group["1"]?["生命值"] == .int(65))
        #expect(s.group["2"]?["生命值"] == .int(80))
    }

    @Test("摘要描述文本")
    func summaryText() {
        let unit = ModuleUnit(
            name: "最低",
            filterGroups: [ModuleCountConditionGroup(mode: .all, conditions: [
                ModuleCountCondition(field: .health, comparison: .lessThan, value: 80)
            ])],
            targetField: .health,
            selectionMode: .lowest
        )
        let desc = UnitSelector.describe(unit)
        #expect(desc.contains("生命值"))
        #expect(desc.contains("最低"))
    }
}
