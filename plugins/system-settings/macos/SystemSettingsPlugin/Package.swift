// swift-tools-version: 6.0

import PackageDescription

let package = Package(
    name: "SystemSettingsPlugin",
    // apps/macos/SodeCore/Package.swift の platforms と合わせる。
    platforms: [.macOS(.v13)],
    products: [
        .library(name: "SystemSettingsPlugin", targets: ["SystemSettingsPlugin"])
    ],
    dependencies: [
        .package(path: "../../../../apps/macos/SodePlugin")
    ],
    targets: [
        .target(name: "SystemSettingsPlugin", dependencies: ["SodePlugin"]),
        .testTarget(
            name: "SystemSettingsPluginTests",
            dependencies: ["SystemSettingsPlugin", "SodePlugin"]),
    ]
)
