import Foundation
import Testing
@testable import ShigureCore

@Suite("模块模型 v1.2.4.0、DAG 计算、APL、延迟追踪与依赖快照")
struct ModuleTests {
    @Test("v1.2.4.0 全字段 JSON 解码 → 规范化 → 编码 round-trip")
    func roundTrip() throws {
        var module = ModuleDefinition.createDefault(name: "戒律测试")
        module.author = "作者"
        module.recommendedTalent = "天赋串"
        module.match = ModuleMatch(classId: 5, specId: 1, partyType: "46", heroTalent: 1)
        module.numberArrays = [ModuleNumberArray(name: "打断表", numbers: [1001, 2002], kind: .spell)]
        module.units = [
            ModuleUnit(
                name: "最低",
                valueName: "最低血",
                filterGroups: [ModuleCountConditionGroup(mode: .all, conditions: [
                    ModuleCountCondition(field: .health, comparison: .lessThan, value: 80)
                ])],
                targetField: .health,
                selectionMode: .lowest
            )
        ]
        module.counts = [ModuleCountField(name: "低血队友", filterGroups: [])]
        module.enemyCounts = [ModuleEnemyCountField(name: "近战敌人", filterGroups: [])]
        module.averageHealthFields = [ModuleAverageHealthField(name: "队友均血", target: .allies, filterGroups: [])]
        module.valueAdjustments = [
            ModuleValueAdjustment(condition: "生命值 < 50", field: "阈值", operation: "=", value: "10", isCustom: true, isCustomNumeric: true),
            ModuleValueAdjustment(field: "计算值", formula: "阈值 + 5"),
            ModuleValueAdjustment(condition: "移动", field: "最低血", operation: "-", value: "5", isPostAdjustment: true)
        ]
        let sub = ModuleSubLogic(id: "sub1", name: "爆发", rules: [
            ModuleRule(id: "sr1", condition: "生命值 < 80", hitDelayMs: 200, matchDelayMs: 300, spell: "苦修")
        ])
        module.subLogics = [sub]
        module.rules = [
            ModuleRule(id: "r1", condition: "战斗时间 > 5", spell: ModuleSpecialActions.callSubLogic, callTargetId: "sub1", callTargetName: "爆发"),
            ModuleRule(id: "r2", condition: "生命值 < 40", spell: ModuleSpecialActions.keyAction, hotkey: "CMD-F1")
        ]

        let encoded = ModuleJSON.encodeText(module)
        var decoded = try ModuleJSON.decode(text: encoded)
        ModuleNormalizer.normalize(&decoded)
        #expect(decoded == module)
        #expect(decoded.hasCompatibleVersion)
        #expect(decoded.subLogics.count == 1)
        #expect(decoded.rules[1].hotkey == "CMD-F1")
    }

    @Test("DAG 拓扑计算与循环依赖检测")
    func dagDerivedComputation() {
        var m = ModuleDefinition.createDefault(name: "DAG")
        // 故意打乱顺序：公式 B 依赖自定义 A，自定义 A 依赖队友数量 C
        m.valueAdjustments = [
            ModuleValueAdjustment(field: "B", formula: "A * 2"),
            ModuleValueAdjustment(condition: "C >= 2", field: "A", operation: "=", value: "10", isCustom: true, isCustomNumeric: true),
            ModuleValueAdjustment(condition: "B == 20", field: "最终标志", operation: "=", value: "true", isPostAdjustment: true)
        ]
        m.counts = [ModuleCountField(name: "C", filterGroups: [
            ModuleCountConditionGroup(mode: .all, conditions: [
                ModuleCountCondition(field: .health, comparison: .lessThan, value: 80)
            ])
        ])]

        var state = GameState()
        state.group["1"] = ["生命值": .int(50), "职责": .int(3)]
        state.group["2"] = ["生命值": .int(60), "职责": .int(3)]

        let keymap = KeymapSelection.make(entries: [])
        _ = ModuleLogic.run(module: m, state: &state, keymap: keymap)
        #expect(state.dynamicCounts?["C"] == 2)
        #expect(state.dynamicValues?["A"] == .int(10))
        #expect(state.dynamicValues?["B"] == .int(20))
        #expect(state.values["最终标志"] == .bool(true))

        // 循环检测：X = Y + 1, Y = X + 1
        var cyclic = ModuleDefinition.createDefault(name: "Cyclic")
        cyclic.valueAdjustments = [
            ModuleValueAdjustment(field: "X", formula: "Y + 1"),
            ModuleValueAdjustment(field: "Y", formula: "X + 1")
        ]
        let dag = ModuleDerivedComputation(module: cyclic)
        #expect(!dag.allErrors.isEmpty)
    }

    @Test("APL 调用APL（返回继续）vs 运行APL（无条件终止）及循环校验")
    func aplCallAndRun() {
        let subEmpty = ModuleSubLogic(id: "subA", name: "次逻辑A", rules: [
            ModuleRule(id: "a1", condition: "生命值 < 10", spell: "不可能命中")
        ])
        var m = ModuleDefinition.createDefault(name: "APL测试")
        m.subLogics = [subEmpty]
        // 调用APL：subA 未命中时继续执行后续规则
        m.rules = [
            ModuleRule(id: "m1", condition: "始终命中", spell: ModuleSpecialActions.callSubLogic, callTargetId: "subA", callTargetName: "次逻辑A"),
            ModuleRule(id: "m2", condition: "始终命中", spell: ModuleSpecialActions.keyAction, hotkey: "F5")
        ]
        var state = GameState()
        state.setValue("生命值", .int(80))
        let km = KeymapSelection.make(entries: [])
        let callDecisions = ModuleLogic.run(module: m, state: &state, keymap: km)
        #expect(callDecisions.first?.hotkey == "F5")

        // 运行APL：即使 subA 未命中也停止，不会执行后续 m2 (F5)
        m.rules[0].spell = ModuleSpecialActions.runSubLogic
        let runDecisions = ModuleLogic.run(module: m, state: &state, keymap: km)
        #expect(runDecisions.allSatisfy { $0.hotkey == nil })

        // 自循环校验
        var bad = m
        bad.subLogics[0].rules = [
            ModuleRule(id: "loop", condition: "始终命中", spell: ModuleSpecialActions.callSubLogic, callTargetId: "subA", callTargetName: "次逻辑A")
        ]
        #expect(ModuleApl.validationError(in: bad) != nil)
    }

