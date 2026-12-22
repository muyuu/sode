// swift-tools-version: 6.0

import PackageDescription

let package = Package(
    name: "FolderPlugin",
    // apps/macos/SodeCore/Package.swift の platforms と合わせる。
    platforms: [.macOS(.v13)],
    products: [
        .library(name: "FolderPlugin", targets: ["FolderPlugin"])
    ],
    dependencies: [
        .package(path: "../../../../apps/macos/SodePlugin")
    ],
    targets: [
        .target(name: "FolderPlugin", dependencies: ["SodePlugin"]),
        .testTarget(name: "FolderPluginTests", dependencies: ["FolderPlugin", "SodePlugin"]),
    ]
)
