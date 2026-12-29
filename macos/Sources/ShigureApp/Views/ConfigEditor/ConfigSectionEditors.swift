import SwiftUI
import ShigureCore

// MARK: - 1. 状态字段编辑器（复选框列表，界面保持中文，Lua 端写入英文布尔表）

struct StatesEditor: View {
    @Bindable var store: ConfigEditorStore
    let category: String

    private var enabledSet: Set<String> {
        Set(store.spec.categorizedStates[category] ?? [])
    }

    private var availableFields: [String] {
        var result = ClassStateCatalog.names(in: category, version: store.loadedVersion)
        if category == ClassStateCatalog.categoryState {
            for fixed in ["锚点", "职业", "专精"] where enabledSet.contains(fixed) || !store.isHiddenStateInUI(fixed) {
                if !result.contains(fixed) {
                    result.insert(fixed, at: 0)
                }
            }
        }
        return result.filter { !store.isHiddenStateInUI($0) }
    }

    private var enabledVisibleCount: Int {
        availableFields.filter { enabledSet.contains($0) }.count
    }

    private func isFixed(_ name: String) -> Bool {
        category == ClassStateCatalog.categoryState && store.visibleFixedStateNames.contains(name)
    }

    var body: some View {
        VStack(spacing: 0) {
            if store.spec.nestedStates {
                HStack(spacing: 10) {
                    StatusPill(
                        String(localized: "已启用 \(enabledVisibleCount) / \(availableFields.count) 项"),
                        tone: enabledVisibleCount > 0 ? .accent : .neutral
                    )
                    Spacer()
                    Button("全选") { setAll(true) }.controlSize(.small)
                    Button("全部取消") { setAll(false) }.controlSize(.small)
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
                Divider()

                TableColumnHeaderBar(horizontalPadding: 16) {
                    HStack(spacing: 8) {
                        Text("启用").frame(width: 48)
                        Text("字段").frame(minWidth: 140, maxWidth: .infinity, alignment: .leading)
                        Text("Lua 键").frame(width: 180, alignment: .leading)
                    }
                }
                Divider()

                List {
                    ForEach(availableFields, id: \.self) { name in
                        let fixed = isFixed(name)
                        HStack(spacing: 8) {
                            Toggle("", isOn: toggleBinding(name))
                                .labelsHidden()
                                .disabled(fixed)
                                .frame(width: 48)
                            HStack(spacing: 6) {
                                Text(name)
                                    .font(.callout)
                                if fixed {
                                    StatusPill(String(localized: "固定"), tone: .neutral)
                                }
                            }
                            .frame(minWidth: 140, maxWidth: .infinity, alignment: .leading)
                            Text(ClassStateCatalog.luaFieldKey(category: category, name: name) ?? "-")
                                .font(.caption.monospaced())
                                .foregroundStyle(.secondary)
                                .frame(width: 180, alignment: .leading)
                        }
                        .padding(.vertical, 2)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            } else {
                let flat = store.spec.flatStates.filter { !store.isHiddenStateInUI($0) }
                List {
                    ForEach(Array(flat.enumerated()), id: \.offset) { _, name in
                        Text(name)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack {
                Text(store.isForever
                     ? "锚点/职业为固定字段；勾选状态将作为英文布尔表写入 Lua。"
                     : "锚点/职业/专精为固定字段；勾选状态将作为英文布尔表写入 Lua。")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                Spacer()
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }

    private func toggleBinding(_ name: String) -> Binding<Bool> {
        Binding(
            get: { enabledSet.contains(name) },
            set: { isOn in
                guard !isFixed(name) else { return }
                var next = enabledSet
                if isOn {
                    next.insert(name)
                } else {
                    next.remove(name)
                }
                writeCanonicalStates(next)
            }
        )
    }

    private func setAll(_ enabled: Bool) {
        var next = enabledSet
        for name in availableFields where !isFixed(name) {
            if enabled {
                next.insert(name)
            } else {
                next.remove(name)
            }
        }
        writeCanonicalStates(next)
    }

    private func writeCanonicalStates(_ enabled: Set<String>) {
        var ordered = ClassStateCatalog.orderedNames(in: category).filter { enabled.contains($0) }
        if category == ClassStateCatalog.categoryState {
            let existing = store.spec.categorizedStates[category] ?? []
            let preservedPrefix = ["锚点", "职业", "专精"].filter { existing.contains($0) || enabled.contains($0) }
            let rest = ordered.filter { !ConfigEditorStore.fixedStateNames.contains($0) }
            ordered = preservedPrefix + rest
        }
        store.spec.categorizedStates[category] = ordered
    }
}

// MARK: - 2. 光环编辑器（玩家增益 / 玩家减益槽 / 目标 / 焦点 / 首领 1–5）

struct AurasEditor: View {
    @Bindable var store: ConfigEditorStore
    let bucketIndex: Int

    private var list: Binding<[ClassBlocksStore.AuraEntry]> {
        Binding(get: {
            switch bucketIndex {
            case 0: return store.spec.playerAuras
            case 2: return store.spec.targetHarmfulAuras
            case 3: return store.spec.targetHelpfulAuras
            case 4: return store.spec.focusHarmfulAuras
            case 5: return store.spec.focusHelpfulAuras
            case 6...10: return store.spec.bossHarmfulAuras(index: bucketIndex - 5)
            default: return []
            }
        }, set: { value in
            switch bucketIndex {
            case 0: store.spec.playerAuras = value
            case 2: store.spec.targetHarmfulAuras = value
            case 3: store.spec.targetHelpfulAuras = value
            case 4: store.spec.focusHarmfulAuras = value
            case 5: store.spec.focusHelpfulAuras = value
            case 6...10: store.spec.setBossHarmfulAuras(value, index: bucketIndex - 5)
            default: break
            }
        })
    }

    var body: some View {
        if bucketIndex == 1 {
            playerDebuffsEditor
        } else {
            auraListEditor
        }
    }

    private var playerDebuffsEditor: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                HIGCard(padding: 16) {
                    VStack(alignment: .leading, spacing: 12) {
                        Text("玩家自身减益 1–3 槽位配置")
                            .font(.headline)
                        Divider()
                        ForEach(1...PlayerDebuffLayout.slotCount, id: \.self) { (slot: Int) in
                            HStack(spacing: 16) {
                                Text(PlayerDebuffLayout.slotLabel(rank: slot))
                                    .font(.callout.weight(.medium))
                                    .frame(width: 84, alignment: .leading)
                                FlowLayout(horizontalSpacing: 18, verticalSpacing: 6) {
                                    Toggle(PlayerDebuffLayout.remainingLabel, isOn: playerDebuffBinding(slot, \.remainingDuration))
                                    Toggle(PlayerDebuffLayout.totalLabel, isOn: playerDebuffBinding(slot, \.totalDurationTime))
                                    Toggle("是否玩家施放", isOn: playerDebuffBinding(slot, \.isPlayer))
                                }
                            }
                            if slot < PlayerDebuffLayout.slotCount {
                                Divider()
                            }
                        }
                    }
                }
                Text("启用剩余时间或最大时间时，自动附带输出该槽位图标顶部（两格 RGB24）。")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .padding(.horizontal, 4)
            }
            .padding(16)
        }
    }

    private func playerDebuffBinding(_ slot: Int, _ keyPath: WritableKeyPath<PlayerDebuffSlot, Bool>) -> Binding<Bool> {
        Binding(
            get: { store.spec.playerDebuffs[slot]?[keyPath: keyPath] ?? false },
            set: { val in
                var s = store.spec.playerDebuffs[slot] ?? PlayerDebuffSlot()
                s[keyPath: keyPath] = val
                if s.isEmpty { store.spec.playerDebuffs.removeValue(forKey: slot) } else { store.spec.playerDebuffs[slot] = s }
            }
        )
    }

    private var auraListEditor: some View {
        VStack(spacing: 0) {
            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("图标").frame(width: 32)
                    Text("名称").frame(width: 136, alignment: .leading)
                    Text("spellId").frame(width: 88, alignment: .leading)
                    Text("spellIds（逗号分隔）").frame(minWidth: 110, maxWidth: .infinity, alignment: .leading)
                    Text("高精度").frame(width: 46)
                    Text("玩家施放").frame(width: 56)
                    Text("显示层数").frame(width: 56)
                    Text("").frame(width: 28)
                }
            }
            Divider()

            if list.wrappedValue.isEmpty {
                ContentUnavailableView(
                    "暂无光环监控",
                    systemImage: "sparkles",
                    description: Text("点击下方「添加光环」新增此分类下的光环条目。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(Array(list.wrappedValue.enumerated()), id: \.offset) { index, aura in
                        HStack(spacing: 8) {
                            SpellIconView(spellId: aura.spellId ?? aura.spellIds.first, name: aura.name)
                            TextField("名称", text: Binding(
                                get: { aura.name },
                                set: { list.wrappedValue[index].name = $0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 136)

                            TextField("spellId", text: Binding(
                                get: { aura.spellId.map(String.init) ?? "" },
                                set: { list.wrappedValue[index].spellId = Int64($0.trimmed()) }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 88)

                            TextField("逗号分隔", text: Binding(
                                get: { aura.spellIds.map(String.init).joined(separator: ", ") },
                                set: { list.wrappedValue[index].spellIds = Self.parseIds($0) }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(minWidth: 110, maxWidth: .infinity)

                            Toggle("", isOn: Binding(
                                get: { aura.highPrecision },
                                set: { list.wrappedValue[index].highPrecision = $0 }
                            ))
                            .labelsHidden()
                            .frame(width: 46)

                            Toggle("", isOn: Binding(
                                get: { aura.isPlayer },
                                set: { list.wrappedValue[index].isPlayer = $0 }
                            ))
                            .labelsHidden()
                            .frame(width: 56)

                            Toggle("", isOn: Binding(
                                get: { (aura.maxApps ?? 0) > 0 },
                                set: { list.wrappedValue[index].maxApps = $0 ? 1 : nil }
                            ))
                            .labelsHidden()
                            .frame(width: 56)

                            Button(role: .destructive) {
                                list.wrappedValue.remove(at: index)
                            } label: {
                                Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                            .frame(width: 28)
                        }
                        .padding(.vertical, 2)
                    }
                    .onMove { from, to in list.wrappedValue.move(fromOffsets: from, toOffset: to) }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack(spacing: 10) {
                Button { list.wrappedValue.append(ClassBlocksStore.AuraEntry()) } label: {
                    Label("添加光环", systemImage: "plus")
                }
                Spacer()
                Text("高精度启用 0.1 秒精度；显示层数同时追踪光环层数；拖动行可排序")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }

    static func parseIds(_ text: String) -> [Int64] {
        text.split(whereSeparator: { $0 == "," || $0 == " " || $0 == "，" })
            .compactMap { Int64($0.trimmingCharacters(in: .whitespaces)) }
            .filter { $0 > 0 }
    }
}

// MARK: - 3. 技能冷却编辑器（独立全高视图 + 搜索 + 完整字段）

struct SpellCooldownsEditor: View {
    @Bindable var store: ConfigEditorStore
    @State private var query = ""

    private var visibleIndices: [Int] {
        let q = query.trimmed()
        return store.spec.spells.indices.filter { idx in
            guard !q.isEmpty else { return true }
            let s = store.spec.spells[idx]
            return s.name.localizedCaseInsensitiveContains(q) || String(s.spellId).contains(q)
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                CompactSearchField(placeholder: "搜索 spellId 或名称", text: $query)
                    .frame(maxWidth: 260)
                Spacer()
                Text("显示充能时连续占 3 格：冷却 → 充能冷却 → 充能数")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            Divider()

            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("图标").frame(width: 32)
                    Text("名称").frame(minWidth: 140, maxWidth: .infinity, alignment: .leading)
                    Text("法术 ID").frame(width: 88, alignment: .leading)
                    Text("高精度").frame(width: 44)
                    Text("充能").frame(width: 40)
                    Text("施法次数").frame(width: 56)
                    Text("总冷却").frame(width: 46)
                    Text("强制已学").frame(width: 54)
                    Text("法术书中").frame(width: 54)
                    Text("用名称").frame(width: 46)
                    Text("").frame(width: 28)
                }
            }
            Divider()

            if visibleIndices.isEmpty {
                ContentUnavailableView(
                    query.isEmpty ? "暂无技能冷却" : "未找到匹配技能",
                    systemImage: "timer",
                    description: Text(query.isEmpty ? "点击下方「添加法术冷却」新增监控项。" : "请调整搜索关键词。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                            ForEach(visibleIndices, id: \.self) { index in
                                if store.spec.spells.indices.contains(index) {
                                    let spell = store.spec.spells[index]
                                    HStack(spacing: 8) {
                                        SpellIconView(spellId: spell.spellId, name: spell.name)
                                        TextField("名称", text: Binding(
                                            get: { store.spec.spells.indices.contains(index) ? store.spec.spells[index].name : "" },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].name = $0 }
                                        ))
                                        .textFieldStyle(.roundedBorder)
                                        .frame(minWidth: 140, maxWidth: .infinity)

                                        TextField("spellId", text: Binding(
                                            get: {
                                                guard store.spec.spells.indices.contains(index) else { return "" }
                                                let id = store.spec.spells[index].spellId
                                                return id == 0 ? "" : String(id)
                                            },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].spellId = Int64($0.trimmed()) ?? 0 }
                                        ))
                                        .textFieldStyle(.roundedBorder)
                                        .frame(width: 88)

                                        Toggle("", isOn: Binding(
                                            get: { store.spec.spells.indices.contains(index) ? store.spec.spells[index].highPrecision : false },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].highPrecision = $0 }
                                        )).labelsHidden().frame(width: 44)

                                        Toggle("", isOn: Binding(
                                            get: { store.spec.spells.indices.contains(index) ? store.spec.spells[index].charge : false },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].charge = $0 }
                                        )).labelsHidden().frame(width: 40)

                                        Toggle("", isOn: Binding(
                                            get: { store.spec.spells.indices.contains(index) ? (store.spec.spells[index].castCount ?? 0) > 0 : false },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].castCount = $0 ? 1 : nil }
                                        )).labelsHidden().frame(width: 56)

                                        Toggle("", isOn: Binding(
                                            get: { store.spec.spells.indices.contains(index) ? store.spec.spells[index].showDuration : false },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].showDuration = $0 }
                                        )).labelsHidden().frame(width: 46)

                                        Toggle("", isOn: Binding(
                                            get: { store.spec.spells.indices.contains(index) ? store.spec.spells[index].forcedKnown : false },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].forcedKnown = $0 }
                                        )).labelsHidden().frame(width: 54)

                                        Toggle("", isOn: Binding(
                                            get: { store.spec.spells.indices.contains(index) ? store.spec.spells[index].inSpellBook : false },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].inSpellBook = $0 }
                                        )).labelsHidden().frame(width: 54)

                                        Toggle("", isOn: Binding(
                                            get: { store.spec.spells.indices.contains(index) ? store.spec.spells[index].useSpellName : false },
                                            set: { guard store.spec.spells.indices.contains(index) else { return }; store.spec.spells[index].useSpellName = $0 }
                                        )).labelsHidden().frame(width: 46)

                                        Button(role: .destructive) {
                                            guard store.spec.spells.indices.contains(index) else { return }
                                            store.spec.spells.remove(at: index)
                                        } label: {
                                            Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                                        }
                                        .buttonStyle(.borderless)
                                        .frame(width: 28)
                                    }
                                    .padding(.vertical, 2)
                                }
                            }
                            .onMove { from, to in
                                guard query.isEmpty else { return }
                                store.spec.spells.move(fromOffsets: from, toOffset: to)
                            }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack {
                Button {
                    query = ""
                    store.spec.spells.append(ClassBlocksStore.SpellEntry(spellId: 0))
                } label: {
                    Label("添加法术冷却", systemImage: "plus")
                }
                Spacer()
                Text("共 \(store.spec.spells.count) 项；未搜索时可拖动行排序")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }
}

