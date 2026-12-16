// swift-tools-version: 6.0

import PackageDescription

let package = Package(
    name: "Sode",
    // ../SodeCore/Package.swift の platforms と合わせる。
    platforms: [.macOS(.v13)],
    dependencies: [
        .package(path: "../SodeCore")
    ],
    targets: [
        .executableTarget(name: "Sode", dependencies: ["SodeKit", "SodeCore"]),
        .target(name: "SodeKit", dependencies: ["SodeCore"]),
        .testTarget(name: "SodeKitTests", dependencies: ["SodeKit", "SodeCore"]),
    ]
)
