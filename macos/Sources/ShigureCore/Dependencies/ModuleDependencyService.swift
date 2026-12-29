import Foundation

/// 模块依赖快照的捕获（Capture）与导入合并（Import），支持 Schema v4、双版本（Retail/Forever）、
/// 1530 格像素校验、macOS 1,146 槽宏校验与失败原子回滚。
public final class ModuleDependencyService: Sendable {
    public struct RejectedModule: Sendable, Equatable {
        public let moduleId: String
        public let moduleName: String
        public let reason: String
    }

    public struct ImportResult: Sendable {
        public var configAdded = 0
        public var configUpdated = 0
        public var macrosAdded = 0
        public var conflicts: [String] = []
        public var rejected: [RejectedModule] = []
        public var conflictedModuleIds = Set<String>()
        public var sanitizedModules: [ModuleDefinition] = []
        public var hasChanges: Bool { configAdded > 0 || configUpdated > 0 || macrosAdded > 0 }
    }

    private let paths: AppPaths
    private let version: GameVersion

    public init(paths: AppPaths, version: GameVersion = .retail) {
        self.paths = paths
        self.version = version
    }

    // MARK: - Capture（保存模块/配置/宏时完全覆盖 module.dependencies）

    public func capture(_ module: inout ModuleDefinition) throws -> String? {
        guard let classId = module.match.classId, classId > 0 else {
            module.dependencies = nil
            return "未指定职业，未捕获依赖"
        }
        let specId = version.isForever ? 1 : (module.match.specId ?? 0)
        guard specId > 0 else {
            module.dependencies = nil
            return "未指定专精，未捕获依赖"
        }

        let luaURL = paths.classLuaFile(classId: classId, isForever: version.isForever)
        guard FileManager.default.fileExists(atPath: luaURL.path) else {
            module.dependencies = nil
            return "找不到职业配置 \(luaURL.lastPathComponent)"
        }
        let blocksDoc = try ClassBlocksStore.load(luaURL)
        guard let spec = blocksDoc.specs[specId] else {
            module.dependencies = nil
            return "职业配置中缺少专精 \(specId)"
        }

        var snapshot = ModuleDependencySnapshot()
        snapshot.schemaVersion = ModuleDependencySnapshot.currentSchemaVersion
        snapshot.classId = classId
        snapshot.specId = specId
        snapshot.config.spec = toSpecSnapshot(spec)
        snapshot.config.spellsList = blocksDoc.spellsList.map {
            ModuleSpellListEntrySnapshot(spellId: $0.spellId, index: $0.index, name: $0.name, rank: $0.rank)
        }
        snapshot.config.itemsList = blocksDoc.itemsList.map {
            ModuleItemListEntrySnapshot(itemId: $0.itemId, index: $0.index, name: $0.name)
        }

        let macrosURL = paths.classMacrosFile(isForever: version.isForever)
        if FileManager.default.fileExists(atPath: macrosURL.path),
           let macrosDoc = try? ClassMacrosStore.load(macrosURL),
           let classMacros = macrosDoc.macros(forClassKey: ClassMacrosStore.classFileKey(classId: classId)) {
            snapshot.macros.dynamicCommon = classMacros.dynamicCommon
            snapshot.macros.staticSpells = classMacros.staticSpells.map { ModuleMacroEntrySnapshot(text: $0.text, comment: $0.comment) }
            snapshot.macros.specialSpells = classMacros.specialSpells.map { ModuleMacroEntrySnapshot(text: $0.text, comment: $0.comment) }
        }

        module.dependencies = snapshot
        return nil
    }

    // MARK: - Import（启动/刷新时以本地为优先合并缺失项，超容拒绝并原子回滚）