    @Test("HitDelayMs（延迟命中）与 MatchDelayMs（持续命中锁存）")
    func matchAndHitDelayTrackers() {
        var m = ModuleDefinition.createDefault(name: "延迟测试")
        m.rules = [
            ModuleRule(id: "r1", condition: "生命值 < 50", hitDelayMs: 200, matchDelayMs: 300, spell: ModuleSpecialActions.keyAction, hotkey: "F6")
        ]
        var state = GameState()
        state.setValue("生命值", .int(30))
        let km = KeymapSelection.make(entries: [])
        let matchTracker = RuleMatchTracker()
        let hitDelays = RuleHitDelayTracker()

        // t=0: 条件命中，开始 200ms 延迟命中等待并锁存持续命中
        let d0 = ModuleLogic.runTracked(module: m, state: &state, keymap: km, matchTracker: matchTracker, hitDelays: hitDelays, now: .milliseconds(0))
        #expect(d0.first?.hotkey == nil)
        #expect(d0.first?.step.contains("延迟命中等待") == true)

        // t=150: 条件变为不满足，但在 MatchDelayMs(300ms) 内仍保持持续命中
        state.setValue("生命值", .int(90))
        let d1 = ModuleLogic.runTracked(module: m, state: &state, keymap: km, matchTracker: matchTracker, hitDelays: hitDelays, now: .milliseconds(150))
        #expect(d1.first?.step.contains("延迟命中等待") == true)

        // t=200: 延迟命中到期且仍在持续命中锁存期内 → 真正输出按键 F6
        let d2 = ModuleLogic.runTracked(module: m, state: &state, keymap: km, matchTracker: matchTracker, hitDelays: hitDelays, now: .milliseconds(200))
        #expect(d2.first?.hotkey == "F6")

        // t=600: 超出持续命中时间窗（150 + 300 = 450）后解锁，不再命中
        let d3 = ModuleLogic.runTracked(module: m, state: &state, keymap: km, matchTracker: matchTracker, hitDelays: hitDelays, now: .milliseconds(600))
        #expect(d3.allSatisfy { $0.hotkey == nil })
    }

    @Test("Schema v4 依赖快照捕获与导入合并")
    func dependencyCaptureAndImport() throws {
        try Fixtures.withTempDirectory { dir in
            let paths = try Fixtures.makePaths(dir)
            let svc = ModuleDependencyService(paths: paths, version: .retail)
            var module = ModuleDefinition.createDefault(name: "牧师依赖测试")
            module.match = ModuleMatch(classId: 5, specId: 1)
            let err = try svc.capture(&module)
            #expect(err == nil)
            let snap = try #require(module.dependencies)
            #expect(snap.schemaVersion == ModuleDependencySnapshot.currentSchemaVersion)
            #expect(snap.classId == 5 && snap.specId == 1)
            #expect(!snap.config.spec.spells.isEmpty)

            // 添加一个额外静态宏到快照并导入，验证能合并进本地 Lua
            var importedModule = module
            importedModule.dependencies?.macros.staticSpells.append(
                ModuleMacroEntrySnapshot(text: "/cast [@player] 快速治疗", comment: "测试导入宏")
            )
            let result = try svc.importAll([importedModule])
            #expect(result.rejected.isEmpty)
            #expect(result.macrosAdded >= 1)
        }
    }

    @Test("存储：保存、重名、重命名删除旧文件、选择优先级、文件名清洗")
    func store() throws {
        try Fixtures.withTempDirectory { dir in
            let store = ModuleStore(moduleDirectory: dir.appendingPathComponent("module"))
            var a = ModuleDefinition.createDefault(name: "A/模块:测试  名")
            a.match = ModuleMatch(classId: 5, specId: 1)
            let saved = try store.save(a)
            #expect(saved.fileURL?.lastPathComponent == "A-模块-测试-名.json")
            var b = ModuleDefinition.createDefault(name: "b")
            b.match = ModuleMatch(classId: 5)
            try store.save(b)
            var dup = ModuleDefinition.createDefault(name: "a/模块:测试  名")
            dup.id = "other"
            #expect(throws: ModuleStoreError.self) { try store.save(dup) }

            let best = store.findSelectedOrBestMatch(selectedModuleId: nil, classId: 5, specId: 1, partyType: 46, heroTalent: 1)
            #expect(best?.name == "A/模块:测试  名")
            let selected = store.findSelectedOrBestMatch(selectedModuleId: b.id, classId: 5, specId: 1, partyType: 46, heroTalent: 1)
            #expect(selected?.name == "b")

            var renamed = saved
            renamed.name = "新名字"
            let saved2 = try store.save(renamed)
            #expect(saved2.fileURL?.lastPathComponent == "新名字.json")
            #expect(!FileManager.default.fileExists(atPath: saved.fileURL!.path))
            #expect(store.getModules().count == 2)
        }
    }
}
