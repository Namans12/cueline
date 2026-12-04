import Foundation
import PresenterCore

/// Checks for the see-through looks.
func lookChecks() {
    check("Paper has its own opacity, 0.97 by default, also from old settings without it") {
        precondition(PresenterSettings().paperOpacity == 0.97 && PresenterSettings().opacity == 0.85)
        let old = #"{"visible":4,"textSize":30,"opacity":0.6,"theme":"glass"}"#
        let s = try JSONDecoder().decode(PresenterSettings.self, from: Data(old.utf8))
        precondition(s.paperOpacity == 0.97 && s.opacity == 0.6)
        let round = try JSONDecoder().decode(PresenterSettings.self, from: JSONEncoder().encode(s))
        precondition(round == s, "paperOpacity is saved")
    }

    check("both opacities clamp to 10% to 100%") {
        let suite = "cueline.checks.\(UUID().uuidString)"
        let d = UserDefaults(suiteName: suite)!
        defer { d.removePersistentDomain(forName: suite) }
        var s = PresenterSettings()
        s.opacity = 0.05; s.paperOpacity = 0.01
        s.save(d)
        var l = PresenterSettings.load(d)
        precondition(l.opacity == 0.1 && l.paperOpacity == 0.1)
        s.opacity = 0.1; s.paperOpacity = 0.15
        s.save(d)
        l = PresenterSettings.load(d)
        precondition(l.opacity == 0.1 && l.paperOpacity == 0.15, "10% itself is kept")
        s.opacity = 2; s.paperOpacity = 1.5
        s.save(d)
        l = PresenterSettings.load(d)
        precondition(l.opacity == 1 && l.paperOpacity == 1)
    }

    check("Glass's see-through grows evenly as its opacity goes down, as Paper's does (blur and tint together)") {
        var s = PresenterSettings()
        precondition(s.glassBlurAlpha == 1, "Glass at 85% looks as before")
        s.opacity = 1; precondition(s.glassBlurAlpha == 1)
        // What shows through is what both the blur and the page's tint let pass: (1 - blur) x (1 - opacity).
        func through(_ o: Double) -> Double { s.opacity = o; return (1 - s.glassBlurAlpha) * (1 - o) }
        for o in stride(from: 0.1, through: 0.85, by: 0.05) {
            precondition(abs(through(o) - 1.2 * (0.85 - o)) < 1e-9, "even steps at \(o)")
        }
        s.opacity = 0.1; precondition(s.glassBlurAlpha < 1e-9, "no blur at 10%")
    }

    check("the Opacity slider edits the look in use; the other look keeps its value") {
        var s = PresenterSettings()
        precondition(s.lookOpacity == 0.97, "paper by default")
        s.lookOpacity = 0.4
        precondition(s.paperOpacity == 0.4 && s.opacity == 0.85)
        s.theme = "glass"
        precondition(s.lookOpacity == 0.85)
        s.lookOpacity = 0.5
        precondition(s.opacity == 0.5 && s.paperOpacity == 0.4)
    }

    check("the strip's look pill switches Paper and Glass; each keeps its own opacity; anything else goes to Glass") {
        var s = PresenterSettings()
        s.paperOpacity = 0.4; s.opacity = 0.3; s.textSize = 40
        s.switchLook(); precondition(s.theme == "glass" && s.lookOpacity == 0.3)
        s.switchLook(); precondition(s.theme == "paper" && s.lookOpacity == 0.4)
        precondition(s.opacity == 0.3 && s.paperOpacity == 0.4 && s.textSize == 40, "nothing else changes")
        s.theme = "odd"; s.switchLook(); precondition(s.theme == "glass")
    }

    check("a look change is any change of the look or either look's opacity") {
        let a = PresenterSettings()
        var b = a
        precondition(!b.lookDiffers(from: a))
        b.textSize = 40; b.factor = 1.2
        precondition(!b.lookDiffers(from: a), "text size and pace are not the look")
        b = a; b.paperOpacity = 0.5
        precondition(b.lookDiffers(from: a), "Paper's opacity is part of the look")
        b = a; b.opacity = 0.5
        precondition(b.lookDiffers(from: a))
        b = a; b.theme = "glass"
        precondition(b.lookDiffers(from: a))
    }
}
