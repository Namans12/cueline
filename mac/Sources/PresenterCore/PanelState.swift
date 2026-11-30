/// What the Settings control panel shows for the script and playback, so it reads like the menu and the strip's pill.
public struct PanelState: Equatable, Sendable {
    /// The loaded script's file name; nil while the built-in sample shows.
    public var scriptName: String?
    /// Follow my voice is chosen (the menu's Mode).
    public var voice: Bool
    /// Steady pace is running, or voice mode is listening.
    public var playing: Bool
    /// The steady pace factor, 0.80 to 1.50.
    public var factor: Double
    public var stripVisible: Bool
    /// False once the strip can never be shown again in this run (its page kept stopping, or could not load).
    public var stripUsable: Bool

    public init(scriptName: String?, voice: Bool, playing: Bool, factor: Double, stripVisible: Bool, stripUsable: Bool = true) {
        self.scriptName = scriptName; self.voice = voice; self.playing = playing
        self.factor = factor; self.stripVisible = stripVisible; self.stripUsable = stripUsable
    }

    /// The Mode choices, in the menu's order and words.
    public static let modes = ["Steady pace", "Follow my voice"]
    public var modeIndex: Int { voice ? 1 : 0 }
    public var scriptTitle: String { scriptName ?? "Sample script" }
    public var pauseTitle: String { playing ? "Pause" : "Resume" }
    /// The show or hide control's title; it is disabled while the strip is unusable.
    public var stripTitle: String { !stripUsable ? "Strip unavailable" : stripVisible ? "Hide Strip" : "Show Strip" }
    /// Voice mode moves with the voice, so pace does not apply there.
    public var paceEnabled: Bool { !voice }
    public var paceText: String { voice ? "Follows your voice" : "\(Int((factor * 100).rounded()))%" }
    /// The menu bar menu's pace line.
    public var paceTitle: String { voice ? "Pace: follows your voice" : "Pace: \(paceText)" }
}
