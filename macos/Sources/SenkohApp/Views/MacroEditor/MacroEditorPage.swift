import SwiftUI
import ShigureCore

enum MacroSectionKind {
    case dynamicMacros
    case staticMacros
    case specialMacros
}

/// 嵌入在整合配置页右侧的职业宏工作区（参考 Windows ClassMacrosEditorControl 嵌入模式）。
struct EmbeddedMacroWorkspace: View {
    @Bindable var store: MacroEditorStore
    let section: MacroSectionKind

    var body: some View {
        VStack(spacing: 0) {
            if store.document != nil {
                MacroCapacityStrip(store: store)
                Divider()
                switch section {
                case .dynamicMacros:
                    DynamicMacrosEditor(store: store)
                case .staticMacros:
                    ArrayMacrosEditor(store: store, isSpecial: false)
                case .specialMacros:
                    ArrayMacrosEditor(store: store, isSpecial: true)
                }
            } else {
                ContentUnavailableView(
                    "未加载职业宏文件",
                    systemImage: "command",
                    description: Text(store.status)
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
    }
}

/// 宏槽位容量条（动态宏 40槽/项 → 静态宏 1槽 → 特殊宏 1槽，macOS 1,146 槽热键池）。
struct MacroCapacityStrip: View {
    @Bindable var store: MacroEditorStore

    var body: some View {
        HStack(spacing: 12) {
            HStack(spacing: 6) {
                StatusPill(
                    String(localized: "动态宏 \(store.dynamicSlots) 槽"),
                    tone: store.dynamicCount > 0 ? .accent : .neutral
                )
                .help("职业动态宏每项占用 \(GroupStateLayout.slotCount) 个团队点名槽位（当前 \(store.dynamicCount) 项）")

                StatusPill(
                    String(localized: "静态宏 \(store.staticCount)"),
                    tone: store.staticCount > 0 ? .success : .neutral
                )
                .help("静态宏每项占 1 槽；空字符串保留槽位")

                StatusPill(
                    String(localized: "特殊宏 \(store.specialCount)"),
                    tone: .neutral
                )
                .help("特殊宏每项占 1 槽；空字符串保留槽位")
            }

            MacroCapacityProgressBar(
                dynamicSlots: store.dynamicSlots,
                staticSlots: store.staticCount,
                specialSlots: store.specialCount,
                capacity: KeymapCatalog.macroSlotCapacity
            )
            .frame(minWidth: 80, maxWidth: .infinity)

            StatusPill(
                "\(store.totalSlots) / \(KeymapCatalog.macroSlotCapacity)",
                tone: store.slotOverflow ? .danger : .accent,
                showDot: true
            )
            .help("创建顺序：动态宏（每项 \(GroupStateLayout.slotCount) 槽）→ 静态宏 → 特殊宏；空字符串保留槽位")
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 8)
        .background(Color(nsColor: .controlBackgroundColor).opacity(0.45))
    }
}

struct DynamicMacrosEditor: View {
    @Bindable var store: MacroEditorStore

    private var items: Binding<[String]> {
        Binding(
            get: { store.macros.dynamicCommon },
            set: { var m = store.macros; m.dynamicCommon = $0; store.macros = m }
        )
    }

    var body: some View {
        VStack(spacing: 0) {
            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("序号").frame(width: 36, alignment: .leading)
                    Text("图标").frame(width: 32)
                    Text("法术名（每项占 40 个团队点名槽）").frame(maxWidth: .infinity, alignment: .leading)
                    Text("").frame(width: 28)
                }
            }
            Divider()

            if items.wrappedValue.isEmpty {
                ContentUnavailableView(
                    "暂无动态宏",
                    systemImage: "person.2.wave.2",
                    description: Text("点击下方「添加动态宏」新增团队点名技能（每项占 40 槽）。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(Array(items.wrappedValue.enumerated()), id: \.offset) { index, name in
                        HStack(spacing: 8) {
                            Text("\(index + 1)")
                                .font(.caption.monospacedDigit())
                                .foregroundStyle(.secondary)
                                .frame(width: 36, alignment: .leading)
                            SpellIconView(spellId: nil, name: name)
                            TextField("法术名", text: Binding(
                                get: { name },
                                set: { items.wrappedValue[index] = $0 }
                            ))
                            .textFieldStyle(.roundedBorder)
                            Button(role: .destructive) {
                                items.wrappedValue.remove(at: index)
                            } label: {
                                Image(systemName: "xmark.circle.fill")
                                    .foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                            .frame(width: 28)
                            .help("删除此行")
                        }
                        .padding(.vertical, 2)
                    }
                    .onMove { from, to in items.wrappedValue.move(fromOffsets: from, toOffset: to) }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack(spacing: 10) {
                Button {
                    items.wrappedValue.append("")
                } label: {
                    Label("添加动态宏", systemImage: "plus")
                }
                Spacer()
                Text("创建顺序：动态宏（每项 40 槽）→ 静态宏 → 特殊宏；拖动行可调整顺序")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
    }
}

struct ArrayMacrosEditor: View {
    @Bindable var store: MacroEditorStore
    let isSpecial: Bool
    @State private var editing: Int?

    private var entries: Binding<[ClassMacrosStore.ArrayEntry]> {
        Binding(
            get: { isSpecial ? store.macros.specialSpells : store.macros.staticSpells },
            set: { value in
                var m = store.macros
                if isSpecial { m.specialSpells = value } else { m.staticSpells = value }
                store.macros = m
            }
        )
    }

    var body: some View {
        VStack(spacing: 0) {
            TableColumnHeaderBar(horizontalPadding: 16) {
                HStack(spacing: 8) {
                    Text("顺序").frame(width: 36, alignment: .leading)
                    Text("图标").frame(width: 32)
                    if isSpecial {
                        Text("技能（手工填写）").frame(width: 150, alignment: .leading)
                    } else {
                        Text("单位").frame(width: 54, alignment: .leading)
                        Text("条件").frame(width: 96, alignment: .leading)
                        Text("技能").frame(width: 112, alignment: .leading)
                    }
                    Text("完整宏").frame(minWidth: 120, maxWidth: .infinity, alignment: .leading)
                    if !isSpecial {
                        Text("注释").frame(width: 112, alignment: .leading)
                    }
                    Text("").frame(width: 28)
                }
            }
            Divider()

            if entries.wrappedValue.isEmpty {
                ContentUnavailableView(
                    isSpecial ? "暂无特殊宏" : "暂无静态宏",
                    systemImage: isSpecial ? "wand.and.stars" : "command",
                    description: Text(isSpecial ? "点击下方「添加特殊宏」新增自定义技能宏。" : "点击下方「添加静态宏」新增职业静态宏。")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List {
                    ForEach(Array(entries.wrappedValue.enumerated()), id: \.offset) { index, entry in
                        let parsed = isSpecial
                            ? YonaguniKeymapConverter.parseSpecialMacro(entry.text, comment: entry.comment)
                            : YonaguniKeymapConverter.parseStaticMacro(entry.text, comment: entry.comment)

                        HStack(spacing: 8) {
                            Text("\(index + 1)")
                                .font(.caption.monospacedDigit())
                                .foregroundStyle(.secondary)
                                .frame(width: 36, alignment: .leading)

                            SpellIconView(spellId: nil, name: parsed.spell.isEmpty ? entry.text : parsed.spell)

                            if isSpecial {
                                TextField("技能名", text: Binding(
                                    get: { entry.comment ?? "" },
                                    set: { entries.wrappedValue[index].comment = $0.isBlank ? nil : $0 }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(width: 150)
                            } else {
                                Text(localizedReferenceText(ReservedUnit.displayText(parsed.unit)))
                                    .font(.callout)
                                    .foregroundStyle(.secondary)
                                    .lineLimit(1)
                                    .frame(width: 54, alignment: .leading)
                                Text(parsed.condition.isEmpty ? "—" : parsed.condition)
                                    .font(.caption.monospaced())
                                    .foregroundStyle(parsed.condition.isEmpty ? .tertiary : .secondary)
                                    .lineLimit(1)
                                    .frame(width: 96, alignment: .leading)
                                    .help(parsed.condition)
                                Text(parsed.spell.isEmpty ? "—" : parsed.spell)
                                    .font(.callout)
                                    .lineLimit(1)
                                    .frame(width: 112, alignment: .leading)
                                    .help(parsed.spell)
                            }

                            Button {
                                editing = index
                            } label: {
                                Text(entry.text.isEmpty
                                     ? String(localized: "点击编辑宏…")
                                     : entry.text.replacingOccurrences(of: "\n", with: "\\n"))
                                    .font(entry.text.isEmpty ? .callout : .caption.monospaced())
                                    .foregroundStyle(entry.text.isEmpty ? AnyShapeStyle(.tertiary) : AnyShapeStyle(.primary))
                                    .lineLimit(1)
                                    .truncationMode(.tail)
                                    .padding(.horizontal, 7)
                                    .padding(.vertical, 4)
                                    .frame(minWidth: 120, maxWidth: .infinity, alignment: .leading)
                                    .background(Color.secondary.opacity(0.08), in: RoundedRectangle(cornerRadius: 5, style: .continuous))
                            }
                            .buttonStyle(.plain)
                            .help(entry.text.isEmpty ? String(localized: "点击编辑完整宏") : entry.text)

                            if !isSpecial {
                                TextField("注释", text: Binding(
                                    get: { entry.comment ?? "" },
                                    set: { entries.wrappedValue[index].comment = $0.isBlank ? nil : $0 }
                                ))
                                .textFieldStyle(.roundedBorder)
                                .frame(width: 112)
                            }

                            Button(role: .destructive) {
                                entries.wrappedValue.remove(at: index)
                            } label: {
                                Image(systemName: "xmark.circle.fill")
                                    .foregroundStyle(.secondary)
                            }
                            .buttonStyle(.borderless)
                            .frame(width: 28)
                            .help("删除此行")
                        }
                        .padding(.vertical, 2)
                    }
                    .onMove { from, to in entries.wrappedValue.move(fromOffsets: from, toOffset: to) }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }

            Divider()
            HStack(spacing: 10) {
                Button {
                    entries.wrappedValue.append(ClassMacrosStore.ArrayEntry(text: ""))
                } label: {
                    Label(String(localized: isSpecial ? "添加特殊宏" : "添加静态宏"), systemImage: "plus")
                }
                Spacer()
                Text(String(localized: isSpecial ? "特殊宏技能名必须手工填写，固定无目标、无宏条件" : "单位/条件/技能由宏正文解析；注释非空时作为技能名"))
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 8)
        }
        .sheet(item: Binding(get: { editing.map { IndexTarget(index: $0) } }, set: { editing = $0?.index })) { target in
            if entries.wrappedValue.indices.contains(target.index) {
                TextEditorSheet(
                    title: "编辑完整宏",
                    text: entries.wrappedValue[target.index].text,
                    confirmTitle: "确定",
                    monospaced: true,
                    hint: "支持多行；例如 /cast [@player]荣耀圣令"
                ) { text in
                    entries.wrappedValue[target.index].text = text
                }
            }
        }
    }

    struct IndexTarget: Identifiable { let index: Int; var id: Int { index } }
}