    public func importAll(_ modules: [ModuleDefinition]) throws -> ImportResult {
        var result = ImportResult()
        for module in modules {
            guard let dep = module.dependencies, dep.classId > 0 else { continue }
            let specId = version.isForever ? 1 : dep.specId
            guard specId > 0 else { continue }

            let luaURL = paths.classLuaFile(classId: dep.classId, isForever: version.isForever)
            let macrosURL = paths.classMacrosFile(isForever: version.isForever)
            guard FileManager.default.fileExists(atPath: luaURL.path) else { continue }

            let originalLua = try TextFile.read(luaURL)
            let originalMacros = FileManager.default.fileExists(atPath: macrosURL.path) ? (try? TextFile.read(macrosURL)) : nil

            do {
                var blocksDoc = try ClassBlocksStore.parse(source: originalLua, fileURL: luaURL)
                guard blocksDoc.isModernFormat else { continue }
                var spec = blocksDoc.specs[specId] ?? ClassBlocksStore.SpecBlocks()
                var moduleConflicts: [String] = []
                var added = 0, updated = 0

                mergeSpec(&spec, from: dep.config.spec, added: &added, updated: &updated, conflicts: &moduleConflicts)
                mergeSpellsList(&blocksDoc.spellsList, from: dep.config.spellsList, isForever: version.isForever, added: &added)
                mergeItemsList(&blocksDoc.itemsList, from: dep.config.itemsList, added: &added)
                blocksDoc.specs[specId] = spec

                // 校验 1530 像素上限
                try YonaguniConfigConverter.ensurePixelCapacity(
                    spec: spec,
                    label: "\(module.name)",
                    supportsImprovedGarrote: NameplateStateLayout.supportsImprovedGarrote(isForever: version.isForever, classId: dep.classId, specIndex: specId),
                    supportsEncounterTimeline: EncounterTimelineStateLayout.isSupported(isForever: version.isForever),
                    isForever: version.isForever
                )

                var macroAdded = 0
                var macrosDocToSave: ClassMacrosStore.Document?
                if let originalMacros {
                    var mDoc = try ClassMacrosStore.parse(source: originalMacros, fileURL: macrosURL)
                    let classKey = ClassMacrosStore.classFileKey(classId: dep.classId)
                    var cm = mDoc.macros(forClassKey: classKey) ?? ClassMacrosStore.ClassMacros()
                    mergeMacros(&cm, from: dep.macros, added: &macroAdded)
                    if cm.totalSlotCount > KeymapCatalog.macroSlotCapacity {
                        throw ConvertError("宏容量超限：需要 \(cm.totalSlotCount) 槽，上限 \(KeymapCatalog.macroSlotCapacity) 槽")
                    }
                    if macroAdded > 0 {
                        mDoc.setMacros(cm, forClassKey: classKey)
                        macrosDocToSave = mDoc
                    }
                }

                if added > 0 || updated > 0 { _ = try ClassBlocksStore.save(blocksDoc) }
                if let mDoc = macrosDocToSave { _ = try ClassMacrosStore.save(mDoc) }

                result.configAdded += added
                result.configUpdated += updated
                result.macrosAdded += macroAdded
                if !moduleConflicts.isEmpty {
                    result.conflictedModuleIds.insert(module.id)
                    result.conflicts.append(contentsOf: moduleConflicts.map { "[\(module.name)] \($0)" })
                }
            } catch {
                // 失败回滚 Lua 与宏原文
                try? AtomicFile.write(originalLua, to: luaURL, withBOM: false)
                if let originalMacros { try? AtomicFile.write(originalMacros, to: macrosURL, withBOM: false) }
                result.rejected.append(RejectedModule(moduleId: module.id, moduleName: module.name, reason: "\(error)"))
            }
        }
        return result
    }

    // MARK: - Merge Helpers

