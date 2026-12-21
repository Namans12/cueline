import Foundation
import PresenterCore

/// Checks for the app's own windows (above the strip) and the Settings control panel's pure parts.
func panelChecks() {
    check("the strip sits just below the drag level and app windows sit above the strip") {
        let dragging = 500
        precondition(WindowLevels.strip(draggingWindow: dragging) == 499)
        precondition(WindowLevels.appWindow(draggingWindow: dragging) == 500)
        precondition(WindowLevels.appWindow(draggingWindow: dragging) > WindowLevels.strip(draggingWindow: dragging))
    }

    check("the strip drops below the menu bar menu while it is open, and stays above normal windows") {
        let popUp = 101, normal = 0
        let level = WindowLevels.stripWhileMenuOpen(popUpMenu: popUp)
        precondition(level < popUp && level > normal)
        precondition(level < WindowLevels.strip(draggingWindow: 500))
    }

    check("the control panel shows the playback state the way the menu and the pill do") {
        var p = PanelState(scriptName: nil, voice: false, playing: false, factor: 1.05, stripVisible: true)
        precondition(p.scriptTitle == "Sample script", "the built-in sample before any script loads")
        precondition(p.pauseTitle == "Resume" && p.modeIndex == 0)
        precondition(p.paceText == "105%" && p.paceEnabled)
        precondition(p.stripTitle == "Hide Strip")
        p.playing = true; p.stripVisible = false; p.factor = 0.8; p.scriptName = "Launch talk.md"
        precondition(p.pauseTitle == "Pause" && p.stripTitle == "Show Strip" && p.paceText == "80%")
        precondition(p.scriptTitle == "Launch talk.md")
        p.voice = true
        precondition(p.modeIndex == 1 && !p.paceEnabled && p.paceText == "Follows your voice", "no pace in voice mode")
        for t in [p.scriptTitle, p.pauseTitle, p.stripTitle, p.paceText, PanelState.modes.joined()] {
            for d in ["\u{2014}", "\u{2013}"] { precondition(!t.contains(d), "dash in \(t)") }
        }
        precondition(PanelState.modes == ["Steady pace", "Follow my voice"], "the same names as the menu")
    }

    check("the menu's pace line reads like the pill and Settings, from the live pace") {
        var p = PanelState(scriptName: nil, voice: false, playing: true, factor: 1, stripVisible: true)
        precondition(p.paceTitle == "Pace: 100%", p.paceTitle)
        p.factor = 1.15
        precondition(p.paceTitle == "Pace: 115%", p.paceTitle)
        p.voice = true
        precondition(p.paceTitle == "Pace: follows your voice", p.paceTitle)
    }

    check("once the strip cannot be shown, the menu and Settings say so and offer nothing") {
        var p = PanelState(scriptName: nil, voice: false, playing: false, factor: 1, stripVisible: false)
        precondition(p.stripUsable && p.stripTitle == "Show Strip", "usable by default")
        p.stripUsable = false
        precondition(p.stripTitle == "Strip unavailable" && !p.stripUsable)
        p.stripVisible = true
        precondition(p.stripTitle == "Strip unavailable", "never Hide Strip for a strip that is gone")
        let m = StripFailure.message, t = StripFailure.title
        precondition(m.contains("Quit and reopen Cueline"), m)
        for d in ["\u{2014}", "\u{2013}"] { precondition(!m.contains(d) && !t.contains(d), "dash in the alert") }
    }
}
