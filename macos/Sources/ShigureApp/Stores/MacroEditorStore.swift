import AppKit
import Observation
import ShigureCore

/// 宏编辑器状态：编辑 Yonaguni/core/{retail|forever}_classmacros.lua 的 ClassMacros（40 槽/动态宏，macOS 1,146 槽上限）。
@MainActor
@Observable
final class MacroEditorStore {
    unowned let model: AppModel
    private(set) var loadedVersion: GameVersion

    var document: ClassMacrosStore.Document?
    private var original: ClassMacrosStore.Document?
    private(set) var selectedClassId: Int?
    var status = String(localized: "点击刷新以加载职业宏配置")
    var errorMessage: String?
    var infoMessage: String?
    var pendingSwitch: Int?
    var isSaving = false

    init(model: AppModel) {
        self.model = model
        self.loadedVersion = model.editingVersion
        reload()
    }

    var isForever: Bool { loadedVersion.isForever }
    var availableClasses: [NamedId] { ClassNames.allClasses(isForever: isForever) }
    var fileURL: URL { model.paths.classMacrosFile(isForever: isForever) }

    func synchronizeVersionIfNeeded() {
        guard model.editingVersion != loadedVersion else { return }
        loadedVersion = model.editingVersion
        selectedClassId = nil
        reload()
    }

    var isDirty: Bool {
        guard let document, let original else { return false }
        return document.classes != original.classes
    }

    var selectedClassKey: String? { selectedClassId.map { ClassMacrosStore.classFileKey(classId: $0) } }

    var macros: ClassMacrosStore.ClassMacros {
        get {
            guard let key = selectedClassKey else { return ClassMacrosStore.ClassMacros() }
            return document?.macros(forClassKey: key) ?? ClassMacrosStore.ClassMacros()
        }
        set {
            guard let key = selectedClassKey else { return }
            document?.setMacros(newValue, forClassKey: key)
        }
    }

    func hasClass(_ classId: Int) -> Bool {
        document?.macros(forClassKey: ClassMacrosStore.classFileKey(classId: classId)) != nil
    }

    func reload() {
        loadedVersion = model.editingVersion
        let url = fileURL
        guard FileManager.default.fileExists(atPath: url.path) else {
            document = nil
            original = nil
            status = String(localized: "未找到 \(url.lastPathComponent)")
            return
        }
        do {
            let doc = try ClassMacrosStore.load(url)
            document = doc
            original = doc
            status = String(localized: "已加载 \(loadedVersion.displayName) \(doc.classOrder.count) 个职业宏表")
            if selectedClassId == nil || !availableClasses.contains(where: { $0.id == selectedClassId }) {
                selectedClassId = availableClasses.first?.id
            }
        } catch {
            document = nil
            original = nil
            status = String(localized: "加载失败: \(error)")
        }
    }

    func selectClass(_ classId: Int) {
        guard classId != selectedClassId else { return }
        if isDirty { pendingSwitch = classId } else { select(classId: classId) }
    }

    /// 供整合配置页在统一确认丢弃后直接切换职业。
    func forceSelectClass(_ classId: Int) {
        if isDirty { document = original }
        select(classId: classId)
    }

    func requestSelect(classId: Int) {
        selectClass(classId)
    }

    func confirmSwitch() {
        if let target = pendingSwitch {
            document = original
            select(classId: target)
        }
        pendingSwitch = nil
    }

    private func select(classId: Int) {
        selectedClassId = classId
        status = String(localized: hasClass(classId) ? "可编辑（\(loadedVersion.displayName)）" : "新建空表（保存后写入）")
    }

    func discard() {
        document = original
    }

    var dynamicCount: Int { macros.dynamicCommon.count }
    var dynamicSlots: Int { dynamicCount * GroupStateLayout.slotCount }
    var staticCount: Int { macros.staticSpells.count }
    var specialCount: Int { macros.specialSpells.count }

    var totalSlots: Int {
        dynamicSlots + staticCount + specialCount
    }

    var slotHint: String {
        let m = macros
        let dynCount = m.dynamicCommon.count
        let dynSlots = dynCount * GroupStateLayout.slotCount
        return String(localized: "动态宏 \(dynSlots) 槽（\(dynCount) 项 × \(GroupStateLayout.slotCount)）；静态宏 \(m.staticSpells.count) 槽；特殊宏 \(m.specialSpells.count) 槽；合计 \(totalSlots) / \(KeymapCatalog.macroSlotCapacity) 槽（macOS 热键池）")
    }

    var slotOverflow: Bool { totalSlots > KeymapCatalog.macroSlotCapacity }

    func save() {
        guard let doc = document else { errorMessage = String(localized: "请先刷新并加载职业宏文件。"); return }
        guard let classId = selectedClassId else { errorMessage = String(localized: "请先选择职业。"); return }
        if slotOverflow {
            errorMessage = String(localized: "当前职业宏槽位合计 \(totalSlots) 超过 macOS 上限 \(KeymapCatalog.macroSlotCapacity)。")
            return
        }
        let ver = loadedVersion
        isSaving = true
        status = String(localized: "正在保存本地 Lua…")
        Task {
            do {
                let saved = try ClassMacrosStore.save(doc)
                document = saved
                original = saved
                status = String(localized: "本地 Lua 已保存，正在更新配置并同步游戏…")
                let relative = "core/\(AddonConventions.classMacrosFileName(isForever: ver.isForever))"
                let outcome = await model.afterLuaSaved(relativePath: relative, classId: classId, version: ver)
                status = String(localized: outcome.hasIssue ? "本地已保存并更新配置，但游戏同步失败" : "已保存宏及该职业的模块")
                infoMessage = outcome.notes
            } catch {
                status = String(localized: "保存失败")
                errorMessage = String(localized: "保存失败：\(error)")
            }
            isSaving = false
        }
    }
}
