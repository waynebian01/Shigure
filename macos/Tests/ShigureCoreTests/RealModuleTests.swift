import Foundation
import Testing
@testable import ShigureCore

/// 用本机 Application Support 中的真实 v1.2.4.1 模块做 round-trip 测试（目录不存在或无兼容模块时跳过）。
@Suite("真实模块（本机数据目录）")
struct RealModuleTests {
    static let moduleDirectory = AppPaths.defaultUserData().moduleDirectory(for: .retail)

    static var moduleFiles: [URL] {
        (try? FileManager.default.contentsOfDirectory(at: moduleDirectory, includingPropertiesForKeys: nil))?
            .filter { $0.pathExtension == "json" }.sorted { $0.lastPathComponent < $1.lastPathComponent } ?? []
    }

    @Test("解码 → 规范化 → 编码 → 解码 语义一致", arguments: moduleFiles)
    func roundTrip(file: URL) throws {
        let text = try TextFile.read(file)
        var module = try ModuleJSON.decode(text: text)
        guard module.hasCompatibleVersion else { return }
        ModuleNormalizer.normalize(&module)
        let encoded = ModuleJSON.encodeText(module)
        var reparsed = try ModuleJSON.decode(text: encoded)
        ModuleNormalizer.normalize(&reparsed)
        #expect(reparsed == module, Comment(rawValue: file.lastPathComponent))
        for entry in ModuleApl.entries(of: module) {
            let tree = try ModuleConditionEvaluator.parseTree(entry.rule.condition)
            let rebuilt = tree.format()
            let again = try ModuleConditionEvaluator.parseTree(rebuilt)
            #expect(again == tree, Comment(rawValue: "\(file.lastPathComponent): \(entry.rule.condition)"))
        }
    }
}
