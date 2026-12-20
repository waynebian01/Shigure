import AppKit
import Observation
import ShigureCore

/// 模块编辑器状态（v1.2.4.0，按游戏版本隔离，支持次逻辑、7 分页、DAG/环检测与 Schema v4 依赖捕获）。
@MainActor
@Observable
final class ModuleEditorStore {
    unowned let model: AppModel
    let version: GameVersion

    private(set) var modules: [ModuleDefinition] = []
    private(set) var selectedId: String?
    var draft = ModuleDefinition()
    private var original = ModuleDefinition()
    /// 0=逻辑 1=列表 2=初次调整 3=动态数值 4=公式 5=自定义 6=最终调整
    var selectedTab = 0
    /// nil = 主逻辑；非 nil = subLogics 中的某个次逻辑 ID。
    var activeSubLogicId: String?
    var isCompactRules = true
    var hasSelection = false
    var errorMessage: String?
    var infoMessage: String?
    var pendingDeleteName: String?

    private(set) var support: ModuleEditorSupport
    private(set) var keymapCatalog: KeymapEditorCatalog = .empty
    @ObservationIgnored private(set) var validation: ModuleEditorSupport.ValidationCatalog?
    @ObservationIgnored private var validationModuleKey = ""
    @ObservationIgnored private var rulePresentationCache: [String: RulePresentation] = [:]
    @ObservationIgnored private var rulePresentationKey = ""
    private var loadedCatalogVersion = -1
    private var loadedModuleVersion = -1
    private var loadedClassId: Int? = nil
    @ObservationIgnored private var catalogTask: Task<Void, Never>?

    init(model: AppModel, version: GameVersion) {
        self.model = model
        self.version = version
        support = ModuleEditorSupport(catalog: ConditionFieldCatalog(paths: model.paths, version: version, config: nil))
        reload()
    }

    deinit {
        catalogTask?.cancel()
    }

    var isForever: Bool { version.isForever }
    var backingStore: ModuleStore { model.moduleStore(for: version) }
    var isDirty: Bool { hasSelection && draft != original }

    var activeLogicId: String { activeSubLogicId ?? "" }
    var activeLogicName: String {
        guard let sid = activeSubLogicId else { return String(localized: "主逻辑") }
        return draft.subLogics.first { $0.id == sid }?.name ?? String(localized: "次逻辑")
    }

    var activeRules: [ModuleRule] {
        get {
            guard let sid = activeSubLogicId,
                  let idx = draft.subLogics.firstIndex(where: { $0.id == sid }) else {
                return draft.rules
            }
            return draft.subLogics[idx].rules
        }
        set {
            if let sid = activeSubLogicId,
               let idx = draft.subLogics.firstIndex(where: { $0.id == sid }) {
                draft.subLogics[idx].rules = newValue
            } else {
                draft.rules = newValue
            }
        }
    }

    // MARK: 列表

    func synchronize() {
        if loadedModuleVersion != model.moduleReloadVersion {
            if isDirty {
                modules = backingStore.getModulesForDisplay()
                loadedModuleVersion = model.moduleReloadVersion
            } else {
                reload()
            }
        }
        if loadedCatalogVersion != model.catalogVersion { refreshCatalogs() }
    }

    func reload(reloadStore: Bool = false) {
        if reloadStore { backingStore.reload() }
        modules = backingStore.getModulesForDisplay()
        loadedModuleVersion = model.moduleReloadVersion
        if let selectedId, let module = modules.first(where: { $0.id == selectedId }) {
            load(module)
        } else if let first = modules.first {
            select(first.id)
        } else {
            hasSelection = false
            selectedId = nil
        }
    }

    func refreshCatalogs() { scheduleCatalogLoad() }

    func select(_ id: String) {
        guard selectedId != id || !hasSelection else { return }
        guard let module = modules.first(where: { $0.id == id }) else { return }
        selectedId = id
        load(module)
    }

    private func load(_ module: ModuleDefinition) {
        undoManager?.removeAllActions(withTarget: self)
        draft = module
        original = module
        activeSubLogicId = nil
        hasSelection = true
        scheduleCatalogLoad()
        invalidateValidation()
    }

    func hasImportIssue(_ module: ModuleDefinition) -> Bool {
        backingStore.hasImportIssue(module.id) || !module.hasCompatibleVersion
    }

