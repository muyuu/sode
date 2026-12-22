// swift-tools-version: 6.0

import PackageDescription

let package = Package(
    name: "SystemPlugin",
    // apps/macos/SodeCore/Package.swift の platforms と合わせる。
    platforms: [.macOS(.v13)],
    products: [
        .library(name: "SystemPlugin", targets: ["SystemPlugin"])
    ],
    dependencies: [
        .package(path: "../../../../apps/macos/SodePlugin")
    ],
    targets: [
        .target(name: "SystemPlugin", dependencies: ["SodePlugin"]),
        .testTarget(name: "SystemPluginTests", dependencies: ["SystemPlugin", "SodePlugin"]),
    ]
)
