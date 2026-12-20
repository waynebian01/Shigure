import SwiftUI
import ShigureCore

/// 通用页「图标数据包」：macOS 系统设置风格行布局（左图标徽章+状态，右操作按钮，下方展开双版本统计）。
struct IconPackCard: View {
    @Environment(AppModel.self) private var model
    @State private var progressMessage: String?
    @State private var percentage: Int?
    @State private var task: Task<Void, Never>?
    @State private var resultMessage: String?
    @State private var failed = false

    var body: some View {
        LabeledContent {
            HStack(spacing: 8) {
                if task != nil {
                    if let percentage {
                        ProgressView(value: Double(percentage), total: 100)
                            .frame(width: 110)
                    } else {
                        ProgressView().controlSize(.small)
                    }
                    Button("取消") { task?.cancel() }
                } else {
                    Button(buttonTitle) { start() }
                }
            }
        } label: {
            HStack(spacing: 10) {
                SettingsRowIcon(systemName: "photo.stack", color: .teal)
                VStack(alignment: .leading, spacing: 2) {
                    Text("技能与物品图标包")
                    Text(progressMessage ?? resultMessage ?? statusText)
                        .font(.caption)
                        .foregroundStyle(failed ? .orange : .secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }

        if model.iconCatalog.isPackageAvailable {
            if let retail = model.iconCatalog.catalogInfo(for: .retail) {
                LabeledContent("正式服目录") {
                    Text("\(retail.spellCount) 技能 · \(retail.itemCount) 物品" + (retail.build.map { " · Build \($0)" } ?? ""))
                        .font(.callout.monospacedDigit())
                        .foregroundStyle(.secondary)
                }
            }
            if let forever = model.iconCatalog.catalogInfo(for: .forever) {
                LabeledContent("无限服目录") {
                    Text("\(forever.spellCount) 技能 · \(forever.itemCount) 物品" + (forever.build.map { " · Build \($0)" } ?? ""))
                        .font(.callout.monospacedDigit())
                        .foregroundStyle(.secondary)
                }
            } else {
                Text("当前为旧版 v1 数据包，不含无限服目录；点击「检查更新」可升级至 v2 双版本包。")
                    .font(.caption)
                    .foregroundStyle(.orange)
            }
        }

        if failed {
            LabeledContent {
                Link("前往 GitHub 下载", destination: IconPackDownloader.releasesPageURL)
            } label: {
                VStack(alignment: .leading, spacing: 2) {
                    Text("手动安装 SpellIcons.shgpack")
                    Text(model.paths.iconPackFile.path)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                }
            }
        }
    }

    private var statusText: String {
        let catalog = model.iconCatalog
        if catalog.isPackageAvailable {
            let size = String(format: "%.2f MiB", catalog.packageSizeMiB)
            if catalog.isV2Package {
                return String(localized: "已安装 v2 双版本数据包（\(size)）")
            }
            return catalog.isItemDatabaseAvailable
                ? String(localized: "已安装 v1 完整包（\(size)），可检查更新获取无限服目录")
                : String(localized: "已安装 v1 仅技能旧包（\(size)），建议升级至双版本完整包")
        }
        if catalog.loadError != nil { return String(localized: "本地数据包损坏或格式不受支持，图标与联想暂不可用") }
        return String(localized: "未安装，技能/物品图标与数据库联想暂不可用")
    }

    private var buttonTitle: String {
        if model.iconCatalog.isPackageAvailable { return String(localized: "检查更新") }
        return String(localized: model.iconCatalog.loadError != nil ? "重新下载" : "下载数据包")
    }

    private func start() {
        failed = false
        resultMessage = nil
        let downloader = IconPackDownloader(targetURL: model.paths.iconPackFile)
        let localAvailable = model.iconCatalog.isPackageAvailable
        task = Task {
            do {
                let outcome = try await downloader.update(localAvailable: localAvailable) { progress in
                    Task { @MainActor in
                        progressMessage = progress.message
                        percentage = progress.percentage
                    }
                }
                model.iconCatalog.reload()
                let kind = String(localized: model.iconCatalog.isV2Package ? "v2 双版本包" : (model.iconCatalog.isItemDatabaseAvailable ? "完整包" : "仅技能旧包"))
                let size = String(format: "%.2f MiB", Double(outcome.size) / 1024 / 1024)
                resultMessage = String(localized: outcome.upToDate ? "已是最新" : "安装完成") + String(localized: "（\(kind)）：\(size)，SHA-256 \(outcome.sha256.prefix(12))…")
                model.log.append(String(localized: outcome.upToDate ? "技能/物品图标数据包已是最新" : "技能/物品图标数据包已下载、校验并热加载"))
            } catch is CancellationError {
                resultMessage = String(localized: "下载已取消；原数据包未修改。")
            } catch let error as URLError where error.code == .cancelled {
                resultMessage = String(localized: "下载已取消；原数据包未修改。")
            } catch {
                failed = true
                resultMessage = String(localized: "下载失败：\(error.localizedDescription)")
                model.log.append(String(localized: "数据包下载失败: \(String(describing: error))"))
            }
            progressMessage = nil
            percentage = nil
            task = nil
        }
    }
}