    private func mergeSpec(_ local: inout ClassBlocksStore.SpecBlocks, from snap: ModuleSpecSnapshot,
                           added: inout Int, updated: inout Int, conflicts: inout [String]) {
        // States
        if local.nestedStates {
            for (cat, names) in snap.categorizedStates {
                var list = local.categorizedStates[cat] ?? []
                for name in names {
                    let norm = ClassStateCatalog.normalizeName(name)
                    if !list.contains(norm) { list.append(norm); added += 1 }
                }
                local.categorizedStates[cat] = list
            }
        }
        // Auras
        mergeAuraList(&local.playerAuras, from: snap.playerAuras, added: &added, updated: &updated, conflicts: &conflicts)
        mergeAuraList(&local.targetHarmfulAuras, from: snap.targetHarmfulAuras, added: &added, updated: &updated, conflicts: &conflicts)
        mergeAuraList(&local.targetHelpfulAuras, from: snap.targetHelpfulAuras, added: &added, updated: &updated, conflicts: &conflicts)
        mergeAuraList(&local.focusHarmfulAuras, from: snap.focusHarmfulAuras, added: &added, updated: &updated, conflicts: &conflicts)
        mergeAuraList(&local.focusHelpfulAuras, from: snap.focusHelpfulAuras, added: &added, updated: &updated, conflicts: &conflicts)
        for bossIdx in 1...5 {
            var list = local.bossHarmfulAuras(index: bossIdx)
            mergeAuraList(&list, from: snap.bossHarmfulAuras(index: bossIdx), added: &added, updated: &updated, conflicts: &conflicts)
            local.setBossHarmfulAuras(list, index: bossIdx)
        }
        for (rank, slot) in snap.playerDebuffs where local.playerDebuffs[rank] == nil {
            local.playerDebuffs[rank] = slot; added += 1
        }
        // Spells
        for s in snap.spells where s.spellId > 0 {
            if let idx = local.spells.firstIndex(where: { $0.spellId == s.spellId }) {
                var changed = false
                if s.charge && !local.spells[idx].charge { local.spells[idx].charge = true; changed = true }
                if s.showDuration && !local.spells[idx].showDuration { local.spells[idx].showDuration = true; changed = true }
                if s.forcedKnown && !local.spells[idx].forcedKnown { local.spells[idx].forcedKnown = true; changed = true }
                if s.inSpellBook && !local.spells[idx].inSpellBook { local.spells[idx].inSpellBook = true; changed = true }
                if s.useSpellName && !local.spells[idx].useSpellName { local.spells[idx].useSpellName = true; changed = true }
                if s.highPrecision && !local.spells[idx].highPrecision { local.spells[idx].highPrecision = true; changed = true }
                if local.spells[idx].castCount == nil, let cc = s.castCount { local.spells[idx].castCount = cc; changed = true }
                if changed { updated += 1 }
            } else {
                local.spells.append(ClassBlocksStore.SpellEntry(
                    name: s.name, spellId: s.spellId, charge: s.charge, showDuration: s.showDuration,
                    castCount: s.castCount, forcedKnown: s.forcedKnown, inSpellBook: s.inSpellBook,
                    useSpellName: s.useSpellName, highPrecision: s.highPrecision
                ))
                added += 1
            }
        }
        // Talents
        for t in snap.talents where t.spellId > 0 {
            if !local.talents.contains(where: { $0.spellId == t.spellId }) {
                if !local.talents.contains(where: { $0.name == t.name }) {
                    local.talents.append(ClassBlocksStore.TalentEntry(spellId: t.spellId, name: t.name))
                    added += 1
                } else {
                    conflicts.append("天赋名称“\(t.name)”与本地重复，已跳过")
                }
            }
        }
        // Overrides
        for ov in snap.overrides where ov.originalId > 0 {
            if let idx = local.overrides.firstIndex(where: { $0.originalId == ov.originalId }) {
                var changed = false
                for slot in 0..<OverrideSpellLayout.targetCount {
                    if let target = ov.targetIds[slot] {
                        if local.overrides[idx].targetIds[slot] == nil {
                            local.overrides[idx].targetIds[slot] = target
                            changed = true
                        } else if local.overrides[idx].targetIds[slot] != target {
                            conflicts.append("替换技 \(ov.originalId) 槽位 \(slot + 1) 冲突，保留本地")
                        }
                    }
                }
                if changed { updated += 1 }
            } else if !local.overrides.contains(where: { $0.name == ov.name }) {
                local.overrides.append(ClassBlocksStore.OverrideEntry(name: ov.name, originalId: ov.originalId, targetIds: ov.targetIds))
                added += 1
            } else {
                conflicts.append("替换技名称“\(ov.name)”与本地重复，已跳过")
            }
        }
        // Current spells
        for cur in snap.current where !local.current.contains(cur) {
            local.current.append(cur); added += 1
        }
        // Usable spells
        for entry in snap.usable where !local.usable.contains(where: { $0.identifier == entry.identifier }) {
            local.usable.append(entry); added += 1
        }
        // Timeline
        if local.timeline == nil, let tl = snap.timeline { local.timeline = tl; updated += 1 }
        // Items
        for it in snap.items where it.itemId > 0 {
            if let idx = local.items.firstIndex(where: { $0.itemId == it.itemId }) {
                var changed = false
                if it.isEquipped && !local.items[idx].isEquipped { local.items[idx].isEquipped = true; changed = true }
                if it.highPrecision && !local.items[idx].highPrecision { local.items[idx].highPrecision = true; changed = true }
                if local.items[idx].name.isBlank && !it.name.isBlank { local.items[idx].name = it.name; changed = true }
                if changed { updated += 1 }
            } else if !local.items.contains(where: { $0.name == it.name }) {
                local.items.append(ClassBlocksStore.ItemEntry(itemId: it.itemId, name: it.name, isEquipped: it.isEquipped, highPrecision: it.highPrecision))
                added += 1
            }
        }
        // Equipped items
        for (slot, cfg) in snap.equippedItems where EquippedItemLayout.isValidSlot(slot) {
            var cur = local.equippedItems[slot] ?? EquippedItemSlot()
            let before = cur
            if cfg.itemId { cur.itemId = true }
            if cfg.cooldown { cur.cooldown = true }
            if cfg.itemType { cur.itemType = true }
            if cfg.itemSubType { cur.itemSubType = true }
            if cfg.setID { cur.setID = true }
            if cfg.enchantInfo && EquippedItemLayout.supportsEnchantInfo(slot) { cur.enchantInfo = true }
            if cur != before { local.equippedItems[slot] = cur; updated += 1 }
        }
        // Traits
        if let tr = snap.traits, tr.hasAny {
            var cur = local.traits ?? TraitsConfig()
            let before = cur
            if tr.spent { cur.spent = true }
            if tr.ranks { cur.ranks = true }
            if cur != before { local.traits = cur; updated += 1 }
        }
        // Group
        if let sg = snap.group {
            var lg = local.group ?? ClassBlocksStore.GroupBlocks()
            for f in sg.state where GroupStateLayout.supportedFields.contains(f) && !lg.state.contains(f) {
                lg.state.append(f); added += 1
            }
            lg.state = GroupStateLayout.ensureCurrentRequired(lg.state)
            for ga in sg.auras {
                let ids = Set(([ga.spellId].compactMap { $0 } + ga.spellIds).filter { $0 > 0 })
                guard !ids.isEmpty else { continue }
                if let idx = lg.auras.firstIndex(where: { existing in
                    let eIds = Set(([existing.spellId].compactMap { $0 } + existing.spellIds).filter { $0 > 0 })
                    return !eIds.isDisjoint(with: ids)
                }) {
                    var changed = false
                    for id in ids.sorted() where lg.auras[idx].spellId != id && !lg.auras[idx].spellIds.contains(id) {
                        lg.auras[idx].spellIds.append(id); changed = true
                    }
                    if lg.auras[idx].maxApps == nil, let m = ga.maxApps { lg.auras[idx].maxApps = m; changed = true }
                    if ga.highPrecision && !lg.auras[idx].highPrecision { lg.auras[idx].highPrecision = true; changed = true }
                    if changed { updated += 1 }
                } else {
                    lg.auras.append(ClassBlocksStore.GroupAuraEntry(name: ga.name, spellId: ga.spellId, spellIds: ga.spellIds,
                                                                    maxApps: ga.maxApps, highPrecision: ga.highPrecision))
                    added += 1
                }
            }
            for (rank, d) in sg.debuffs where lg.debuffs[rank] == nil {
                lg.debuffs[rank] = d; added += 1
            }
            local.group = lg
        }
        // Nameplates
        if let snp = snap.nameplates {
            if local.nameplates == nil {
                local.nameplates = ClassBlocksStore.NameplateBlocks(
                    improvedGarrote: snp.improvedGarrote, threat: snp.threat,
                    castSpell: snp.castSpell, castCountdown: snp.castCountdown, target: snp.target,
                    auras: snp.auras.map { toAuraEntry($0) }
                )
                added += max(1, snp.auras.count)
            } else {
                var np = local.nameplates!
                if snp.improvedGarrote == true, np.improvedGarrote != true { np.improvedGarrote = true; added += 1 }
                if snp.threat == true, np.threat != true { np.threat = true; added += 1 }
                if snp.castSpell == true, np.castSpell != true { np.castSpell = true; added += 1 }
                if snp.castCountdown == true, np.castCountdown != true { np.castCountdown = true; added += 1 }
                if snp.target == true, np.target != true { np.target = true; added += 1 }
                mergeAuraList(&np.auras, from: snp.auras, added: &added, updated: &updated, conflicts: &conflicts)
                local.nameplates = np
            }
        }
    }

