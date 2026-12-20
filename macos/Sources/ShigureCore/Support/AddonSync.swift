import Foundation
import CryptoKit

/// 由所选游戏 `.app` 位置定位同级的 `Interface/AddOns`（不向父目录回溯到共享安装根，避免正式服/无限服串目录）。
public enum WowAddonLocator {
    /// `/Applications/World of Warcraft/_retail_/World of Warcraft.app` → `.../_retail_/Interface/AddOns`。
    public static func findAddOnsDirectory(bundleURL: URL) -> URL {
        bundleURL.deletingLastPathComponent().appendingPathComponent("Interface/AddOns", isDirectory: true)
    }

    public static func addonRoot(bundleURL: URL, addonName: String = AddonConventions.addonName) -> URL {
        findAddOnsDirectory(bundleURL: bundleURL).appendingPathComponent(addonName, isDirectory: true)
    }
}

public struct AddonSyncResult: Sendable {
    public let sourceRoot: URL
    public let targetRoot: URL?
    public let copiedFiles: [String]
    public let skippedFiles: [String]
    public let failures: [(path: String, message: String)]
    public let skippedReason: String?
    public let notices: [String]

    public init(
        sourceRoot: URL,
        targetRoot: URL?,
        copiedFiles: [String],
        skippedFiles: [String],
        failures: [(path: String, message: String)],
        skippedReason: String?,
        notices: [String] = []
    ) {
        self.sourceRoot = sourceRoot
        self.targetRoot = targetRoot
        self.copiedFiles = copiedFiles
        self.skippedFiles = skippedFiles
        self.failures = failures
        self.skippedReason = skippedReason
        self.notices = notices
    }

    public var targetFound: Bool { targetRoot != nil }
    public var completedSuccessfully: Bool { targetFound && failures.isEmpty }

    public var summary: String {
        if let reason = skippedReason { return reason }
        var text = "已复制 \(copiedFiles.count) 个文件，\(skippedFiles.count) 个相同文件跳过 → \(targetRoot?.path ?? "-")"
        if !failures.isEmpty { text += "；\(failures.count) 个文件失败：\(failures.prefix(3).map { "\($0.path): \($0.message)" }.joined(separator: "；"))" }
        return text
    }
}

/// 项目内 Yonaguni/ 是唯一权威源：按 SHA-256 单向部署到游戏 AddOns（不删除目标额外文件），
/// 全量同步时一并部署版本专属 `Interface/ICONS/`（首次覆盖前备份 `.shigure-original`），并检查旧插件冲突。
public enum ShigureAddonSync {
    public static func synchronizeAll(
        sourceRoot: URL,
        targetRoot: URL?,
        interfaceIconsSource: URL? = nil,
        checkLegacyAddons: [String] = ["Senkoh", "Shigure", "Shingen"]
    ) throws -> AddonSyncResult {
        let fm = FileManager.default
        var isDir: ObjCBool = false
        guard fm.fileExists(atPath: sourceRoot.path, isDirectory: &isDir), isDir.boolValue else {
            throw LuaStoreError("找不到内置 \(sourceRoot.lastPathComponent) 目录: \(sourceRoot.path)")
        }
        guard let targetRoot else {
            return AddonSyncResult(sourceRoot: sourceRoot, targetRoot: nil, copiedFiles: [], skippedFiles: [],
                                   failures: [], skippedReason: "未找到可用的游戏插件目录，已跳过游戏插件同步。")
        }
        var copied: [String] = []
        var skipped: [String] = []
        var failures: [(String, String)] = []
        var notices: [String] = []

        if let enumerator = fm.enumerator(at: sourceRoot, includingPropertiesForKeys: [.isRegularFileKey], options: [.skipsHiddenFiles]) {
            let basePath = sourceRoot.standardizedFileURL.path
            for case let file as URL in enumerator {
                guard (try? file.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile) == true else { continue }
                let relative = String(file.standardizedFileURL.path.dropFirst(basePath.count + 1))
                synchronizeCore(source: file, relative: relative, targetRoot: targetRoot,
                                copied: &copied, skipped: &skipped, failures: &failures, backupExisting: false)
            }
        }

        // 部署版本专属 Interface/ICONS 替换纹理（例如正式服强化锁喉 TGA）
        if let iconSource = interfaceIconsSource, fm.fileExists(atPath: iconSource.path, isDirectory: &isDir), isDir.boolValue {
            let interfaceRoot = targetRoot.deletingLastPathComponent().deletingLastPathComponent()
            let iconsBase = iconSource.standardizedFileURL.path
            let copiedBefore = copied.count
            if let enumerator = fm.enumerator(at: iconSource, includingPropertiesForKeys: [.isRegularFileKey], options: [.skipsHiddenFiles]) {
                for case let file as URL in enumerator {
                    guard (try? file.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile) == true else { continue }
                    let relativeIcon = String(file.standardizedFileURL.path.dropFirst(iconsBase.count + 1))
                    synchronizeCore(source: file, relative: "ICONS/\(relativeIcon)", targetRoot: interfaceRoot,
                                    copied: &copied, skipped: &skipped, failures: &failures, backupExisting: true)
                }
            }
            if copied.count > copiedBefore {
                notices.append("图标纹理已更新；请完全退出并重新启动游戏，/reload 无法保证加载新纹理。")
            }
        }

        // 检查旧版独立插件目录，避免与合并后的 Yonaguni 同时加载导致像素条冲突
        let addOnsRoot = targetRoot.deletingLastPathComponent()
        for legacyName in checkLegacyAddons where !legacyName.equalsIgnoringCase(targetRoot.lastPathComponent) {
            let legacyDir = addOnsRoot.appendingPathComponent(legacyName, isDirectory: true)
            if fm.fileExists(atPath: legacyDir.path) {
                notices.append("检测到旧版 \(legacyName) 插件目录仍存在：\(legacyDir.path)。为避免与统一插件 Yonaguni 冲突，请手动删除该旧目录。")
            }
        }

        return AddonSyncResult(sourceRoot: sourceRoot, targetRoot: targetRoot, copiedFiles: copied, skippedFiles: skipped,
                               failures: failures.map { (path: $0.0, message: $0.1) }, skippedReason: nil, notices: notices)
    }

