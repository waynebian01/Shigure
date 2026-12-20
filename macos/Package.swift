// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "SenkohCore",
    platforms: [.macOS(.v15)],
    products: [
        .library(name: "SenkohCore", targets: ["SenkohCore"])
    ],
    targets: [
        .target(
            name: "SenkohCore",
            path: "Sources/SenkohCore",
            swiftSettings: [
                .enableUpcomingFeature("StrictConcurrency")
            ]
        ),
        .testTarget(
            name: "SenkohCoreTests",
            dependencies: ["SenkohCore"],
            path: "Tests/SenkohCoreTests",
            resources: [.copy("Fixtures")]
        )
    ]
)