    private func mergeAuraList(_ local: inout [ClassBlocksStore.AuraEntry], from snap: [ModuleAuraSnapshot],
                               added: inout Int, updated: inout Int, conflicts: inout [String]) {
        for a in snap {
            let ids = Set(([a.spellId].compactMap { $0 } + a.spellIds).filter { $0 > 0 })
            guard !ids.isEmpty else { continue }
            if let idx = local.firstIndex(where: { existing in
                let eIds = Set(([existing.spellId].compactMap { $0 } + existing.spellIds).filter { $0 > 0 })
                return !eIds.isDisjoint(with: ids)
            }) {
                var changed = false
                for id in ids.sorted() where local[idx].spellId != id && !local[idx].spellIds.contains(id) {
                    local[idx].spellIds.append(id); changed = true
                }
                if local[idx].maxApps == nil, let m = a.maxApps { local[idx].maxApps = m; changed = true }
                if a.highPrecision && !local[idx].highPrecision { local[idx].highPrecision = true; changed = true }
                if local[idx].isPlayer != a.isPlayer {
                    conflicts.append("光环“\(local[idx].name)”来源筛选 isPlayer 冲突，保留本地")
                }
                if changed { updated += 1 }
            } else {
                local.append(toAuraEntry(a))
                added += 1
            }
        }
    }