    private func scheduleCatalogLoad() {
        catalogTask?.cancel()
        let paths = model.paths
        let ver = version
        let classId = draft.match.classId
        let moduleId = draft.id
        let catalogVersion = model.catalogVersion
        catalogTask = Task { [weak self] in
            guard let self else { return }
            let needsReload = self.loadedCatalogVersion != catalogVersion || self.loadedClassId != classId
            guard needsReload else { return }

            let result = await Task.detached(priority: .utility) {
                let config = try? ConfigService.load(configDirectory: paths.configDirectory(for: ver), version: ver)
                let catalog = ConditionFieldCatalog(paths: paths, version: ver, config: config)
                let keymapName = config?.keymapName(classId: classId)
                let keymapURL = KeymapCatalog.resolveKeymapFile(keymapDirectory: paths.keymapDirectory(for: ver), keymapName: keymapName)
                let keymap = KeymapEditorCatalog.load(keymapURL)
                let spells = catalog.conditionSpells(classId: classId)
                let items = catalog.conditionItems(classId: classId)
                return (catalog, keymap, spells, items)
            }.value
            guard !Task.isCancelled else { return }
            guard self.draft.id == moduleId else { return }
            self.support = ModuleEditorSupport(catalog: result.0)
            self.keymapCatalog = result.1
            self.loadedCatalogVersion = catalogVersion
            self.loadedClassId = classId
            for spell in result.2 { self.model.iconCatalog.register(spellId: spell.spellId, name: spell.name) }
            for item in result.3 { self.model.iconCatalog.registerItem(itemId: item.itemId, name: item.name) }
            self.invalidateValidation()
        }
    }

    // MARK: 匹配

    func setClass(_ classId: Int?) {
        draft.match.classId = classId
        if isForever {
            draft.match.specId = classId != nil ? 1 : nil
            draft.match.heroTalent = nil
        } else {
            if classId == nil || draft.match.specId.map({ s in !ClassNames.specs(of: classId!).contains { $0.id == s } }) ?? false {
                draft.match.specId = nil
            }
            draft.match.heroTalent = nil
        }
        scheduleCatalogLoad()
        invalidateValidation()
    }

    func setSpec(_ specId: Int?) {
        draft.match.specId = isForever ? 1 : specId
        draft.match.heroTalent = nil
        scheduleCatalogLoad()
        invalidateValidation()
    }

    // MARK: 校验

    func invalidateValidation() {
        validation = nil
        validationModuleKey = ""
        rulePresentationCache.removeAll(keepingCapacity: true)
        rulePresentationKey = ""
    }

    var validationCatalog: ModuleEditorSupport.ValidationCatalog {
        let key = validationKeyForCurrentDraft
        if let validation, validationModuleKey == key { return validation }
        let v = support.validationCatalog(module: draft)
        validation = v
        validationModuleKey = key
        return v
    }

    var saveBlockers: [String] { support.moduleSaveBlockers(draft) }

    func issues(for rule: ModuleRule, logicId: String? = nil) -> [String] {
        support.ruleIssues(rule, in: draft, logicId: logicId ?? activeLogicId, catalog: validationCatalog)
    }

    func rulePresentation(for rule: ModuleRule) -> RulePresentation {
        let key = rulePresentationKeyForCurrentDraft
        if key != rulePresentationKey {
            rulePresentationCache.removeAll(keepingCapacity: true)
            rulePresentationKey = key
        }
        let cacheKey = "\(activeLogicId):\(rule.id)"
        if let cached = rulePresentationCache[cacheKey], cached.rule == rule {
            return cached
        }
        let issues = issues(for: rule, logicId: activeLogicId)
        var text = support.humanizeCondition(rule.condition, module: draft)
        if text.isBlank { text = String(localized: "始终命中") }
        if let delay = rule.delayMs, delay > 0 { text += String(localized: "；延迟 \(delay) ms") }
        if let delay = rule.logicDelayMs, delay > 0 { text += String(localized: "；逻辑延迟 \(delay) ms") }
        if let delay = rule.hitDelayMs, delay > 0 { text += String(localized: "；延迟命中 \(delay) ms") }
        if let delay = rule.matchDelayMs, delay > 0 { text += String(localized: "；持续命中 \(delay) ms") }
        if rule.continueLogic == true { text += String(localized: "；继续逻辑") }

        let result = RulePresentation(rule: rule, issues: issues, conditionDisplay: text)
        rulePresentationCache[cacheKey] = result
        return result
    }

