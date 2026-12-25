import SwiftUI
import ShigureCore

enum AppPage: String, CaseIterable, Identifiable {
    // 设置（配置已整合职业宏，与 Windows 版一致）
    case general, config, modules
    // 实时数据（15 页）
    case status, units, auras, cooldowns, skills, equippedItems, stats, totems, talents, dynamicUnits, party, nameplates, timeline, logic, logs
    // 参考（3 页）
    case bosses, dungeonSpells, fields
    // 其他
    case about

    var id: String { rawValue }

    var title: LocalizedStringResource {
        switch self {
        case .general: return "通用"
        case .config: return "配置"
        case .modules: return "模块"
        case .status: return "状态"
        case .units: return "单位"
        case .auras: return "光环"
        case .cooldowns: return "冷却"
        case .skills: return "技能"
        case .equippedItems: return "已装备"
        case .stats: return "属性"
        case .totems: return "图腾"
        case .talents: return "天赋"
        case .dynamicUnits: return "动态单位"
        case .party: return "队伍"
        case .nameplates: return "姓名板"
        case .timeline: return "时间轴"
        case .logic: return "逻辑"
        case .logs: return "日志"
        case .bosses: return "首领编号"
        case .dungeonSpells: return "副本技能"
        case .fields: return "常用字段"
        case .about: return "关于"
        }
    }

    var subtitle: LocalizedStringResource {
        switch self {
        case .general: return "双版本客户端、运行控制、配置同步与数据包"
        case .config: return "编辑职业、专精配置与职业宏（动态宏 / 静态宏 / 特殊宏）"
        case .modules: return "创建、匹配并维护 v1.2.4.1 模块与次逻辑"
        case .status: return "角色核心状态、能量、特殊资源与属性"
        case .units: return "目标、焦点、鼠标指向、宠物与首领 1–5 实时状态"
        case .auras: return "玩家、目标、焦点与首领 1–5 光环及减益槽位"
        case .cooldowns: return "法术冷却、充能与专精物品冷却"
        case .skills: return "替换技与技能列队实时状态"
        case .equippedItems: return "19 槽位已装备物品 ID、冷却与类型"
        case .stats: return "玩家当前角色属性（耐力、力量、敏捷、智力、暴击、急速等）"
        case .totems: return "玩家图腾槽位（1–6）存在状态、法术 ID 与剩余时间"
        case .talents: return "英雄天赋、专精天赋与无限服天赋点"
        case .dynamicUnits: return "模块实时计算出的动态单位、数量、平均血量与公式值"
        case .party: return "40 人队伍实时生命值、治疗吸收、五类驱散与光环"
        case .nameplates: return "40 姓名板距离、血量、TTD、仇恨、施法与光环"
        case .timeline: return "正式服首领时间轴 5 槽技能 ID 与剩余时间"
        case .logic: return "运行时命中规则、次逻辑调用路径与推荐目标"
        case .logs: return "运行、插件同步、模块匹配与施放记录"
        case .bosses: return "副本与首领的三级筛选与扫描编号"
        case .dungeonSpells: return "正式服副本法术图标、ID 与多维筛选"
        case .fields: return "模块条件可用的 14 大类状态字段参考"
        case .about: return "应用信息、免责声明、许可证与来源"
        }
    }

    /// 与 Windows `StatusForm.cs` 侧边栏完全对齐的 SVG 图标名称（`windows/Assets/UiIcons/*.svg`）。
    var svgIcon: String {
        switch self {
        case .general: return "General"
        case .config: return "Config"
        case .modules: return "Modules"
        case .status: return "Status"
        case .units: return "person-gear"
        case .auras: return "capslock"
        case .cooldowns: return "book"
        case .skills: return "Macros"
        case .equippedItems: return "EquippedItems"
        case .stats: return "person-gear"
        case .totems: return "Talents"
        case .talents: return "Talents"
        case .dynamicUnits: return "person-gear"
        case .party: return "Party"
        case .nameplates: return "Nameplates"
        case .timeline: return "Timeline"
        case .logic: return "Logic"
        case .logs: return "Logs"
        case .bosses: return "BossNumbers"
        case .dungeonSpells: return "book"
        case .fields: return "CommonFields"
        case .about: return "About"
        }
    }