    private func mergeSpellsList(_ local: inout [ClassBlocksStore.SpellsListEntry], from snap: [ModuleSpellListEntrySnapshot],
                                 isForever: Bool, added: inout Int) {
        let maxIdx = isForever ? 255 : 100
        var used = Set(local.map(\.index))
        for s in snap where s.spellId > 0 && !s.name.isBlank {
            if local.contains(where: { $0.spellId == s.spellId }) { continue }
            var next = 1
            while used.contains(next) && next <= maxIdx { next += 1 }
            guard next <= maxIdx else { continue }
            used.insert(next)
            local.append(ClassBlocksStore.SpellsListEntry(spellId: s.spellId, index: next, name: s.name, rank: s.rank))
            added += 1
        }
    }

    private func mergeItemsList(_ local: inout [ClassBlocksStore.ItemsListEntry], from snap: [ModuleItemListEntrySnapshot], added: inout Int) {
        var used = Set(local.map(\.index))
        for it in snap where it.itemId > 0 && !it.name.isBlank {
            if local.contains(where: { $0.itemId == it.itemId }) { continue }
            var next = 1
            while used.contains(next) { next += 1 }
            used.insert(next)
            local.append(ClassBlocksStore.ItemsListEntry(itemId: it.itemId, index: next, name: it.name))
            added += 1
        }
    }