    private var rulePresentationKeyForCurrentDraft: String {
        "\(validationKeyForCurrentDraft)/logic:\(activeLogicId)/catalog:\(loadedCatalogVersion)/icons:\(model.iconCatalog.version)"
    }

    private var validationKeyForCurrentDraft: String {
        let u = draft.units.map { "\($0.name):\($0.valueName ?? "")" }.joined(separator: ",")
        let c = draft.counts.map(\.name).joined(separator: ",")
        let ec = draft.enemyCounts.map(\.name).joined(separator: ",")
        let avg = draft.averageHealthFields.map(\.name).joined(separator: ",")
        let va = draft.valueAdjustments.map { "\($0.field):\($0.formula)" }.joined(separator: ",")
        let arr = draft.numberArrays.map(\.name).joined(separator: ",")
        let subs = draft.subLogics.map { "\($0.id):\($0.name):\($0.rules.count)" }.joined(separator: ",")
        return "\(draft.match.classId ?? -1)/\(draft.match.specId ?? -1)/\(u)/\(c)/\(ec)/\(avg)/\(va)/\(arr)/\(subs)"
    }

    struct RulePresentation {
        let rule: ModuleRule
        let issues: [String]
        let conditionDisplay: String
    }

    // MARK: 次逻辑 CRUD

    func addSubLogic(name: String) {
        let trimmed = name.trimmed()
        let finalName = trimmed.isEmpty ? nextSubLogicName() : trimmed
        let sub = ModuleSubLogic(name: finalName)
        draft.subLogics.append(sub)
        activeSubLogicId = sub.id
        invalidateValidation()
    }

    func renameSubLogic(id: String, to newName: String) {
        let trimmed = newName.trimmed()
        guard !trimmed.isEmpty, let idx = draft.subLogics.firstIndex(where: { $0.id == id }) else { return }
        draft.subLogics[idx].name = trimmed
        // 同步所有引用该次逻辑的规则显示名
        for i in draft.rules.indices where draft.rules[i].callTargetId == id {
            draft.rules[i].callTargetName = trimmed
        }
        for s in draft.subLogics.indices {
            for i in draft.subLogics[s].rules.indices where draft.subLogics[s].rules[i].callTargetId == id {
                draft.subLogics[s].rules[i].callTargetName = trimmed
            }
        }
        invalidateValidation()
    }

    func deleteSubLogic(id: String) {
        draft.subLogics.removeAll { $0.id == id }
        if activeSubLogicId == id { activeSubLogicId = nil }
        invalidateValidation()
    }

    private func nextSubLogicName() -> String {
        var n = 1
        while draft.subLogics.contains(where: { $0.name == "次逻辑\(n)" }) { n += 1 }
        return "次逻辑\(n)"
    }

    // MARK: 规则选项与操作

    var spellOptions: [String] {
        var options = ModuleSpecialActions.all + [ModuleSpecialActions.callSubLogic, ModuleSpecialActions.runSubLogic]
        var seen = Set(options)
        for spell in keymapCatalog.spells where seen.insert(spell).inserted { options.append(spell) }
        for entry in ModuleApl.entries(of: draft) where !entry.rule.spell.isBlank && seen.insert(entry.rule.spell).inserted {
            options.append(entry.rule.spell)
        }
        return options
    }

    func targetOptions(for rule: ModuleRule) -> [(tag: String, label: String)] {
        var options: [(String, String)] = [("", "")]
        if ModuleSpecialActions.isPauseSpell(rule.spell) || ModuleSpecialActions.isKeyAction(rule.spell) || ModuleSpecialActions.isSubLogicAction(rule.spell) {
            return options
        }
        if ModuleSpecialActions.isOneKeySpell(rule.spell) { return [("u:0", ReservedUnit.displayText(0))] }
        for unit in allowedUnits(for: rule.spell) { options.append(("u:\(unit)", ReservedUnit.displayText(unit))) }
        for unit in draft.units where !unit.name.isBlank && !options.contains(where: { $0.0 == "n:\(unit.name)" }) {
            options.append(("n:\(unit.name)", unit.name))
        }
        let current = targetTag(rule)
        if !current.isEmpty, !options.contains(where: { $0.0 == current }) {
            options.append((current, targetLabel(rule)))
        }
        return options
    }