    var symbol: String {
        switch self {
        case .general: return "gearshape"
        case .config: return "slider.horizontal.3"
        case .modules: return "square.stack.3d.up"
        case .status: return "waveform.path.ecg"
        case .units: return "target"
        case .auras: return "sparkles"
        case .cooldowns: return "timer"
        case .skills: return "wand.and.stars"
        case .equippedItems: return "shield.lefthalf.filled"
        case .stats: return "chart.bar.doc.horizontal"
        case .totems: return "flame"
        case .talents: return "star.circle"
        case .dynamicUnits: return "function"
        case .party: return "person.3"
        case .nameplates: return "rectangle.stack.person.crop"
        case .timeline: return "clock.arrow.trianglehead.counterclockwise.rotate.90"
        case .logic: return "brain"
        case .logs: return "doc.text"
        case .bosses: return "crown"
        case .dungeonSpells: return "book.pages"
        case .fields: return "list.bullet.rectangle"
        case .about: return "info.circle"
        }
    }

    static let groups: [(title: LocalizedStringResource, pages: [AppPage])] = [
        ("设置", [.general, .config, .modules]),
        ("实时数据", [.status, .units, .auras, .cooldowns, .skills, .equippedItems, .stats, .totems, .talents, .dynamicUnits, .party, .nameplates, .timeline, .logic, .logs]),
        ("参考", [.bosses, .dungeonSpells, .fields]),
        ("其他", [.about])
    ]
}

struct MainWindow: View {
    @Environment(AppModel.self) private var model
    @State private var columnVisibility: NavigationSplitViewVisibility = .all

    var body: some View {
        @Bindable var model = model
        return NavigationSplitView(columnVisibility: $columnVisibility) {
            List(selection: $model.selectedPage) {
                ForEach(AppPage.groups, id: \.pages.first) { group in
                    Section {
                        ForEach(group.pages) { page in
                            Label {
                                Text(page.title)
                            } icon: {
                                UiIcon(name: page.svgIcon, size: 15)
                            }
                            .tag(page)
                        }
                    } header: {
                        Text(group.title)
                    }
                }
            }
            .listStyle(.sidebar)
            .safeAreaInset(edge: .bottom, spacing: 0) {
                RuntimeStatusFooter()
            }
            .navigationSplitViewColumnWidth(min: Layout.sidebarMin, ideal: Layout.sidebarIdeal, max: Layout.sidebarMax)
        } detail: {
            VStack(spacing: 0) {
                if !model.missingPermissions.isEmpty {
                    PermissionBanner()
                    Divider()
                }
                detail
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
            .navigationTitle(Text(model.selectedPage.title))
            .navigationSubtitle(Text(model.selectedPage.subtitle))
            .toolbar {
                ToolbarItemGroup(placement: .primaryAction) {
                    RuntimeToolbar()
                }
            }
        }
        .sheet(isPresented: Binding(
            get: { model.isPermissionWizardPresented },
            set: { presented in
                if presented { model.presentPermissionWizard() } else { model.dismissPermissionWizard() }
            }
        )) {
            PermissionWizardSheet()
        }
        .task { model.presentPermissionWizardIfNeeded() }
    }

    @ViewBuilder
    private var detail: some View {
        switch model.selectedPage {
        case .general: GeneralPage()
        case .config: ConfigEditorPage()
        case .modules: ModuleEditorPage()
        case .status: StatusPage()
        case .units: UnitsLivePage()
        case .auras: AurasLivePage()
        case .cooldowns: CooldownsLivePage()
        case .skills: SkillsLivePage()
        case .equippedItems: EquippedItemsLivePage()
        case .stats: StatsLivePage()
        case .totems: TotemsLivePage()
        case .talents: TalentsLivePage()
        case .dynamicUnits: DynamicUnitsLivePage()
        case .party: PartyPage()
        case .nameplates: NameplatesLivePage()
        case .timeline: TimelineLivePage()
        case .logic: LogicPage()
        case .logs: LogPage()
        case .bosses: BossNumbersPage()
        case .dungeonSpells: DungeonSpellsPage()
        case .fields: CommonFieldsPage()
        case .about: AboutPage()
        }
    }
}

/// 工具栏：紧凑编辑版本分段器 + 开关逻辑 + 启停运行（避免与标题栏重叠截断）。
struct RuntimeToolbar: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        @Bindable var model = model
        Picker("", selection: $model.settings.editorVersionMode) {
            Text("自动").tag(EditorVersionMode.auto)
            Text("正式服").tag(EditorVersionMode.retail)
            Text("无限服").tag(EditorVersionMode.forever)
        }
        .pickerStyle(.segmented)
        .labelsHidden()
        .fixedSize()
        .padding(.horizontal, 6)
        .help("切换编辑目标版本（自动跟随运行中 / 正式服 / 无限服）")

