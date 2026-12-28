// swift-tools-version:5.10
import PackageDescription

let package = Package(
    name: "ZoneOut",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "ZoneOut"),
        .testTarget(name: "ZoneOutTests", dependencies: ["ZoneOut"]),
    ]
)