    private func allowedUnits(for spell: String) -> [Int] {
        let classId = draft.match.classId
        if ModuleSpecialActions.isFailedSpell(spell) {
            let ids = Set((support.catalog.config?.failedSpells(classId: classId) ?? [:]).values)
            let names = support.catalog.conditionSpells(classId: classId).filter { ids.contains($0.spellId) }.map(\.name)
            return keymapCatalog.units(forSpells: names)
        }
        if ModuleSpecialActions.isFailedItem(spell) {
            let ids = Set((support.catalog.config?.insertItems(classId: classId) ?? [:]).values)
            let names = support.catalog.conditionItems(classId: classId).filter { ids.contains($0.itemId) }.map(\.name)
            return keymapCatalog.units(forSpells: names)
        }
        return keymapCatalog.units(forSpell: spell)
    }

    func targetTag(_ rule: ModuleRule) -> String {
        if let name = rule.unitName, !name.isBlank { return "n:\(name)" }
        if let unit = rule.unit { return "u:\(unit)" }
        return ""
    }

    func targetLabel(_ rule: ModuleRule) -> String {
        if let name = rule.unitName, !name.isBlank { return name }
        if let unit = rule.unit { return ReservedUnit.displayText(unit) }
        return ""
    }

    func setTarget(ruleIndex: Int, tag: String) {
        var rules = activeRules
        guard rules.indices.contains(ruleIndex) else { return }
        if tag.hasPrefix("n:") {
            rules[ruleIndex].unitName = String(tag.dropFirst(2))
            rules[ruleIndex].unit = nil
        } else if tag.hasPrefix("u:") {
            rules[ruleIndex].unitName = nil
            rules[ruleIndex].unit = Int(tag.dropFirst(2))
        } else {
            rules[ruleIndex].unitName = nil
            rules[ruleIndex].unit = nil
        }
        activeRules = rules
        applyMacroConditionRules(ruleIndex: ruleIndex)
    }

    func macroConditionOptions(for rule: ModuleRule) -> [String] {
        var options = [""]
        let unit = rule.unitName.isNilOrBlank ? rule.unit : nil
        if let unit, !rule.spell.isBlank {
            for c in keymapCatalog.macroConditions(spell: rule.spell, unit: unit) {
                let display = MacroConditionText.displayText(c)
                if !options.contains(display) { options.append(display) }
            }
        }
        let current = MacroConditionText.displayText(rule.macroCondition)
        if !current.isEmpty, !options.contains(current) { options.append(current) }
        return options
    }

    func applySpellChange(ruleIndex: Int, keepTarget: Bool = false) {
        var rules = activeRules
        guard rules.indices.contains(ruleIndex) else { return }
        let spell = rules[ruleIndex].spell
        if ModuleSpecialActions.isPauseSpell(spell) || ModuleSpecialActions.isKeyAction(spell) || ModuleSpecialActions.isSubLogicAction(spell) {
            rules[ruleIndex].unit = nil
            rules[ruleIndex].unitName = nil
            rules[ruleIndex].macroCondition = ""
            if ModuleSpecialActions.isSubLogicAction(spell) {
                if rules[ruleIndex].callTargetId == nil, let first = draft.subLogics.first(where: { $0.id != activeSubLogicId }) {
                    rules[ruleIndex].callTargetId = first.id
                    rules[ruleIndex].callTargetName = first.name
                }
            }
        } else if ModuleSpecialActions.isOneKeySpell(spell) {
            rules[ruleIndex].unit = 0
            rules[ruleIndex].unitName = nil
        } else {
            let allowed = allowedUnits(for: spell)
            let current = targetTag(rules[ruleIndex])
            let dynamicNames = Set(draft.units.map { "n:\($0.name)" })
            let legal = current.isEmpty || dynamicNames.contains(current) || allowed.contains { "u:\($0)" == current }
            if !legal && !allowed.isEmpty && !keepTarget {
                rules[ruleIndex].unit = nil
                rules[ruleIndex].unitName = nil
            }
        }
        activeRules = rules
        applyMacroConditionRules(ruleIndex: ruleIndex)
    }

