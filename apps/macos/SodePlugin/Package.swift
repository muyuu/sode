// swift-tools-version: 6.0

import PackageDescription

let package = Package(
    name: "SodePlugin",
    // ../SodeCore/Package.swift の platforms と合わせる。
    platforms: [.macOS(.v13)],
    products: [
        .library(name: "SodePlugin", targets: ["SodePlugin"])
    ],
    targets: [
        .target(name: "SodePlugin")
    ]
)
