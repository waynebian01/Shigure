import SwiftUI
import ShigureCore

// MARK: - 1. 首领编号参考页（两行筛选条，避免下拉与搜索框互相挤压）

struct BossNumbersPage: View {
    @Environment(AppModel.self) private var model
    @State private var entries: [BossCatalogEntry] = []
    @State private var selectedType = ""
    @State private var selectedExpansion = ""
    @State private var selectedInstance = ""
    @State private var query = ""

    private var hasFilter: Bool {
        !selectedType.isEmpty || !selectedExpansion.isEmpty || !selectedInstance.isEmpty || !query.isEmpty
    }

    private var instanceTypes: [String] { Array(Set(entries.map(\.instanceType).filter { !$0.isEmpty })).sorted() }
    private var expansions: [String] {
        Array(Set(entries.filter { selectedType.isEmpty || $0.instanceType == selectedType }.map(\.expansion).filter { !$0.isEmpty })).sorted()
    }
    private var instances: [String] {
        Array(Set(entries.filter {
            (selectedType.isEmpty || $0.instanceType == selectedType)
                && (selectedExpansion.isEmpty || $0.expansion == selectedExpansion)
        }.map(\.instanceName).filter { !$0.isEmpty })).sorted()
    }

    private var filtered: [BossCatalogEntry] {
        let q = query.trimmed()
        return entries.filter { e in
            (selectedType.isEmpty || e.instanceType == selectedType)
                && (selectedExpansion.isEmpty || e.expansion == selectedExpansion)
                && (selectedInstance.isEmpty || e.instanceName == selectedInstance)
                && (q.isEmpty || e.name.localizedCaseInsensitiveContains(q)
                    || e.instanceName.localizedCaseInsensitiveContains(q)
                    || String(e.encounterId).contains(q)
                    || String(e.orderId) == q)
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            if !entries.isEmpty {
                VStack(spacing: 8) {
                    HStack(spacing: 10) {
                        CompactSearchField(placeholder: "搜索首领名、副本名或编号", text: $query)
                            .frame(minWidth: 200, maxWidth: .infinity)
                        VersionBadge(version: model.editingVersion)
                        StatusPill(String(localized: "\(filtered.count) 条"), tone: .neutral)
                        if hasFilter {
                            Button("重置") {
                                selectedType = ""; selectedExpansion = ""; selectedInstance = ""; query = ""
                            }
                            .controlSize(.small)
                        }
                    }
                    HStack(spacing: 8) {
                        FixedPopUpPicker(
                            options: [PopUpOption("", String(localized: "全部类型"))] + instanceTypes.map { PopUpOption($0, $0) },
                            selection: $selectedType
                        )
                        .frame(minWidth: 110, maxWidth: 160)
                        .onChange(of: selectedType) { _, _ in selectedExpansion = ""; selectedInstance = "" }

                        FixedPopUpPicker(
                            options: [PopUpOption("", String(localized: "全部资料片"))] + expansions.map { PopUpOption($0, $0) },
                            selection: $selectedExpansion
                        )
                        .frame(minWidth: 130, maxWidth: 200)
                        .onChange(of: selectedExpansion) { _, _ in selectedInstance = "" }

                        FixedPopUpPicker(
                            options: [PopUpOption("", String(localized: "全部副本"))] + instances.map { PopUpOption($0, $0) },
                            selection: $selectedInstance
                        )
                        .frame(minWidth: 150, maxWidth: .infinity)
                    }
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 10)
                .background(.bar)
                Divider()
                Table(filtered) {
                    TableColumn("编号") { Text(String($0.encounterId)).monospacedDigit().foregroundStyle(.tint).textSelection(.enabled) }.width(74)
                    TableColumn("序号") { Text(String($0.orderId)).monospacedDigit() }.width(48)
                    TableColumn("首领名称", value: \.name)
                    TableColumn("所属副本", value: \.instanceName)
                    TableColumn("资料片", value: \.expansion).width(120)
                    TableColumn("类型", value: \.instanceType).width(80)
                }
            } else {
                List {
                    ForEach(ReferenceData.seasonBossGroups) { group in
                        Section(localizedReferenceText(group.title)) {
                            ForEach(group.dungeons) { dungeon in
                                DisclosureGroup {
                                    ForEach(dungeon.bosses) { boss in
                                        HStack {
                                            Text("\(boss.sequence)").foregroundStyle(.secondary).frame(width: 28, alignment: .trailing)
                                            Text(boss.name)
                                            Spacer().frame(width: 12)
                                            Text("\(boss.number)").foregroundStyle(.tint).monospacedDigit().frame(width: 36, alignment: .leading)
                                        }
                                        .padding(.vertical, 2)
                                    }
                                } label: {
                                    Label(dungeon.name, systemImage: "list.number")
                                }
                            }
                        }
                    }
                }
                .listStyle(.inset(alternatesRowBackgrounds: true))
            }
        }
        .task(id: model.editingVersion) {
            let cfgDir = model.paths.configDirectory(for: model.editingVersion)
            entries = await Task.detached(priority: .userInitiated) {
                GameCatalogLoader.loadBosses(configDirectory: cfgDir)
            }.value
            selectedType = ""; selectedExpansion = ""; selectedInstance = ""
        }
    }
}

