import Foundation
import PresenterCore

/// Checks for what the app does with the page's "loaded" messages, and for starting the page again after its
/// web process dies.
func pageChecks() {
    check("the page's first load is its sample, then the stored script comes back and is restored") {
        precondition(loadedStep(phase: .waitingForSample, hasPending: false) == .pageReady)
        precondition(loadedStep(phase: .waitingForSample, hasPending: true) == .pageReady)
        precondition(loadedStep(phase: .restoring, hasPending: true) == .finishRestore)
        precondition(loadedStep(phase: .restoring, hasPending: false) == .finishRestore)
    }

    check("a script we asked for is recorded; a load nobody asked for means the page started again") {
        precondition(loadedStep(phase: .live, hasPending: true) == .record)
        precondition(loadedStep(phase: .live, hasPending: false) == .restart, "a reload's sample must not stay up")
    }

    check("the page is started again at most 3 times a minute, then the app gives up") {
        var b = RestartBudget()
        precondition(b.allow(at: 0) && b.allow(at: 10) && b.allow(at: 20))
        precondition(!b.allow(at: 30), "a fourth death within a minute")
        precondition(!b.allow(at: 59.9))
        precondition(b.allow(at: 60.5), "the first restart is more than a minute old")
        var slow = RestartBudget()
        for i in 0..<10 { precondition(slow.allow(at: Double(i) * 61), "one a minute is always allowed") }
    }
}
