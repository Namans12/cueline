import Foundation

/// Where the strip's page is: started and showing its built-in sample, loading the stored script, or live.
public enum PagePhase: Sendable, Equatable { case waitingForSample, restoring, live }

/// What a "loaded" message from the page means to the app.
public enum LoadedStep: Sendable, Equatable {
    /// The page's start-up sample: configure the page and bring the stored script back.
    case pageReady
    /// The stored script is in: restore its line and pace.
    case finishRestore
    /// A script the app asked for (Open, Paste, a drop, a recent): remember it.
    case record
    /// A load nobody asked for while live: the page started again by itself, and this is its sample.
    /// Treated like start-up, so the look and the stored script come back.
    case restart
}

public func loadedStep(phase: PagePhase, hasPending: Bool) -> LoadedStep {
    switch phase {
    case .waitingForSample: return .pageReady
    case .restoring: return .finishRestore
    case .live: return hasPending ? .record : .restart
    }
}

/// How often the page may be started again after its web process dies: `limit` times within `window` seconds.
/// Past that the app hides the strip instead of looping.
public struct RestartBudget: Sendable {
    public let limit: Int
    public let window: TimeInterval
    private var times: [TimeInterval] = []

    public init(limit: Int = 3, window: TimeInterval = 60) {
        self.limit = limit; self.window = window
    }

    /// `now` in seconds on any steady clock. True (and counted) when one more restart is allowed.
    public mutating func allow(at now: TimeInterval) -> Bool {
        times = times.filter { now - $0 < window }
        guard times.count < limit else { return false }
        times.append(now)
        return true
    }
}

/// What the app tells the user, once, when it gives up on the strip.
public enum StripFailure {
    public static let title = "The Cueline strip stopped working."
    public static let message = "Quit and reopen Cueline to bring it back. Your script and its place are saved."
}
