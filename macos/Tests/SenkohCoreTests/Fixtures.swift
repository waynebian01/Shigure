import Foundation
import Testing
@testable import ShigureCore

enum Fixtures {
    /// 仓库根目录下的 `shared/`（包含真实 Yonaguni、Retail、Forever、game_profiles.json）。
    static var resourcesRoot: URL {
        URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent() // ShigureCoreTests
            .deletingLastPathComponent() // Tests
            .deletingLastPathComponent() // macos
            .deletingLastPathComponent() // repo root
            .appendingPathComponent("shared", isDirectory: true)
    }

    static var root: URL {
        Bundle.module.resourceURL!.appendingPathComponent("Fixtures", isDirectory: true)
    }

    static func url(_ relative: String) -> URL {
        root.appendingPathComponent(relative)
    }

    static func resourceURL(_ relative: String) -> URL {
        resourcesRoot.appendingPathComponent(relative)
    }

    static func text(_ relative: String) throws -> String {
        try TextFile.read(url(relative))
    }

    static func resourceText(_ relative: String) throws -> String {
        try TextFile.read(resourceURL(relative))
    }

    static func data(_ relative: String) throws -> Data {
        try Data(contentsOf: url(relative))
    }

    static func resourceData(_ relative: String) throws -> Data {
        try Data(contentsOf: resourceURL(relative))
    }

    /// 临时目录，测试结束后自动删除。
    static func withTempDirectory<T>(_ body: (URL) throws -> T) throws -> T {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("Shigure-tests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: dir) }
        return try body(dir)
    }

    /// 从真实 `Resources/` 播种完整双版本目录结构。
    static func makePaths(_ dir: URL) throws -> AppPaths {
        let paths = AppPaths(root: dir)
        try paths.seed(fromBundleResources: resourcesRoot)
        return paths
    }
}