// MARK: - 4. 物品冷却编辑器（独立全高视图 + 搜索 + 是否装备中）

struct ItemCooldownsEditor: View {
    @Bindable var store: ConfigEditorStore
    @State private var query = ""

    private var visibleIndices: [Int] {
        let q = query.trimmed()
        return store.spec.items.indices.filter { idx in
            guard !q.isEmpty else { return true }
            let item = store.spec.items[idx]
            return item.name.localizedCaseInsensitiveContains(q)
                || (item.itemId.map(String.init)?.contains(q) ?? false)
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                CompactSearchField(placeholder: "搜索 itemId 或名称", text: $query)
                    .frame(maxWidth: 260)
                Spacer()
                Text("名称可改为业务别名；图标始终按 itemId 匹配")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            Divider()

            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("图标").frame(width: 32)
                    Text("itemId").frame(width: 100, alignment: .leading)
                    Text("名称").frame(minWidth: 160, maxWidth: .infinity, alignment: .leading)
                    Text("高精度").frame(width: 54)
                    Text("是否装备中").frame(width: 72)
                    Text("").frame(width: 28)
                }
            }
            Divider()

            if visibleIndices.isEmpty {
                ContentUnavailableView(
                    query.isEmpty ? "暂无物品冷却" : "未找到匹配物品",
                    systemImage: "bag",
                    description: Text(query.isEmpty ? "点击下方「添加物品冷却」新增专精物品监控。" : "请调整搜索关键词。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(visibleIndices, id: \.self) { index in
                        if store.spec.items.indices.contains(index) {
                            let item = store.spec.items[index]
                            HStack(spacing: 8) {
                                SpellIconView(spellId: item.itemId, name: item.name, isItem: true)
                                TextField("itemId", text: Binding(
                                    get: { store.spec.items.indices.contains(index) ? (store.spec.items[index].itemId.map(String.init) ?? "") : "" },
                                    set: { guard store.spec.items.indices.contains(index) else { return }; store.spec.items[index].itemId = Int64($0.trimmed()) }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(width: 100)

                                TextField("名称", text: Binding(
                                    get: { store.spec.items.indices.contains(index) ? store.spec.items[index].name : "" },
                                    set: { guard store.spec.items.indices.contains(index) else { return }; store.spec.items[index].name = $0 }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(minWidth: 160, maxWidth: .infinity)

                                Toggle("", isOn: Binding(
                                    get: { store.spec.items.indices.contains(index) ? store.spec.items[index].highPrecision : false },
                                    set: { guard store.spec.items.indices.contains(index) else { return }; store.spec.items[index].highPrecision = $0 }
                                ))
                                .labelsHidden()
                                .frame(width: 54)

                                Toggle("", isOn: Binding(
                                    get: { store.spec.items.indices.contains(index) ? store.spec.items[index].isEquipped : false },
                                    set: { guard store.spec.items.indices.contains(index) else { return }; store.spec.items[index].isEquipped = $0 }
                                ))
                                .labelsHidden()
                                .frame(width: 72)

                                Button(role: .destructive) {
                                    guard store.spec.items.indices.contains(index) else { return }
                                    store.spec.items.remove(at: index)
                                } label: {
                                    Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                                }
                                .buttonStyle(.borderless)
                                .frame(width: 28)
                            }
                            .padding(.vertical, 2)
                        }
                    }
                    .onMove { from, to in
                        guard query.isEmpty else { return }
                        store.spec.items.move(fromOffsets: from, toOffset: to)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack {
                Button {
                    query = ""
                    store.spec.items.append(ClassBlocksStore.ItemEntry())
                } label: {
                    Label("添加物品冷却", systemImage: "plus")
                }
                Spacer()
                Text("共 \(store.spec.items.count) 项")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }
}

// MARK: - 5. 装备编辑器（19 槽位 × 6 指标 + 像素统计 + 全选/清空）

struct EquippedItemsEditor: View {
    @Bindable var store: ConfigEditorStore

    private var totalPixels: Int {
        EquippedItemLayout.totalPixelCount(store.spec.equippedItems)
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                StatusPill(
                    String(localized: "已启用 \(store.spec.equippedItems.count) 槽 · 共占 \(totalPixels) 格"),
                    tone: totalPixels > 0 ? .accent : .neutral
                )
                Spacer()
                Button("全选") { setAll(true) }.controlSize(.small)
                Button("全部取消") { setAll(false) }.controlSize(.small)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            Divider()

            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("槽位").frame(width: 36, alignment: .leading)
                    Text("部位").frame(minWidth: 76, maxWidth: .infinity, alignment: .leading)
                    Text("物品ID(2格)").frame(width: 72)
                    Text("冷却(1格)").frame(width: 64)
                    Text("类型(1格)").frame(width: 64)
                    Text("子类型(1格)").frame(width: 72)
                    Text("套装ID(2格)").frame(width: 72)
                    Text("临时附魔(2格)").frame(width: 82)
                }
            }
            Divider()

            List {
                ForEach(EquippedItemLayout.slots, id: \.id) { slotDef in
                    let supportsEnchant = EquippedItemLayout.supportsEnchantInfo(slotDef.id)
                    HStack(spacing: 8) {
                        Text("\(slotDef.id)")
                            .font(.caption.monospacedDigit())
                            .foregroundStyle(.secondary)
                            .frame(width: 36, alignment: .leading)
                        Text(slotDef.name)
                            .font(.callout)
                            .frame(minWidth: 76, maxWidth: .infinity, alignment: .leading)
                        Toggle("", isOn: toggleBinding(slotDef.id, keyPath: \.itemId)).labelsHidden().frame(width: 72)
                        Toggle("", isOn: toggleBinding(slotDef.id, keyPath: \.cooldown)).labelsHidden().frame(width: 64)
                        Toggle("", isOn: toggleBinding(slotDef.id, keyPath: \.itemType)).labelsHidden().frame(width: 64)
                        Toggle("", isOn: toggleBinding(slotDef.id, keyPath: \.itemSubType)).labelsHidden().frame(width: 72)
                        Toggle("", isOn: toggleBinding(slotDef.id, keyPath: \.setID)).labelsHidden().frame(width: 72)
                        if supportsEnchant {
                            Toggle("", isOn: toggleBinding(slotDef.id, keyPath: \.enchantInfo)).labelsHidden().frame(width: 82)
                        } else {
                            Text("—").foregroundStyle(.tertiary).frame(width: 82)
                        }
                    }
                    .padding(.vertical, 2)
                }
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))

            Divider()
            Text("物品ID / 套装ID / 临时附魔各占 2 格 RGB24；冷却 / 类型 / 子类型各占 1 格；临时附魔仅主手(16)/副手(17)可用。")
                .font(.caption)
                .foregroundStyle(.secondary)
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
        }
    }

    private func setAll(_ enabled: Bool) {
        if !enabled {
            store.spec.equippedItems = [:]
            return
        }
        var next: [Int: EquippedItemSlot] = [:]
        for slotDef in EquippedItemLayout.slots {
            next[slotDef.id] = EquippedItemSlot(
                itemId: true,
                cooldown: true,
                itemType: true,
                itemSubType: true,
                setID: true,
                enchantInfo: EquippedItemLayout.supportsEnchantInfo(slotDef.id)
            )
        }
        store.spec.equippedItems = next
    }

    private func toggleBinding(_ slotId: Int, keyPath: WritableKeyPath<EquippedItemSlot, Bool>) -> Binding<Bool> {
        Binding(
            get: { store.spec.equippedItems[slotId]?[keyPath: keyPath] ?? false },
            set: { val in
                var entry = store.spec.equippedItems[slotId] ?? EquippedItemSlot()
                entry[keyPath: keyPath] = val
                entry = EquippedItemLayout.normalize(slot: slotId, entry: entry)
                if entry.isEmpty { store.spec.equippedItems.removeValue(forKey: slotId) } else { store.spec.equippedItems[slotId] = entry }
            }
        )
    }
}

// MARK: - 5.1 图腾编辑器（6 槽位 × 3 指标 + 像素统计 + 全选/清空）

struct TotemsEditor: View {
    @Bindable var store: ConfigEditorStore

    private var totalPixels: Int {
        TotemLayout.totalPixelCount(store.spec.totems)
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                StatusPill(
                    String(localized: "已启用 \(store.spec.totems.count) 槽 · 共占 \(totalPixels) 格"),
                    tone: totalPixels > 0 ? .accent : .neutral
                )
                Spacer()
                Button("全选") { setAll(true) }.controlSize(.small)
                Button("全部取消") { setAll(false) }.controlSize(.small)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            Divider()

            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("槽位").frame(width: 48, alignment: .leading)
                    Text("名称").frame(minWidth: 100, maxWidth: .infinity, alignment: .leading)
                    Text("存在(1格)").frame(width: 80)
                    Text("法术ID(2格)").frame(width: 88)
                    Text("剩余时间(1格)").frame(width: 92)
                }
            }
            Divider()

            List {
                ForEach(1...TotemLayout.slotCount, id: \.self) { slot in
                    HStack(spacing: 8) {
                        Text("\(slot)")
                            .font(.caption.monospacedDigit())
                            .foregroundStyle(.secondary)
                            .frame(width: 48, alignment: .leading)
                        Text(TotemLayout.slotLabel(slot))
                            .font(.callout)
                            .frame(minWidth: 100, maxWidth: .infinity, alignment: .leading)
                        Toggle("", isOn: toggleBinding(slot, keyPath: \.haveTotem)).labelsHidden().frame(width: 80)
                        Toggle("", isOn: toggleBinding(slot, keyPath: \.spellID)).labelsHidden().frame(width: 88)
                        Toggle("", isOn: toggleBinding(slot, keyPath: \.duration)).labelsHidden().frame(width: 92)
                    }
                    .padding(.vertical, 2)
                }
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))

            Divider()
            Text("法术ID 占 2 格 RGB24；存在 / 剩余时间各占 1 格；仅萨满 / 猎人等拥有图腾槽位的职业有效。")
                .font(.caption)
                .foregroundStyle(.secondary)
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
        }
    }

    private func setAll(_ enabled: Bool) {
        if !enabled {
            store.spec.totems = [:]
            return
        }
        var next: [Int: TotemSlot] = [:]
        for slot in 1...TotemLayout.slotCount {
            next[slot] = TotemSlot(haveTotem: true, spellID: true, duration: true)
        }
        store.spec.totems = next
    }

    private func toggleBinding(_ slot: Int, keyPath: WritableKeyPath<TotemSlot, Bool>) -> Binding<Bool> {
        Binding(
            get: { store.spec.totems[slot]?[keyPath: keyPath] ?? false },
            set: { val in
                var entry = store.spec.totems[slot] ?? TotemSlot()
                entry[keyPath: keyPath] = val
                if entry.isEmpty { store.spec.totems.removeValue(forKey: slot) } else { store.spec.totems[slot] = entry }
            }
        )
    }
}

