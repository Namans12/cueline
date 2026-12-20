import Foundation

/// Keep listening's background state (plan ruling R6): pure, so every rule is checked. It runs from the call's first
/// Ask until the switch is turned off, End Call, a new script or quit. Sleep and a locked screen stop the listener and
/// waking or unlocking starts it again after a short wait. A listener that fails is retried with growing waits, and
/// after too many failures it stops for good (until the next Ask) with a note, instead of trying forever.
/// The app carries out the effects (App/LiveListener.swift) and owns the timers and the system notifications.
public struct LiveListening: Sendable {
    public enum Phase: Equatable, Sendable {
        case off
        /// The listener is being started.
        case starting
        case on
        /// The Mac is asleep or its screen is locked: nothing is heard until both are over.
        case paused
        /// The listener failed and is stopped; it starts again when the retry timer fires. `failures`: in a row.
        case retrying(failures: Int)
        /// Too many failures: stopped until the next Ask.
        case failed
    }

    public enum Event: Sendable {
        /// Start the listener for this call (a chip on an answer card was the call's first Ask).
        case start(Double)
        /// The listen the first Ask began carries on as keep listening. `ok`: the call is heard.
        case adopted(ok: Bool, Double)
        /// The listener's start finished. `ok`: the call is heard.
        case started(ok: Bool, Double)
        /// A speech session or the audio stopped while listening (another app took the device, an error).
        case sessionFailed(Double)
        /// The switch was turned off, End Call, a new script or quit.
        case stop
        case sleep, wake, lock, unlock
        /// Another user took the Mac (fast user switching), and came back. Kept apart from the screen lock, so the end of
        /// one never ends the other.
        case switchedOut, switchedIn
        case retryTimer(Double)
    }

    public enum Effect: Equatable, Sendable {
        case startListener, stopListener
        case scheduleRetry(Double)
        case note(String)
    }

    /// Waits before each retry, by failures in a row.
    public static let backoff: [Double] = [1, 2, 4, 8, 15, 30]
    /// After waking or unlocking: audio devices settle first.
    public static let resumeDelay = 2.0
    /// A run shorter than this that fails counts as a quick failure; a longer run starts the count again.
    public static let quickRun = 30.0
    /// Quick failures in a row before it stops.
    public static let maxQuickFailures = 6
    /// And failures of any kind within `failureWindow` seconds before it stops, so a listener that keeps dying after a
    /// short while stops soon.
    public static let maxFailures = 12
    public static let failureWindow = 600.0
    /// And failures in all for one call (until the next start), so a listener that dies now and then never retries all call.
    public static let maxFailuresPerCall = 30
    /// The status when it stops for good. The next Ask starts it again.
    public static let stoppedNote = "Keep listening stopped. Your next Ask starts it again."

    public private(set) var phase = Phase.off
    private var asleep = false
    private var locked = false
    private var switchedOut = false
    private var totalFailures = 0
    private var quickFailures = 0
    private var failures: [Double] = []
    private var runStartedAt: Double?

    public init() {}

    /// Keep listening is on for this call: a press answers from what was heard, even while the listener is being
    /// started again (the words already heard are still there).
    public var engaged: Bool {
        switch phase {
        case .off, .failed: return false
        case .starting, .on, .paused, .retrying: return true
        }
    }

    /// The listener is running and hearing the call now (not paused, retrying or starting): the dot is solid only then.
    public var hearing: Bool { phase == .on }

    private var held: Bool { asleep || locked || switchedOut }

    public mutating func handle(_ e: Event) -> [Effect] {
        switch e {
        case .start:
            guard !engaged else { return [] }
            resetCounts()
            if held { phase = .paused; return [] }
            phase = .starting
            return [.startListener]
        case .adopted(let ok, let t):
            guard !engaged else { return [] }
            resetCounts()
            if held { phase = .paused; return [.stopListener] }
            guard ok else { return fail(t, quick: true) }
            phase = .on
            runStartedAt = t
            return []
        case .started(let ok, let t):
            guard phase == .starting else { return [] }
            guard ok else { return fail(t, quick: true) }
            phase = .on
            runStartedAt = t
            return []
        case .sessionFailed(let t):
            guard phase == .on else { return [] }
            return fail(t, quick: runStartedAt.map { t - $0 < Self.quickRun } ?? true)
        case .stop:
            let was = engaged
            phase = .off
            resetCounts()
            return was ? [.stopListener] : []
        case .sleep, .lock, .switchedOut:
            switch e { case .sleep: asleep = true; case .lock: locked = true; default: switchedOut = true }
            switch phase {
            case .starting, .on, .retrying: phase = .paused; return [.stopListener]
            case .off, .paused, .failed: return []
            }
        case .wake, .unlock, .switchedIn:
            switch e { case .wake: asleep = false; case .unlock: locked = false; default: switchedOut = false }
            guard phase == .paused, !held else { return [] }
            quickFailures = 0
            phase = .retrying(failures: 0)
            return [.scheduleRetry(Self.resumeDelay)]
        case .retryTimer:
            guard case .retrying = phase else { return [] }
            if held { phase = .paused; return [] }
            phase = .starting
            return [.startListener]
        }
    }

    private mutating func resetCounts() {
        quickFailures = 0
        failures = []
        totalFailures = 0
        runStartedAt = nil
    }

    private mutating func fail(_ t: Double, quick: Bool) -> [Effect] {
        quickFailures = quick ? quickFailures + 1 : 0
        failures = failures.filter { t - $0 < Self.failureWindow } + [t]
        totalFailures += 1
        runStartedAt = nil
        if quickFailures >= Self.maxQuickFailures || failures.count >= Self.maxFailures || totalFailures >= Self.maxFailuresPerCall {
            phase = .failed
            return [.stopListener, .note(Self.stoppedNote)]
        }
        phase = .retrying(failures: quickFailures)
        let wait = Self.backoff[min(max(quickFailures - 1, 0), Self.backoff.count - 1)]
        return [.stopListener, .scheduleRetry(wait)]
    }
}
