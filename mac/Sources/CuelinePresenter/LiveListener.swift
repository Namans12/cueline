import AppKit
import PresenterCore

/// Carries out `LiveListening` (Keep listening's background state): starts and stops the listener, runs the retry
/// timer, and feeds it the Mac going to sleep and waking, and the screen locking and unlocking, so nothing is heard
/// while nobody is at the Mac.
@MainActor final class LiveListener {
    private(set) var machine = LiveListening()
    /// Starts the listener for keep listening; true when the call is heard.
    var startListener: () async -> Bool = { false }
    var stopListener: () -> Void = {}
    var note: (String) -> Void = { _ in }
    /// Keep listening went on or off (the strip's and the menu bar's dot).
    var changed: () -> Void = {}
    var now: () -> Double = { ProcessInfo.processInfo.systemUptime }
    /// Scales the retry waits: only --ask-flow-check makes them shorter.
    var waitScale = 1.0

    private var generation = 0   // bumped whenever the listener is stopped: a start or a timer from before it is ignored
    private var retry: Task<Void, Never>?
    private var observers: [(NotificationCenter, NSObjectProtocol)] = []

    var engaged: Bool { machine.engaged }

    /// Sleep and wake, and the screen locking and unlocking (also a switch to another user).
    func observeSystem() {
        guard observers.isEmpty else { return }
        let ws = NSWorkspace.shared.notificationCenter
        let dist = DistributedNotificationCenter.default()
        let pairs: [(NotificationCenter, Notification.Name, LiveListening.Event)] = [
            (ws, NSWorkspace.willSleepNotification, .sleep),
            (ws, NSWorkspace.didWakeNotification, .wake),
            (ws, NSWorkspace.sessionDidResignActiveNotification, .lock),
            (ws, NSWorkspace.sessionDidBecomeActiveNotification, .unlock),
            (dist, Notification.Name("com.apple.screenIsLocked"), .lock),
            (dist, Notification.Name("com.apple.screenIsUnlocked"), .unlock),
        ]
        for (center, name, event) in pairs {
            let o = center.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.send(event) }
            }
            observers.append((center, o))
        }
    }

    func send(_ e: LiveListening.Event) {
        let was = machine.engaged
        for effect in machine.handle(e) {
            switch effect {
            case .startListener:
                generation += 1
                let mine = generation
                Task { [weak self] in
                    guard let self else { return }
                    let ok = await self.startListener()
                    guard mine == self.generation else { return }   // stopped meanwhile
                    self.send(.started(ok: ok, self.now()))
                }
            case .stopListener:
                generation += 1
                retry?.cancel(); retry = nil
                stopListener()
            case .scheduleRetry(let seconds):
                retry?.cancel()
                let mine = generation
                let wait = seconds * waitScale
                retry = Task { [weak self] in
                    try? await Task.sleep(for: .seconds(wait))
                    guard !Task.isCancelled, let self, mine == self.generation else { return }
                    self.send(.retryTimer(self.now()))
                }
            case .note(let text):
                note(text)
            }
        }
        if machine.engaged != was { changed() }
    }
}