    private func applyMacroConditionRules(ruleIndex: Int) {
        var rules = activeRules
        guard rules.indices.contains(ruleIndex) else { return }
        let rule = rules[ruleIndex]
        let desired = MacroConditionText.displayText(rule.macroCondition)
        let unit = rule.unitName.isNilOrBlank ? rule.unit : nil
        let allowed: [String] = (unit != nil && !rule.spell.isBlank) ? keymapCatalog.macroConditions(spell: rule.spell, unit: unit) : []
        let displays = allowed.map { MacroConditionText.displayText($0) }
        if !desired.isEmpty, displays.contains(desired) { return }
        if !desired.isEmpty, allowed.isEmpty { return }
        let nonEmpty = displays.filter { !$0.isBlank }
        rules[ruleIndex].macroCondition = (nonEmpty.count == 1 && allowed.count == 1) ? nonEmpty[0] : ""
        activeRules = rules
    }

    func addRule() {
        mutateActiveRules(String(localized: "添加规则")) { rules in
            rules.append(ModuleRule())
        }
    }

    func duplicateRule(at index: Int) {
        mutateActiveRules(String(localized: "复制规则")) { rules in
            guard rules.indices.contains(index) else { return }
            var copy = rules[index]
            copy.id = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
            rules.insert(copy, at: index + 1)
        }
    }

    func insertBlankRule(after index: Int) {
        mutateActiveRules(String(localized: "添加规则")) { rules in
            rules.insert(ModuleRule(), at: min(index + 1, rules.count))
        }
    }

    func deleteRule(at index: Int) {
        mutateActiveRules(String(localized: "删除规则")) { rules in
            guard rules.indices.contains(index) else { return }
            rules.remove(at: index)
        }
    }

    func moveRule(from index: Int, by delta: Int) {
        mutateActiveRules(String(localized: "移动规则")) { rules in
            let target = index + delta
            guard rules.indices.contains(index), rules.indices.contains(target) else { return }
            rules.swapAt(index, target)
        }
    }

    func moveRules(from source: IndexSet, to destination: Int) {
        mutateActiveRules(String(localized: "移动规则")) { rules in
            rules.move(fromOffsets: source, toOffset: destination)
        }
    }

    var undoManager: UndoManager?

    private func mutateActiveRules(_ actionName: String, _ body: (inout [ModuleRule]) -> Void) {
        let before = activeRules
        var next = before
        body(&next)
        guard next != before else { return }
        activeRules = next
        registerRulesUndo(restoring: before, actionName: actionName)
        invalidateValidation()
    }

    private func registerRulesUndo(restoring snapshot: [ModuleRule], actionName: String) {
        guard let undoManager else { return }
        undoManager.registerUndo(withTarget: self) { store in
            MainActor.assumeIsolated {
                let current = store.activeRules
                store.activeRules = snapshot
                store.registerRulesUndo(restoring: current, actionName: actionName)
                store.invalidateValidation()
            }
        }
        undoManager.setActionName(actionName)
    }

    // MARK: 单位 / 数量 / 敌人数量 / 平均血量 / 数组

    func upsertUnit(_ unit: ModuleUnit) {
        if let i = draft.units.firstIndex(where: { $0.id == unit.id }) { draft.units[i] = unit } else { draft.units.append(unit) }
        invalidateValidation()
    }

    func upsertCount(_ count: ModuleCountField) {
        if let i = draft.counts.firstIndex(where: { $0.id == count.id }) { draft.counts[i] = count } else { draft.counts.append(count) }
        invalidateValidation()
    }

    func upsertEnemyCount(_ count: ModuleEnemyCountField) {
        if let i = draft.enemyCounts.firstIndex(where: { $0.id == count.id }) { draft.enemyCounts[i] = count } else { draft.enemyCounts.append(count) }
        invalidateValidation()
    }

    func upsertAverageHealth(_ avg: ModuleAverageHealthField) {
        if let i = draft.averageHealthFields.firstIndex(where: { $0.id == avg.id }) { draft.averageHealthFields[i] = avg } else { draft.averageHealthFields.append(avg) }
        invalidateValidation()
    }

    func deleteUnit(_ unit: ModuleUnit) { draft.units.removeAll { $0.id == unit.id }; invalidateValidation() }
    func deleteCount(_ count: ModuleCountField) { draft.counts.removeAll { $0.id == count.id }; invalidateValidation() }
    func deleteEnemyCount(_ count: ModuleEnemyCountField) { draft.enemyCounts.removeAll { $0.id == count.id }; invalidateValidation() }
    func deleteAverageHealth(_ avg: ModuleAverageHealthField) { draft.averageHealthFields.removeAll { $0.id == avg.id }; invalidateValidation() }

