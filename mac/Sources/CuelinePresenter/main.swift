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
    if CommandLine.arguments.contains("--speech-check") {
        Task { await VoiceMode.speechCheck(); exit(0) }
        dispatchMain()
    }
    app.run()
}