        let enabled = model.snapshot.enabled
        Button {
            model.toggleEnabled()
        } label: {
            Label(enabled ? "关闭逻辑" : "开启逻辑", systemImage: enabled ? "stop.fill" : "play.fill")
        }
        .disabled(!model.isRunning)
        .help(enabled ? "关闭逻辑（⇧⌘E）" : "开启逻辑（⇧⌘E）")
        .tint(enabled ? .red : .green)

        Button {
            if model.isRunning { model.stopRuntime() } else { model.startRuntime() }
        } label: {
            Label(model.isRunning ? "停止运行" : "启动运行", systemImage: model.isRunning ? "power.circle.fill" : "power.circle")
        }
        .help(model.isRunning ? "停止运行会话" : "启动运行会话")
    }
}

/// 侧栏底部：顶部分隔线 + 职业色圆点（带描边适配浅色模式）+ 运行版本胶囊 + 当前步骤。
struct RuntimeStatusFooter: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        let s = model.snapshot
        VStack(spacing: 0) {
            Divider()
            VStack(alignment: .leading, spacing: 5) {
                HStack(spacing: 6) {
                    Circle()
                        .fill(ClassColors.color(for: s.classId))
                        .overlay(Circle().strokeBorder(.primary.opacity(0.22), lineWidth: 0.5))
                        .frame(width: 9, height: 9)
                    Text(s.className.map { "\($0) / \(s.specName ?? "-")" } ?? String(localized: model.isRunning ? "等待游戏状态" : "未运行"))
                        .font(.callout.weight(.medium))
                        .lineLimit(1)
                    Spacer(minLength: 4)
                    VersionBadge(version: model.runningVersion)
                }
                if let module = s.moduleName, !module.isEmpty {
                    Text("模块：\(module)")
                        .font(.caption)
                        .foregroundStyle(.primary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                }
                Text(localizedReferenceText(s.currentStep))
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                if let target = model.gameTarget {
                    Text("游戏 pid \(target.pid) · 编辑 \(model.editingVersion.displayName)")
                        .font(.caption2)
                        .foregroundStyle(.tertiary)
                        .lineLimit(1)
                } else {
                    Text("编辑目标：\(model.editingVersion.displayName)")
                        .font(.caption2)
                        .foregroundStyle(.tertiary)
                        .lineLimit(1)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.horizontal, 12)
            .padding(.vertical, 10)
            .background(.bar)
        }
    }
}

struct PermissionBanner: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: "exclamationmark.triangle.fill")
                .foregroundStyle(.orange)
                .font(.title3)
            Text("缺少权限：\(model.missingPermissions.joined(separator: "、"))。读取游戏画面需要「屏幕录制」，发送按键需要「辅助功能」。")
                .font(.callout)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 8)
            HStack(spacing: 8) {
                Button("打开权限向导…") { model.presentPermissionWizard() }
                    .buttonStyle(.borderedProminent)
                    .controlSize(.small)
                Button("重新检查") { model.refreshPermissions() }
                    .controlSize(.small)
            }
            .fixedSize()
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 10)
        .background(Color.orange.opacity(0.08))
    }
}

/// WoW 职业颜色（与 Windows 版一致）。
enum ClassColors {
    static func color(for classId: Int?) -> Color {
        switch classId {
        case 1: return Color(red: 0xC7 / 255, green: 0x9C / 255, blue: 0x6E / 255)
        case 2: return Color(red: 0xF5 / 255, green: 0x8C / 255, blue: 0xBA / 255)
        case 3: return Color(red: 0xAB / 255, green: 0xD4 / 255, blue: 0x73 / 255)
        case 4: return Color(red: 0xFF / 255, green: 0xF5 / 255, blue: 0x69 / 255)
        case 5: return Color.white
        case 6: return Color(red: 0xC4 / 255, green: 0x1F / 255, blue: 0x3B / 255)
        case 7: return Color(red: 0x00 / 255, green: 0x70 / 255, blue: 0xDE / 255)
        case 8: return Color(red: 0x69 / 255, green: 0xCC / 255, blue: 0xF0 / 255)
        case 9: return Color(red: 0x94 / 255, green: 0x82 / 255, blue: 0xC9 / 255)
        case 10: return Color(red: 0x00 / 255, green: 0xFF / 255, blue: 0x96 / 255)
        case 11: return Color(red: 0xFF / 255, green: 0x7D / 255, blue: 0x0A / 255)
        case 12: return Color(red: 0xA3 / 255, green: 0x30 / 255, blue: 0xC9 / 255)
        case 13: return Color(red: 0x33 / 255, green: 0x93 / 255, blue: 0x7F / 255)
        default: return Color.secondary
        }
    }
}