    private func mergeMacros(_ local: inout ClassMacrosStore.ClassMacros, from snap: ModuleMacrosSnapshot, added: inout Int) {
        for d in snap.dynamicCommon where !d.isBlank && !local.dynamicCommon.contains(d) {
            local.dynamicCommon.append(d); added += 1
        }
        for s in snap.staticSpells where !s.text.isBlank && !local.staticSpells.contains(where: { $0.text == s.text }) {
            local.staticSpells.append(ClassMacrosStore.ArrayEntry(text: s.text, comment: s.comment)); added += 1
        }
        for sp in snap.specialSpells where !sp.text.isBlank && !local.specialSpells.contains(where: { $0.text == sp.text }) {
            local.specialSpells.append(ClassMacrosStore.ArrayEntry(text: sp.text, comment: sp.comment)); added += 1
        }
    }

    // MARK: - Converters

    private func toSpecSnapshot(_ spec: ClassBlocksStore.SpecBlocks) -> ModuleSpecSnapshot {
        var s = ModuleSpecSnapshot()
        s.timeline = spec.timeline
        s.nestedStates = spec.nestedStates
        s.flatStates = spec.flatStates
        s.categorizedStates = spec.categorizedStates
        s.items = spec.items.compactMap { i in i.itemId.map { ModuleItemSnapshot(itemId: $0, name: i.name, isEquipped: i.isEquipped, highPrecision: i.highPrecision) } }
        s.equippedItems = spec.equippedItems
        s.traits = spec.traits
        s.playerAuras = spec.playerAuras.map(toAuraSnapshot)
        s.playerDebuffs = spec.playerDebuffs
        s.targetHarmfulAuras = spec.targetHarmfulAuras.map(toAuraSnapshot)
        s.targetHelpfulAuras = spec.targetHelpfulAuras.map(toAuraSnapshot)
        s.focusHarmfulAuras = spec.focusHarmfulAuras.map(toAuraSnapshot)
        s.focusHelpfulAuras = spec.focusHelpfulAuras.map(toAuraSnapshot)
        for i in 1...5 { s.setBossHarmfulAuras(spec.bossHarmfulAuras(index: i).map(toAuraSnapshot), index: i) }
        s.spells = spec.spells.map {
            ModuleSpellSnapshot(name: $0.name, spellId: $0.spellId, charge: $0.charge, showDuration: $0.showDuration,
                                castCount: $0.castCount, forcedKnown: $0.forcedKnown, inSpellBook: $0.inSpellBook,
                                useSpellName: $0.useSpellName, highPrecision: $0.highPrecision)
        }
        s.talents = spec.talents.map { ModuleTalentSnapshot(spellId: $0.spellId, name: $0.name) }
        s.overrides = spec.overrides.map { ModuleOverrideSnapshot(name: $0.name, originalId: $0.originalId, targetIds: $0.targetIds) }
        s.current = spec.current
        s.usable = spec.usable
        if let g = spec.group {
            s.group = ModuleGroupSnapshot(
                state: g.state,
                auras: g.auras.map { ModuleGroupAuraSnapshot(name: $0.name, spellId: $0.spellId, spellIds: $0.spellIds, maxApps: $0.maxApps, highPrecision: $0.highPrecision) },
                debuffs: g.debuffs
            )
        }
        if let np = spec.nameplates {
            s.nameplates = ModuleNameplateSnapshot(
                improvedGarrote: np.improvedGarrote, threat: np.threat,
                castSpell: np.castSpell, castCountdown: np.castCountdown, target: np.target,
                auras: np.auras.map(toAuraSnapshot)
            )
        }
        return s
    }

    private func toAuraSnapshot(_ a: ClassBlocksStore.AuraEntry) -> ModuleAuraSnapshot {
        ModuleAuraSnapshot(name: a.name, spellId: a.spellId, spellIds: a.spellIds, maxApps: a.maxApps, isPlayer: a.isPlayer, highPrecision: a.highPrecision)
    }

    private func toAuraEntry(_ a: ModuleAuraSnapshot) -> ClassBlocksStore.AuraEntry {
        ClassBlocksStore.AuraEntry(name: a.name, spellId: a.spellId, spellIds: a.spellIds, maxApps: a.maxApps, isPlayer: a.isPlayer, highPrecision: a.highPrecision)
    }
}