// MARK: - 5.2 属性编辑器（按版本过滤支持的角色属性 + 像素统计 + 全选/清空）

struct StatsEditor: View {
    @Bindable var store: ConfigEditorStore

    private var supportedStats: [PlayerStatLayout.StatDefinition] {
        PlayerStatLayout.supportedStats(isForever: store.isForever)
    }

    private var enabledCount: Int {
        supportedStats.filter { store.spec.stats.contains($0.key) }.count
    }

    private var totalPixels: Int {
        PlayerStatLayout.totalPixelCount(store.spec.stats, isForever: store.isForever)
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                StatusPill(
                    String(localized: "已启用 \(enabledCount) 项 · 共占 \(totalPixels) 格"),
                    tone: totalPixels > 0 ? .accent : .neutral
                )
                Spacer()
                Button("全选") { setAll(true) }.controlSize(.small)
                Button("全部取消") { setAll(false) }.controlSize(.small)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            Divider()

            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("启用").frame(width: 48)
                    Text("属性").frame(minWidth: 120, maxWidth: .infinity, alignment: .leading)
                    Text("字段名").frame(width: 150, alignment: .leading)
                    Text("类型").frame(width: 80, alignment: .leading)
                    Text("像素").frame(width: 56, alignment: .trailing)
                }
            }
            Divider()

            List {
                ForEach(supportedStats, id: \.key) { def in
                    HStack(spacing: 8) {
                        Toggle("", isOn: toggleBinding(def.key)).labelsHidden().frame(width: 48)
                        Text(def.label)
                            .font(.callout)
                            .frame(minWidth: 120, maxWidth: .infinity, alignment: .leading)
                        Text(PlayerStatLayout.fieldKey(def.key))
                            .font(.caption.monospaced())
                            .foregroundStyle(.secondary)
                            .frame(width: 150, alignment: .leading)
                        Text(def.isPercent ? "百分比" : (def.unitSuffix ?? (def.valueType == "centiseconds" ? "小数" : "整数")))
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .frame(width: 80, alignment: .leading)
                        Text("\(PlayerStatLayout.pixelsPerStat) 格")
                            .font(.caption.monospacedDigit())
                            .foregroundStyle(.secondary)
                            .frame(width: 56, alignment: .trailing)
                    }
                    .padding(.vertical, 2)
                }
            }
            .listStyle(.inset(alternatesRowBackgrounds: true))

            Divider()
            Text("每项属性占 \(PlayerStatLayout.pixelsPerStat) 格 RGB24；自动根据当前编辑版本显示正式服或永久服支持的属性列表。")
                .font(.caption)
                .foregroundStyle(.secondary)
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
        }
    }

    private func setAll(_ enabled: Bool) {
        if enabled {
            for def in supportedStats {
                store.spec.stats.insert(def.key)
            }
        } else {
            for def in supportedStats {
                store.spec.stats.remove(def.key)
            }
        }
    }

    private func toggleBinding(_ key: String) -> Binding<Bool> {
        Binding(
            get: { store.spec.stats.contains(key) },
            set: { val in
                if val { store.spec.stats.insert(key) } else { store.spec.stats.remove(key) }
            }
        )
    }
}