    /// 只同步一个文件（保存 Lua 后的单文件部署）。relativePath 不得越出源目录。
    public static func synchronizeFile(sourceRoot: URL, targetRoot: URL?, relativePath: String) throws -> AddonSyncResult {
        guard !relativePath.hasPrefix("/"), !relativePath.split(separator: "/").contains("..") else {
            throw LuaStoreError("非法的相对路径: \(relativePath)")
        }
        guard let targetRoot else {
            return AddonSyncResult(sourceRoot: sourceRoot, targetRoot: nil, copiedFiles: [], skippedFiles: [],
                                   failures: [], skippedReason: "未找到可用的游戏插件目录，已跳过游戏插件同步。")
        }
        var copied: [String] = []
        var skipped: [String] = []
        var failures: [(String, String)] = []
        synchronizeCore(source: sourceRoot.appendingPathComponent(relativePath), relative: relativePath, targetRoot: targetRoot,
                        copied: &copied, skipped: &skipped, failures: &failures, backupExisting: false)
        return AddonSyncResult(sourceRoot: sourceRoot, targetRoot: targetRoot, copiedFiles: copied, skippedFiles: skipped,
                               failures: failures.map { (path: $0.0, message: $0.1) }, skippedReason: nil)
    }

    private static func synchronizeCore(
        source: URL,
        relative: String,
        targetRoot: URL,
        copied: inout [String],
        skipped: inout [String],
        failures: inout [(String, String)],
        backupExisting: Bool
    ) {
        let fm = FileManager.default
        let target = targetRoot.appendingPathComponent(relative)
        let reported = backupExisting ? "Interface/\(relative)" : relative
        do {
            if fm.fileExists(atPath: target.path), try sha256(source) == sha256(target) {
                skipped.append(reported)
                return
            }
            try fm.createDirectory(at: target.deletingLastPathComponent(), withIntermediateDirectories: true)
            if backupExisting {
                let backup = URL(fileURLWithPath: target.path + ".shigure-original")
                if fm.fileExists(atPath: target.path), !fm.fileExists(atPath: backup.path) {
                    try fm.copyItem(at: target, to: backup)
                }
            }
            if fm.fileExists(atPath: target.path) { try fm.removeItem(at: target) }
            try fm.copyItem(at: source, to: target)
            copied.append(reported)
        } catch {
            failures.append((reported, error.localizedDescription))
        }
    }

    public static func sha256(_ url: URL) throws -> String {
        let data = try Data(contentsOf: url)
        return SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
    }
}
