// swift-tools-version: 6.0

import PackageDescription

// Generated の中身は ../generate-bindings.sh が作る。
let package = Package(
    name: "SodeCore",
    platforms: [.macOS(.v13)],
    products: [
        .library(name: "SodeCore", targets: ["SodeCore"])
    ],
    targets: [
        .binaryTarget(name: "SodeCoreFFI", path: "Generated/SodeCoreFFI.xcframework"),
        .target(name: "SodeCore", dependencies: ["SodeCoreFFI"], path: "Generated/Sources"),
        .testTarget(name: "SodeCoreTests", dependencies: ["SodeCore"]),
    ]
)