// MARK: - 6. 天赋与 Traits 编辑器（支持双版本 Traits + 搜索）

struct TalentsAndTraitsEditor: View {
    @Bindable var store: ConfigEditorStore
    @State private var query = ""

    private var visibleIndices: [Int] {
        let q = query.trimmed()
        return store.spec.talents.indices.filter { idx in
            guard !q.isEmpty else { return true }
            let t = store.spec.talents[idx]
            return t.name.localizedCaseInsensitiveContains(q) || String(t.spellId).contains(q)
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            // Traits 选项卡片（正式服与无限服均支持，文案按版本适配）
            VStack(alignment: .leading, spacing: 6) {
                FlowLayout(horizontalSpacing: 18, verticalSpacing: 6) {
                    Toggle(
                        store.isForever ? "天赋树花费 (spent，3 格)" : "天赋树花费 (spent，通用+专精 2 格)",
                        isOn: traitsBinding(\.spent)
                    )
                    Toggle(
                        store.isForever ? "全部天赋点数 (ranks，每项 3 格)" : "全部天赋点数 (ranks，通用+专精每项 3 格)",
                        isOn: traitsBinding(\.ranks)
                    )
                }
                Text(store.isForever
                     ? "无限服 traits：启用后先占 1 格输出总天赋数；spent 占 3 格，ranks 按总天赋数×3 格输出（法术 ID 2 格 + 花费 1 格）。"
                     : "正式服 traits（通用+专精，不含英雄天赋）：启用后先占 1 格输出总天赋数；spent 占 2 格；ranks 额外占 1 格通用天赋数并按总天赋数×3 格输出。")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
            .background(Color(nsColor: .controlBackgroundColor).opacity(0.4))

            Divider()

            HStack(spacing: 10) {
                CompactSearchField(placeholder: "搜索法术 ID 或天赋名称", text: $query)
                    .frame(maxWidth: 260)
                Spacer()
                Text("每个天赋占 1 像素，已学习为 1，未学习为 0")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
            Divider()

            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("图标").frame(width: 32)
                    Text("天赋名称").frame(minWidth: 160, maxWidth: .infinity, alignment: .leading)
                    Text("法术 ID").frame(width: 110, alignment: .leading)
                    Text("").frame(width: 28)
                }
            }
            Divider()

            if visibleIndices.isEmpty {
                ContentUnavailableView(
                    query.isEmpty ? "暂无天赋监控" : "未找到匹配天赋",
                    systemImage: "star.circle",
                    description: Text(query.isEmpty ? "点击下方「添加天赋」新增指定法术天赋判断。" : "请调整搜索关键词。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(visibleIndices, id: \.self) { index in
                        let talent = store.spec.talents[index]
                        HStack(spacing: 8) {
                            SpellIconView(spellId: talent.spellId, name: talent.name)
                            TextField("名称", text: Binding(
                                get: { store.spec.talents[index].name },
                                set: { store.spec.talents[index].name = $0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(minWidth: 160, maxWidth: .infinity)

                            TextField("spellId", text: Binding(
                                get: { store.spec.talents[index].spellId == 0 ? "" : String(store.spec.talents[index].spellId) },
                                set: { store.spec.talents[index].spellId = Int64($0.trimmed()) ?? 0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 110)

                            Button(role: .destructive) {
                                store.spec.talents.remove(at: index)
                            } label: {
                                Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                            .frame(width: 28)
                        }
                        .padding(.vertical, 2)
                    }
                    .onMove { from, to in
                        guard query.isEmpty else { return }
                        store.spec.talents.move(fromOffsets: from, toOffset: to)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack {
                Button {
                    query = ""
                    store.spec.talents.append(ClassBlocksStore.TalentEntry(spellId: 0, name: ""))
                } label: {
                    Label("添加天赋", systemImage: "plus")
                }
                Spacer()
                Text("共 \(store.spec.talents.count) 项")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }

    private func traitsBinding(_ keyPath: WritableKeyPath<TraitsConfig, Bool>) -> Binding<Bool> {
        Binding(
            get: { store.spec.traits?[keyPath: keyPath] ?? false },
            set: { val in
                var cfg = store.spec.traits ?? TraitsConfig()
                cfg[keyPath: keyPath] = val
                store.spec.traits = cfg.hasAny ? cfg : nil
            }
        )
    }
}

// MARK: - 7. 替换技编辑器（独立全高视图）

struct OverridesEditor: View {
    @Bindable var store: ConfigEditorStore

    var body: some View {
        VStack(spacing: 0) {
            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("图标").frame(width: 32)
                    Text("原始名称").frame(width: 140, alignment: .leading)
                    Text("原始 ID(0)").frame(width: 96, alignment: .leading)
                    Text("替换目标 ID 1–5（逗号分隔）").frame(minWidth: 160, maxWidth: .infinity, alignment: .leading)
                    Text("").frame(width: 28)
                }
            }
            Divider()

            if store.spec.overrides.isEmpty {
                ContentUnavailableView(
                    "暂无替换技映射",
                    systemImage: "arrow.triangle.swap",
                    description: Text("未替换或未命中时返回 0，命中目标返回对应序号 1–5。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(Array(store.spec.overrides.enumerated()), id: \.offset) { index, entry in
                        HStack(spacing: 8) {
                            SpellIconView(spellId: entry.originalId, name: entry.name)
                            TextField("名称", text: Binding(
                                get: { store.spec.overrides[index].name },
                                set: { store.spec.overrides[index].name = $0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 140)

                            TextField("originalId", text: Binding(
                                get: { store.spec.overrides[index].originalId == 0 ? "" : String(store.spec.overrides[index].originalId) },
                                set: { store.spec.overrides[index].originalId = Int64($0.trimmed()) ?? 0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 96)

                            TextField("目标 IDs，例如 12345, 67890", text: Binding(
                                get: { entry.targetIds.compactMap { $0 }.map(String.init).joined(separator: ", ") },
                                set: { text in
                                    var padded: [Int64?] = AurasEditor.parseIds(text).prefix(OverrideSpellLayout.targetCount).map { Optional($0) }
                                    while padded.count < OverrideSpellLayout.targetCount { padded.append(nil) }
                                    store.spec.overrides[index].targetIds = padded
                                }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(minWidth: 160, maxWidth: .infinity)

                            Button(role: .destructive) {
                                store.spec.overrides.remove(at: index)
                            } label: {
                                Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                            .frame(width: 28)
                        }
                        .padding(.vertical, 2)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack {
                Button {
                    store.spec.overrides.append(ClassBlocksStore.OverrideEntry(name: "", originalId: 0))
                } label: {
                    Label("添加替换技", systemImage: "plus")
                }
                Spacer()
                Text("未替换返回 0，命中目标返回对应列号 1–5；名称和原始 ID 不可重复")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }
}

// MARK: - 8. 技能列队编辑器（独立全高视图）

struct CurrentQueueEditor: View {
    @Bindable var store: ConfigEditorStore
    @State private var newCurrentText = ""

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 8) {
                TextField("输入技能 ID 或名称（如 12345 或 猛击）", text: $newCurrentText)
                    .textFieldStyle(.roundedBorder)
                    .onSubmit(addCurrent)
                Button("添加", action: addCurrent)
                    .buttonStyle(.borderedProminent)
                    .disabled(newCurrentText.trimmed().isEmpty)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
            Divider()

            if store.spec.current.isEmpty {
                ContentUnavailableView(
                    "暂无技能列队监控",
                    systemImage: "list.bullet",
                    description: Text("输入技能 ID 或名称，游戏内处于 C_Spell.IsCurrentSpell 列队状态时值为 1。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(Array(store.spec.current.enumerated()), id: \.offset) { index, item in
                        HStack(spacing: 10) {
                            SpellIconView(spellId: Int64(item), name: item)
                            Text(item).font(.callout)
                            Spacer()
                            Button(role: .destructive) {
                                store.spec.current.remove(at: index)
                            } label: {
                                Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                        }
                        .padding(.vertical, 2)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack {
                Text("共 \(store.spec.current.count) 项 · 列队中为 1，否则为 0")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                Spacer()
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }

    private func addCurrent() {
        let v = newCurrentText.trimmed()
        guard !v.isEmpty else { return }
        if !store.spec.current.contains(v) {
            store.spec.current.append(v)
        }
        newCurrentText = ""
    }
}

// MARK: - 8b. 技能可用编辑器（IsSpellUsable）

struct UsableSpellsEditor: View {
    @Bindable var store: ConfigEditorStore
    @State private var newUsableText = ""
    @State private var newInsufficientPower = false

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 8) {
                TextField("输入技能 ID 或名称（如 7384 或 压制）", text: $newUsableText)
                    .textFieldStyle(.roundedBorder)
                    .onSubmit(addUsable)
                Toggle("insufficientPower", isOn: $newInsufficientPower)
                    .toggleStyle(.checkbox)
                Button("添加", action: addUsable)
                    .buttonStyle(.borderedProminent)
                    .disabled(newUsableText.trimmed().isEmpty)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
            Divider()

            if store.spec.usable.isEmpty {
                ContentUnavailableView(
                    "暂无技能可用监控",
                    systemImage: "checkmark.circle",
                    description: Text("输入技能 ID 或名称，游戏内 IsSpellUsable 可用时为 1；勾选 insufficientPower 时能量不足也视为 1。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(Array(store.spec.usable.enumerated()), id: \.offset) { index, item in
                        HStack(spacing: 10) {
                            SpellIconView(spellId: Int64(item.identifier), name: item.identifier)
                            Text(item.identifier).font(.callout)
                            Spacer()
                            Toggle("insufficientPower", isOn: Binding(
                                get: { store.spec.usable[index].insufficientPower },
                                set: { store.spec.usable[index].insufficientPower = $0 }
                            ))
                            .toggleStyle(.checkbox)
                            Button(role: .destructive) {
                                store.spec.usable.remove(at: index)
                            } label: {
                                Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                        }
                        .padding(.vertical, 2)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack {
                Text("共 \(store.spec.usable.count) 项 · 可用为 1，否则为 0")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                Spacer()
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }

    private func addUsable() {
        let v = newUsableText.trimmed()
        guard !v.isEmpty else { return }
        if !store.spec.usable.contains(where: { $0.identifier == v }) {
            store.spec.usable.append(UsableSpellLayout.Entry(identifier: v, insufficientPower: newInsufficientPower))
        }
        newUsableText = ""
        newInsufficientPower = false
    }
}

// MARK: - 9. 首领时间轴编辑器（正式服专用独立视图）

struct TimelineEditor: View {
    @Bindable var store: ConfigEditorStore

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                HIGCard(padding: 16) {
                    VStack(alignment: .leading, spacing: 10) {
                        HStack {
                            VStack(alignment: .leading, spacing: 3) {
                                Text("正式服首领时间轴")
                                    .font(.headline)
                                Text("启用后将按剩余时间排序，输出最多 \(EncounterTimelineStateLayout.slotCount) 个即将触发的首领时间轴事件。")
                                    .font(.callout)
                                    .foregroundStyle(.secondary)
                            }
                            Spacer()
                            Toggle("", isOn: Binding(
                                get: { store.spec.timeline == true },
                                set: { store.spec.timeline = $0 ? true : nil }
                            ))
                            .labelsHidden()
                            .toggleStyle(.switch)
                        }
                        Divider()
                        HStack(spacing: 16) {
                            StatusPill(
                                String(localized: "占用 \(store.spec.timeline == true ? EncounterTimelineStateLayout.pixelCount : 0) 格主行像素"),
                                tone: store.spec.timeline == true ? .accent : .neutral
                            )
                            Text("每槽占用 3 格（法术 ID 2 格 RGB24 + 剩余时间 1 格），可在条件中使用 timeline.any.* 或 时间轴1..5 字段。")
                                .font(.caption)
                                .foregroundStyle(.secondary)
                        }
                    }
                }
            }
            .padding(16)
        }
    }
}

// MARK: - 10. 队伍编辑器（修复字段键匹配 + 彻底消除 12 开关横向重叠）

struct GroupEditor: View {
    @Bindable var store: ConfigEditorStore

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 12) {
                Toggle("启用 40 人队伍扫描（Row 1 独立队伍行）", isOn: Binding(
                    get: { store.spec.group?.groupSwitch ?? false },
                    set: { on in
                        if var g = store.spec.group {
                            g.groupSwitch = on
                            store.spec.group = g
                        } else if on {
                            store.spec.group = ClassBlocksStore.GroupBlocks(groupSwitch: true)
                        }
                    }
                ))
                .toggleStyle(.switch)
                Spacer()
                if let group = store.spec.group {
                    StatusPill(
                        group.groupSwitch
                            ? String(localized: "字段 \(group.state.count) · 光环 \(group.auras.count)")
                            : String(localized: "已关闭"),
                        tone: group.groupSwitch ? .accent : .neutral
                    )
                }
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 10)

            if let group = store.spec.group {
                Divider()
                // 队伍基础字段与驱散开关（FlowLayout 自动折行，绝不遮挡）
                VStack(alignment: .leading, spacing: 10) {
                    VStack(alignment: .leading, spacing: 6) {
                        Text("队员状态与驱散字段")
                            .font(.caption.weight(.semibold))
                            .foregroundStyle(.secondary)
                        FlowLayout(horizontalSpacing: 14, verticalSpacing: 6) {
                            ForEach(GroupStateLayout.supportedFields, id: \.self) { field in
                                let required = GroupStateLayout.requiredFields.contains(field)
                                Toggle(GroupStateLayout.displayName(field), isOn: Binding(
                                    get: { group.state.contains(field) },
                                    set: { on in
                                        var g = group
                                        if on {
                                            if !g.state.contains(field) { g.state.append(field) }
                                        } else if !required {
                                            g.state.removeAll { $0 == field }
                                        }
                                        store.spec.group = g
                                    }
                                ))
                                .disabled(required)
                                .controlSize(.small)
                            }
                        }
                    }

                    Divider()

                    // 队伍减益槽 1–3：每个槽位独占一行，彻底解决旧版 12 开关横排重叠问题
                    VStack(alignment: .leading, spacing: 6) {
                        Text("队伍减益槽（1–\(GroupStateLayout.debuffSlotCount)）")
                            .font(.caption.weight(.semibold))
                            .foregroundStyle(.secondary)
                        ForEach(1...GroupStateLayout.debuffSlotCount, id: \.self) { slot in
                            HStack(spacing: 12) {
                                Text(GroupStateLayout.debuffSlotLabel(rank: slot))
                                    .font(.caption.weight(.medium))
                                    .frame(width: 44, alignment: .leading)
                                FlowLayout(horizontalSpacing: 14, verticalSpacing: 4) {
                                    Toggle("剩余时间", isOn: groupDebuffBinding(slot, \.remainingDuration)).controlSize(.small)
                                    Toggle("最大时间", isOn: groupDebuffBinding(slot, \.totalDurationTime)).controlSize(.small)
                                    Toggle("图标顶部", isOn: groupDebuffBinding(slot, \.icon)).controlSize(.small)
                                    Toggle("仅玩家施放", isOn: groupDebuffBinding(slot, \.isPlayer)).controlSize(.small)
                                }
                            }
                        }
                    }
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 10)
                .background(Color(nsColor: .controlBackgroundColor).opacity(0.4))

                Divider()
                TableColumnHeaderBar(horizontalPadding: 16) {
                    HStack(spacing: 8) {
                        Text("图标").frame(width: 32)
                        Text("队伍光环名称").frame(width: 140, alignment: .leading)
                        Text("spellId").frame(width: 90, alignment: .leading)
                        Text("spellIds（逗号分隔）").frame(minWidth: 110, maxWidth: .infinity, alignment: .leading)
                        Text("显示层数").frame(width: 56)
                        Text("高精度").frame(width: 46)
                        Text("").frame(width: 28)
                    }
                }
                Divider()

                if group.auras.isEmpty {
                    ContentUnavailableView(
                        "暂无队伍光环",
                        systemImage: "person.3",
                        description: Text("点击下方「添加队伍光环」监控 40 人队伍成员的增益或减益。")
                    )
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                } else {
                    List {
                        ForEach(Array(group.auras.enumerated()), id: \.offset) { index, aura in
                            HStack(spacing: 8) {
                                SpellIconView(spellId: aura.spellId ?? aura.spellIds.first, name: aura.name)
                                TextField("名称", text: Binding(
                                    get: { store.spec.group?.auras[index].name ?? "" },
                                    set: { store.spec.group?.auras[index].name = $0 }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(width: 140)

                                TextField("spellId", text: Binding(
                                    get: { store.spec.group?.auras[index].spellId.map(String.init) ?? "" },
                                    set: { store.spec.group?.auras[index].spellId = Int64($0.trimmed()) }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(width: 90)

                                TextField("逗号分隔", text: Binding(
                                    get: { (store.spec.group?.auras[index].spellIds ?? []).map(String.init).joined(separator: ", ") },
                                    set: { store.spec.group?.auras[index].spellIds = AurasEditor.parseIds($0) }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(minWidth: 110, maxWidth: .infinity)

                                Toggle("", isOn: Binding(
                                    get: { (store.spec.group?.auras[index].maxApps ?? 0) > 0 },
                                    set: { store.spec.group?.auras[index].maxApps = $0 ? 1 : nil }
                                ))
                                .labelsHidden()
                                .frame(width: 56)

                                Toggle("", isOn: Binding(
                                    get: { store.spec.group?.auras[index].highPrecision ?? false },
                                    set: { store.spec.group?.auras[index].highPrecision = $0 }
                                ))
                                .labelsHidden()
                                .frame(width: 46)

                                Button(role: .destructive) {
                                    store.spec.group?.auras.remove(at: index)
                                } label: {
                                    Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                                }
                                .buttonStyle(.borderless)
                                .frame(width: 28)
                            }
                            .padding(.vertical, 2)
                        }
                        .onMove { from, to in store.spec.group?.auras.move(fromOffsets: from, toOffset: to) }
                    }
                    .listStyle(.inset(alternatesRowBackgrounds: true))
                }

                Divider()
                HStack {
                    Button { store.spec.group?.auras.append(ClassBlocksStore.GroupAuraEntry()) } label: {
                        Label("添加队伍光环", systemImage: "plus")
                    }
                    Spacer()
                    Text("队伍成员 1–40 共用独立 Row 1，每增加 1 项队员字段占 40 格")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
            } else {
                ContentUnavailableView(
                    "未启用队伍扫描",
                    systemImage: "person.3",
                    description: Text("打开上方开关以启用 40 人队伍实时生命值、驱散与光环扫描。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
    }

    private func groupDebuffBinding(_ slot: Int, _ keyPath: WritableKeyPath<GroupDebuffSlot, Bool>) -> Binding<Bool> {
        Binding(
            get: { store.spec.group?.debuffs[slot]?[keyPath: keyPath] ?? false },
            set: { val in
                guard var g = store.spec.group else { return }
                var d = g.debuffs[slot] ?? GroupDebuffSlot()
                d[keyPath: keyPath] = val
                if d.isEmpty { g.debuffs.removeValue(forKey: slot) } else { g.debuffs[slot] = d }
                store.spec.group = g
            }
        )
    }
}

// MARK: - 11. 姓名板编辑器（FlowLayout 防折行重叠 + 姓名板光环）

struct NameplatesEditor: View {
    @Bindable var store: ConfigEditorStore

    private var supportsImprovedGarrote: Bool {
        NameplateStateLayout.supportsImprovedGarrote(
            isForever: store.isForever,
            classId: store.selectedClassId,
            specIndex: store.selectedSpecId
        )
    }

    var body: some View {
        let np = store.spec.nameplates ?? ClassBlocksStore.NameplateBlocks()
        VStack(spacing: 0) {
            HStack(spacing: 12) {
                Toggle("姓名板扫描（第 2 行 / Row 1 · 强制开启）", isOn: .constant(true))
                    .toggleStyle(.switch)
                    .disabled(true)
                Spacer()
                StatusPill(String(localized: "光环 \(np.auras.count) 项"), tone: .accent)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 10)

            Divider()
            FlowLayout(horizontalSpacing: 16, verticalSpacing: 8) {
                Toggle("仇恨值", isOn: Binding(get: { np.threat == true }, set: {
                    var next = store.spec.nameplates ?? ClassBlocksStore.NameplateBlocks()
                    next.threat = $0 ? true : nil
                    store.spec.nameplates = next
                }))
                Toggle("施法技能", isOn: Binding(get: { np.castSpell == true }, set: {
                    var next = store.spec.nameplates ?? ClassBlocksStore.NameplateBlocks()
                    next.castSpell = $0 ? true : nil
                    store.spec.nameplates = next
                }))
                Toggle("施法倒计时", isOn: Binding(get: { np.castCountdown == true }, set: {
                    var next = store.spec.nameplates ?? ClassBlocksStore.NameplateBlocks()
                    next.castCountdown = $0 ? true : nil
                    store.spec.nameplates = next
                }))
                Toggle("目标", isOn: Binding(get: { np.target == true }, set: {
                    var next = store.spec.nameplates ?? ClassBlocksStore.NameplateBlocks()
                    next.target = $0 ? true : nil
                    store.spec.nameplates = next
                }))
                if supportsImprovedGarrote || np.improvedGarrote == true {
                    Toggle("强化锁喉", isOn: Binding(get: { np.improvedGarrote != false }, set: {
                        var next = store.spec.nameplates ?? ClassBlocksStore.NameplateBlocks()
                        next.improvedGarrote = $0
                        store.spec.nameplates = next
                    }))
                }
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
            .background(Color(nsColor: .controlBackgroundColor).opacity(0.4))

            Divider()
            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("图标").frame(width: 32)
                    Text("姓名板光环名称").frame(width: 140, alignment: .leading)
                    Text("spellId").frame(width: 90, alignment: .leading)
                    Text("spellIds（逗号分隔）").frame(minWidth: 110, maxWidth: .infinity, alignment: .leading)
                    Text("显示层数").frame(width: 56)
                    Text("高精度").frame(width: 46)
                    Text("").frame(width: 28)
                }
            }
            Divider()

            if np.auras.isEmpty {
                    ContentUnavailableView(
                        "暂无姓名板光环",
                        systemImage: "rectangle.stack.person.crop",
                        description: Text("点击下方「添加姓名板光环」监控敌对目标的 DoT 或减益。")
                    )
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                } else {
                    List {
                        ForEach(Array(np.auras.enumerated()), id: \.offset) { index, aura in
                            HStack(spacing: 8) {
                                SpellIconView(spellId: aura.spellId ?? aura.spellIds.first, name: aura.name)
                                TextField("名称", text: Binding(
                                    get: { store.spec.nameplates?.auras[index].name ?? "" },
                                    set: { store.spec.nameplates?.auras[index].name = $0 }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(width: 140)

                                TextField("spellId", text: Binding(
                                    get: { store.spec.nameplates?.auras[index].spellId.map(String.init) ?? "" },
                                    set: { store.spec.nameplates?.auras[index].spellId = Int64($0.trimmed()) }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(width: 90)

                                TextField("逗号分隔", text: Binding(
                                    get: { (store.spec.nameplates?.auras[index].spellIds ?? []).map(String.init).joined(separator: ", ") },
                                    set: { store.spec.nameplates?.auras[index].spellIds = AurasEditor.parseIds($0) }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(minWidth: 110, maxWidth: .infinity)

                                Toggle("", isOn: Binding(
                                    get: { (store.spec.nameplates?.auras[index].maxApps ?? 0) > 0 },
                                    set: { store.spec.nameplates?.auras[index].maxApps = $0 ? 1 : nil }
                                ))
                                .labelsHidden()
                                .frame(width: 56)

                                Toggle("", isOn: Binding(
                                    get: { store.spec.nameplates?.auras[index].highPrecision ?? false },
                                    set: { store.spec.nameplates?.auras[index].highPrecision = $0 }
                                ))
                                .labelsHidden()
                                .frame(width: 46)

                                Button(role: .destructive) {
                                    store.spec.nameplates?.auras.remove(at: index)
                                } label: {
                                    Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                                }
                                .buttonStyle(.borderless)
                                .frame(width: 28)
                            }
                            .padding(.vertical, 2)
                        }
                        .onMove { from, to in store.spec.nameplates?.auras.move(fromOffsets: from, toOffset: to) }
                    }
                    .listStyle(.inset(alternatesRowBackgrounds: true))
                }

            Divider()
            HStack {
                Button {
                    var next = store.spec.nameplates ?? ClassBlocksStore.NameplateBlocks()
                    next.auras.append(ClassBlocksStore.AuraEntry())
                    store.spec.nameplates = next
                } label: {
                    Label("添加姓名板光环", systemImage: "plus")
                }
                Spacer()
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }
}

// MARK: - 12 & 13. 技能列表 / 物品列表（两行顶栏防碰撞 + 数据库分栏）

struct SpellsListEditor: View {
    @Environment(AppModel.self) private var model
    @Bindable var store: ConfigEditorStore
    @State private var filter = ""
    @State private var message: String?

    var body: some View {
        HSplitView {
            VStack(spacing: 0) {
                VStack(alignment: .leading, spacing: 6) {
                    HStack(spacing: 8) {
                        Text("技能列表").font(.headline)
                        StatusPill("\(store.editableSpellsList.count)", tone: .neutral)
                        Spacer()
                        Text("仅编辑索引 1–100").font(.caption).foregroundStyle(.secondary)
                    }
                    CompactSearchField(placeholder: "筛选法术 ID、索引或名称", text: $filter)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 8)
                Divider()

                TableColumnHeaderBar(horizontalPadding: 14) {
                    HStack(spacing: 8) {
                        Text("图标").frame(width: 32)
                        Text("法术 ID").frame(width: 82, alignment: .leading)
                        Text("索引").frame(width: 48, alignment: .leading)
                        if store.isForever { Text("Rank").frame(width: 48, alignment: .leading) }
                        Text("名称").frame(minWidth: 90, maxWidth: .infinity, alignment: .leading)
                        Text("").frame(width: 24)
                    }
                }
                Divider()

                List {
                    ForEach(Array((store.document?.spellsList ?? []).enumerated()).filter { visible($0.element) }, id: \.offset) { index, entry in
                        HStack(spacing: 8) {
                            SpellIconView(spellId: entry.spellId, name: entry.name)
                            TextField("法术 ID", text: Binding(
                                get: { String(entry.spellId) },
                                set: { store.document?.spellsList[index].spellId = Int64($0.trimmed()) ?? 0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 82)

                            TextField("索引", text: Binding(
                                get: { String(entry.index) },
                                set: { store.document?.spellsList[index].index = Int($0.trimmed()) ?? 0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 48)

                            if store.isForever {
                                TextField("Rank", text: Binding(
                                    get: { entry.rank.map(String.init) ?? "" },
                                    set: { store.document?.spellsList[index].rank = Int($0.trimmed()) }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(width: 48)
                            }

                            TextField("名称", text: Binding(
                                get: { entry.name },
                                set: { store.document?.spellsList[index].name = $0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(minWidth: 90, maxWidth: .infinity)

                            Button(role: .destructive) {
                                store.deleteSpellsListEntry(entry)
                            } label: {
                                Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                            .frame(width: 24)
                        }
                        .padding(.vertical, 2)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))

                if let message {
                    Divider()
                    Text(message)
                        .font(.caption)
                        .foregroundStyle(.orange)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                }
            }
            .frame(minWidth: Layout.innerPrimaryMin)

            DatabaseSearchPane(
                title: "技能数据库",
                placeholder: "搜索 spellId 或名称",
                suggestions: model.iconCatalog.spellSuggestions,
                isItem: false,
                available: model.iconCatalog.isPackageAvailable
            ) { id, name in
                message = store.addSpellFromDatabase(spellId: id, name: name)
            }
            .frame(minWidth: Layout.innerSecondaryMin)
        }
    }

    private func visible(_ e: ClassBlocksStore.SpellsListEntry) -> Bool {
        guard (1...100).contains(e.index) || e.isNew else { return false }
        return filter.isEmpty
            || String(e.spellId).contains(filter)
            || String(e.index) == filter
            || e.name.localizedCaseInsensitiveContains(filter)
    }
}

struct ItemsListEditor: View {
    @Environment(AppModel.self) private var model
    @Bindable var store: ConfigEditorStore
    @State private var filter = ""
    @State private var message: String?

    var body: some View {
        HSplitView {
            VStack(spacing: 0) {
                VStack(alignment: .leading, spacing: 6) {
                    HStack(spacing: 8) {
                        Text("物品列表").font(.headline)
                        StatusPill("\(store.document?.itemsList.count ?? 0)", tone: .neutral)
                        Spacer()
                        Text("当前职业 itemsList").font(.caption).foregroundStyle(.secondary)
                    }
                    CompactSearchField(placeholder: "筛选 itemId、索引或名称", text: $filter)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 8)
                Divider()

                TableColumnHeaderBar(horizontalPadding: 14) {
                    HStack(spacing: 8) {
                        Text("图标").frame(width: 32)
                        Text("itemId").frame(width: 88, alignment: .leading)
                        Text("索引").frame(width: 52, alignment: .leading)
                        Text("名称").frame(minWidth: 90, maxWidth: .infinity, alignment: .leading)
                        Text("").frame(width: 24)
                    }
                }
                Divider()

                List {
                    ForEach(Array((store.document?.itemsList ?? []).enumerated()).filter { visible($0.element) }, id: \.offset) { index, entry in
                        HStack(spacing: 8) {
                            SpellIconView(spellId: entry.itemId, name: entry.name, isItem: true)
                            TextField("itemId", text: Binding(
                                get: { String(entry.itemId) },
                                set: { store.document?.itemsList[index].itemId = Int64($0.trimmed()) ?? 0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 88)

                            TextField("索引", text: Binding(
                                get: { String(entry.index) },
                                set: { store.document?.itemsList[index].index = Int($0.trimmed()) ?? 0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 52)

                            TextField("名称", text: Binding(
                                get: { entry.name },
                                set: { store.document?.itemsList[index].name = $0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            .frame(minWidth: 90, maxWidth: .infinity)

                            Button(role: .destructive) {
                                store.deleteItemsListEntry(entry)
                            } label: {
                                Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                            .frame(width: 24)
                        }
                        .padding(.vertical, 2)
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))

                if let message {
                    Divider()
                    Text(message)
                        .font(.caption)
                        .foregroundStyle(.orange)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                }
            }
            .frame(minWidth: Layout.innerPrimaryMin)

            DatabaseSearchPane(
                title: "物品数据库",
                placeholder: "搜索 itemId 或名称",
                suggestions: model.iconCatalog.itemSuggestions,
                isItem: true,
                available: model.iconCatalog.isItemDatabaseAvailable
            ) { id, name in
                message = store.addItemFromDatabase(itemId: id, name: name)
            }
            .frame(minWidth: Layout.innerSecondaryMin)
        }
    }

    private func visible(_ e: ClassBlocksStore.ItemsListEntry) -> Bool {
        filter.isEmpty
            || String(e.itemId).contains(filter)
            || String(e.index) == filter
            || e.name.localizedCaseInsensitiveContains(filter)
    }
}

struct DatabaseSearchPane: View {
    @Environment(AppModel.self) private var model
    let title: LocalizedStringResource
    let placeholder: LocalizedStringKey
    let suggestions: [(id: Int64, name: String)]
    let isItem: Bool
    let available: Bool
    let onAdd: (Int64, String) -> Void
    @State private var query = ""
    @State private var results: [(id: Int64, name: String)] = []
    @State private var searchTask: Task<Void, Never>?

    var body: some View {
        VStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Text(title).font(.headline)
                    Spacer()
                    if available {
                        Text("\(results.count) 条")
                            .font(.caption.monospacedDigit())
                            .foregroundStyle(.secondary)
                    }
                }
                CompactSearchField(placeholder: placeholder, text: $query)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
            Divider()

            if !available {
                ContentUnavailableView(
                    "数据库不可用",
                    systemImage: "externaldrive.badge.xmark",
                    description: Text("请在「通用 → 资源」安装完整图标数据包")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List(results, id: \.id) { entry in
                    HStack(spacing: 8) {
                        SpellIconView(spellId: entry.id, isItem: isItem)
                        VStack(alignment: .leading, spacing: 1) {
                            Text(entry.name)
                                .font(.callout)
                                .lineLimit(1)
                            Text(String(entry.id))
                                .font(.caption2.monospacedDigit())
                                .foregroundStyle(.secondary)
                        }
                        .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
                        Button("添加") { onAdd(entry.id, entry.name) }
                            .controlSize(.small)
                    }
                    .padding(.vertical, 1)
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
                Divider()
                Text(query.isEmpty ? String(localized: "输入 ID 或名称筛选") : String(localized: "显示前 \(results.count) 条"))
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
            }
        }
        .onChange(of: query) { _, q in
            searchTask?.cancel()
            let source = suggestions
            searchTask = Task.detached(priority: .userInitiated) {
                try? await Task.sleep(for: .milliseconds(150))
                if Task.isCancelled { return }
                let text = q.trimmed()
                var found: [(id: Int64, name: String)] = []
                if text.isEmpty {
                    found = Array(source.prefix(200))
                } else if let id = Int64(text) {
                    let prefix = String(id)
                    for s in source where String(s.id).hasPrefix(prefix) { found.append(s); if found.count >= 200 { break } }
                } else {
                    for s in source where s.name.localizedCaseInsensitiveContains(text) { found.append(s); if found.count >= 200 { break } }
                }
                let final = found
                await MainActor.run { results = final }
            }
        }
        .onAppear { results = Array(suggestions.prefix(200)) }
    }
}
