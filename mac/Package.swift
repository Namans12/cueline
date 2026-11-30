// swift-tools-version:6.0
import PackageDescription

let package = Package(
    name: "CuelinePresenter",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "PresenterCore"),
        .executableTarget(name: "CuelinePresenter", dependencies: ["PresenterCore"]),
        .executableTarget(name: "PresenterChecks", dependencies: ["PresenterCore"]),
    ]
)
