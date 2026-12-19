// swift-tools-version:5.10
import PackageDescription

let package = Package(
    name: "LoxVersions",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "LoxVersions", path: "Sources/LoxVersions")
    ]
)
