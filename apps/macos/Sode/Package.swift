// swift-tools-version: 6.0

import PackageDescription

let package = Package(
    name: "Sode",
    // ../SodeCore/Package.swift の platforms と合わせる。
    platforms: [.macOS(.v13)],
    dependencies: [
        .package(path: "../SodeCore"),
        .package(path: "../SodePlugin"),
        .package(path: "../../../plugins/app/macos/AppPlugin"),
        .package(path: "../../../plugins/folder/macos/FolderPlugin"),
        .package(path: "../../../plugins/system/macos/SystemPlugin"),
        .package(path: "../../../plugins/system-settings/macos/SystemSettingsPlugin"),
    ],
    targets: [
        .executableTarget(
            name: "Sode",
            dependencies: [
                "SodeKit", "SodeCore", "SodePlugin", "AppPlugin", "FolderPlugin", "SystemPlugin",
                "SystemSettingsPlugin",
            ]),
        .target(name: "SodeKit", dependencies: ["SodeCore", "SodePlugin"]),
        .testTarget(name: "SodeKitTests", dependencies: ["SodeKit", "SodeCore", "SodePlugin"]),
        .testTarget(name: "SodeTests", dependencies: ["Sode", "SodePlugin"]),
    ]
)
