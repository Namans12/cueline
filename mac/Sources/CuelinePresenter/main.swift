import AppKit

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.setActivationPolicy(.accessory)
    if CommandLine.arguments.contains("--self-check") {
        delegate.selfCheck()
        exit(0)
    }
    // Settings is hidden from screen capture, so reviewers see its layout this way: --settings-snapshot out.png
    if let i = CommandLine.arguments.firstIndex(of: "--settings-snapshot"), i + 1 < CommandLine.arguments.count {
        delegate.settingsSnapshot(to: URL(fileURLWithPath: CommandLine.arguments[i + 1]))
        exit(0)
    }
    if CommandLine.arguments.contains("--speech-check") {
        Task { await VoiceMode.speechCheck(); exit(0) }
        dispatchMain()
    }
    app.run()
}