    func groupAuraName(_ spellId: Int64) -> String? {
        for field in support.catalog.groupAuraFields(classId: draft.match.classId, specId: draft.match.specId)
        where field.name.split(separator: ".").contains(where: { Int64($0) == spellId }) {
            return field.displayName.components(separatedBy: " / ").first
        }
        return model.iconCatalog.spellName(spellId)
    }

    // MARK: 新建 / 保存 / 删除

    func newModule() {
        let name = backingStore.createNextModuleName()
        var module = ModuleDefinition.createDefault(name: name)
        module.match = ModuleMatch()
        do {
            let saved = try backingStore.save(module)
            reload()
            select(saved.id)
            model.log.append(String(localized: "[\(version.displayName)] 已新建模块: \(name)"))
            if version == model.runningVersion {
                model.restartRuntime(reason: String(localized: "模块已变更"))
            }
        } catch {
            errorMessage = String(localized: "模块操作失败：\(error)")
        }
    }

    func save() {
        guard hasSelection else { return }
        let blockers = saveBlockers
        if !blockers.isEmpty {
            errorMessage = blockers.joined(separator: "\n")
            return
        }
        var module = draft
        if module.name.isBlank { module.name = String(localized: "新模块") }
        module.name = module.name.trimmed()
        module.author = module.author.trimmed()
        module.recommendedTalent = module.recommendedTalent.trimmed()
        module.version = AppInfo.version
        if isForever && module.match.classId != nil {
            module.match.specId = 1
            module.match.heroTalent = nil
        }

        func pruneBlankRules(_ list: inout [ModuleRule]) {
            list.removeAll { r in
                r.condition.isBlank && r.comment.isBlank && r.spell.isBlank && r.hotkey.isBlank
                    && r.unit == nil && r.unitName.isNilOrBlank && r.macroCondition.isBlank
                    && r.callTargetId.isNilOrBlank && r.delayMs == nil && r.logicDelayMs == nil
                    && r.hitDelayMs == nil && r.matchDelayMs == nil && r.continueLogic != true
            }
        }
        pruneBlankRules(&module.rules)
        for i in module.subLogics.indices { pruneBlankRules(&module.subLogics[i].rules) }
        for (i, adjustment) in module.valueAdjustments.enumerated() where adjustment.field.isBlank && !adjustment.formula.isBlank {
            errorMessage = String(localized: "公式第 \(i + 1) 行缺少数值名称。请在“数值名称”中输入名称，或写成“名称 = 表达式”。")
            return
        }
        module.valueAdjustments.removeAll { $0.field.isBlank }
        module.numberArrays.removeAll { $0.name.isBlank }

        let service = ModuleDependencyService(paths: model.paths, version: version)
        var warning: String?
        do {
            warning = try service.capture(&module)
        } catch {
            errorMessage = String(localized: "保存失败：\(error)")
            return
        }
        do {
            let saved = try backingStore.save(module)
            selectedId = saved.id
            reload()
            if let warning { infoMessage = warning }
            model.log.append(String(localized: "[\(version.displayName)] 已保存模块: \(saved.name)"))
            if version == model.runningVersion {
                model.restartRuntime(reason: String(localized: "模块已保存"))
            }
        } catch {
            errorMessage = String(localized: "保存失败：\(error)")
        }
    }

    func requestDelete() {
        guard hasSelection else { return }
        pendingDeleteName = draft.name
    }

    func confirmDelete() {
        guard hasSelection else { return }
        do {
            try backingStore.delete(original)
            selectedId = nil
            reload()
            model.log.append(String(localized: "[\(version.displayName)] 已删除模块: \(original.name)"))
            if version == model.runningVersion {
                model.restartRuntime(reason: String(localized: "模块已删除"))
            }
        } catch {
            errorMessage = String(localized: "删除失败：\(error)")
        }
        pendingDeleteName = nil
    }

    func discardChanges() {
        draft = original
        invalidateValidation()
    }

    func revealFile() {
        if let url = original.fileURL { model.revealInFinder(url) } else { model.openModuleDirectory(for: version) }
    }
}
