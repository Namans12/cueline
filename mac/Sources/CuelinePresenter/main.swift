import AppKit

MainActor.assumeIsolated {
    // Asks an assistant one question and prints the answer and timings:
    // --ask-check "question" [--model sonnet] [--twice] [--second "question"] [--assistant claude|codex|antigravity] [--chat <id>] [--save] [--in-place] [--image <png or jpeg file>]
    // It comes first on purpose: no app object or window is made, so it runs as a plain command line tool.
    // Counts the chats each assistant lists for the picker (counts only, no titles): --chat-list-check
    if CommandLine.arguments.contains("--chat-list-check") {
        Task {
            await ChatFinder.printCounts()
            fflush(stdout)
            _exit(0)
        }
        dispatchMain()
    }
    if let i = CommandLine.arguments.firstIndex(of: "--ask-check") {
        guard let options = AskCheckOptions(CommandLine.arguments, at: i) else {
            print("usage: --ask-check \"question\" [--model sonnet] [--twice] [--second \"question\"] [--assistant claude|codex|antigravity] [--chat <id>] [--save] [--in-place] [--image <png or jpeg file>]")
            exit(1)
        }
        Task {
            let answered = await AssistantRunner.askCheck(options)
            fflush(stdout)
            _exit(answered ? 0 : 1)   // straight out: no teardown to assert in
        }
        dispatchMain()
    }
    // Drives Ask with a stand-in page and listener: CUELINE_CLAUDE=/path/to/stand-in --ask-flow-check
    if CommandLine.arguments.contains("--ask-flow-check") {
        guard let path = ProcessInfo.processInfo.environment["CUELINE_CLAUDE"] else {
            print("usage: CUELINE_CLAUDE=/path/to/script --ask-flow-check (the script prints a recorded Claude Code stream; only its first 10 lines when the prompt contains CUTOFF)")
            exit(1)
        }
        Task {
            let ok = await AskFlowCheck.run(claude: URL(fileURLWithPath: path))
            fflush(stdout)
            _exit(ok ? 0 : 1)   // straight out: no teardown to assert in
        }
        dispatchMain()
    }
    // Listens four times while `say` speaks and prints what Ask heard: --hear-check (macOS 26 or later).
    if CommandLine.arguments.contains("--hear-check") {
        Task {
            await AskListener.hearCheck()
            fflush(stdout)
            _exit(0)   // straight out: no teardown to assert in
        }
        dispatchMain()
    }
    // Keep listening for N seconds, printing counts only (no words, no audio kept), to measure CPU: --live-soak 120
    if let i = CommandLine.arguments.firstIndex(of: "--live-soak") {
        let seconds = i + 1 < CommandLine.arguments.count ? Int(CommandLine.arguments[i + 1]) ?? 120 : 120
        Task {
            if #available(macOS 26, *) { await AskListener.liveSoak(seconds: seconds) } else { print("Ask needs macOS 26 or later") }
            fflush(stdout)
            _exit(0)
        }
        dispatchMain()
    }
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
