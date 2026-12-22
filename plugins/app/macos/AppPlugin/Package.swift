// swift-tools-version: 6.0

import PackageDescription

let package = Package(
    name: "AppPlugin",
    // apps/macos/SodeCore/Package.swift の platforms と合わせる。
    platforms: [.macOS(.v13)],
    products: [
        .library(name: "AppPlugin", targets: ["AppPlugin"])
    ],
    dependencies: [
        .package(path: "../../../../apps/macos/SodePlugin")
    ],
    targets: [
        .target(name: "AppPlugin", dependencies: ["SodePlugin"]),
        .testTarget(name: "AppPluginTests", dependencies: ["AppPlugin", "SodePlugin"]),
    ]
)
