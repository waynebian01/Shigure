import AppKit
import SwiftUI

/// 加载与 Windows 端共用的单色 SVG 图标（`windows/Assets/UiIcons/*.svg`，Bootstrap Icons）。
/// 通过模板模式（`isTemplate = true`）渲染，自动跟随浅色/深色模式及选中态着色。
@MainActor
enum UiIconCatalog {
    private static var cache: [String: NSImage] = [:]

    static func image(named name: String) -> NSImage? {
        if let cached = cache[name] {
            return cached
        }
        guard let url = Bundle.main.url(forResource: name, withExtension: "svg", subdirectory: "UiIcons"),
              let raw = try? String(contentsOf: url, encoding: .utf8) else {
            return nil
        }
        // CoreSVG 渲染模板图时将 currentColor 规范化为 #000000，确保 alpha 通道可靠作为模板遮罩。
        let normalized = raw.replacingOccurrences(of: "currentColor", with: "#000000")
        guard let data = normalized.data(using: .utf8),
              let image = NSImage(data: data) else {
            return nil
        }
        image.isTemplate = true
        cache[name] = image
        return image
    }
}

/// SwiftUI 单色 SVG 图标视图，与 Windows 端 `UiIconCatalog` 使用同一套 SVG 资源。
struct UiIcon: View {
    let name: String
    var size: CGFloat = 15

    var body: some View {
        if let nsImage = UiIconCatalog.image(named: name) {
            Image(nsImage: nsImage)
                .renderingMode(.template)
                .resizable()
                .aspectRatio(contentMode: .fit)
                .frame(width: size, height: size)
        } else {
            Color.clear
                .frame(width: size, height: size)
        }
    }
}