// MARK: - 2. 关于页

struct AboutPage: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                HIGCard(padding: 18) {
                    HStack(alignment: .top, spacing: 20) {
                        VStack(alignment: .leading, spacing: 10) {
                            HStack(spacing: 10) {
                                Text(ReferenceData.productName).font(.largeTitle.bold())
                                StatusPill("v\(AppInfo.version)", tone: .accent)
                            }
                            Text(localizedReferenceText(ReferenceData.productTagline))
                                .foregroundStyle(.secondary)
                                .fixedSize(horizontal: false, vertical: true)
                            Divider()
                            Grid(alignment: .leading, horizontalSpacing: 16, verticalSpacing: 6) {
                                row("公司", AppInfo.company)
                                row("类型", String(localized: "冲锋枪"))
                                row("数据目录", model.paths.root.path)
                                row("正式服模块目录", model.paths.moduleDirectory(for: .retail).path)
                                row("无限服模块目录", model.paths.moduleDirectory(for: .forever).path)
                                row("统一插件源", model.paths.yonaguniDirectory.path)
                                row("正式服 AddOns", model.addOnsDirectory(for: .retail)?.path ?? String(localized: "未检测到"))
                                row("无限服 AddOns", model.addOnsDirectory(for: .forever)?.path ?? String(localized: "未检测到"))
                            }
                            HStack(spacing: 10) {
                                Button("在 Finder 中显示数据目录") { model.revealInFinder(model.paths.root) }
                                Button("打开当前版本模块目录") { model.openModuleDirectory() }
                            }
                            .padding(.top, 4)
                        }
                        Spacer(minLength: 12)
                        if let url = Bundle.main.url(forResource: "arasaka-logo-transparent", withExtension: "png", subdirectory: "Icons"),
                           let image = NSImage(contentsOf: url) {
                            Image(nsImage: image)
                                .resizable()
                                .aspectRatio(contentMode: .fit)
                                .frame(width: 148)
                                .opacity(0.55)
                        }
                    }
                }

                article("免责声明", ReferenceData.disclaimer)
                article("许可证", ReferenceData.mitLicense)
                ForEach(ReferenceData.attributions, id: \.title) { item in
                    article(LocalizedStringResource(String.LocalizationValue(item.title)), item.body)
                }
            }
            .padding(18)
        }
    }

    private func row(_ label: LocalizedStringResource, _ value: String) -> some View {
        GridRow {
            Text(label)
                .font(.callout)
                .foregroundStyle(.secondary)
                .gridColumnAlignment(.trailing)
            Text(value)
                .font(.callout)
                .textSelection(.enabled)
                .lineLimit(1)
                .truncationMode(.middle)
                .help(value)
        }
    }

    private func article(_ title: LocalizedStringResource, _ body: String) -> some View {
        HIGCard(padding: 16) {
            VStack(alignment: .leading, spacing: 8) {
                Label { Text(title) } icon: { Image(systemName: "scalemass") }
                    .font(.headline)
                Text(localizedReferenceText(body))
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .textSelection(.enabled)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}
