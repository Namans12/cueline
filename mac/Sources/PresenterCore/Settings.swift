import Foundation

public struct LastScript: Codable, Equatable, Sendable {
    public var name: String
    public var text: String
    public var line: Int
    public init(name: String, text: String, line: Int) {
        self.name = name; self.text = text; self.line = line
    }
}

public struct PresenterSettings: Codable, Equatable, Sendable {
    /// No longer used (the strip's height is set by dragging); kept so old settings still decode.
    public var visible = 3
    /// The strip's look: "paper" (Paper, the default) or "glass".
    public var theme = "paper"
    public static let themes = ["paper", "glass"]
    public var textSize = 28.0
    /// Each look's background opacity, 10% to 100%: Glass uses `opacity`, Paper `paperOpacity`.
    public var opacity = 0.85
    public var paperOpacity = 0.97
    public static let opacityRange = 0.1...1.0
    public var defaultWpm = 150
    public var factor = 1.0
    public var keys: [Action: String] = PresenterSettings.defaultKeys
    public var speechLocale: String? = nil
    /// Who Ask listens to, and which Claude model answers: "haiku" (Faster) or "sonnet" (Smarter).
    public var askHearing: Hearing = .callerAndMe
    public var askModel = "haiku"
    public static let askModels = ["haiku", "sonnet"]
    /// Which assistant answers, whether each call is kept as a chat, and the chat picked per assistant (key: the
    /// assistant's raw value; no entry means a new chat each call).
    public var askAssistant: Assistant = .claude
    public var askSaveChats = false
    /// Claude Code and Codex continue a picked chat in a copy (false) or in the chat itself (true).
    public var askChatInPlace = false
    public var askChats: [String: ChatRef] = [:]
    /// What kind of call this is (it adds a few sentences to Ask's rules), and the presenter's own instructions, at most
    /// `AskPrompt.customLimit` characters. Both go to the user's own assistant with each Ask.
    public var askMode: AskMode = .general
    public var askInstructions = ""
    /// Where End Call and Write Recap saves a Markdown file. Nil (the default) writes no file: the recap shows on the strip only.
    public var askRecapFolder: String? = nil
    /// Ask can send one picture of the screen under the mouse with the screen key. Off until the presenter turns it on.
    public var askIncludeScreen = false
    /// Keep listening during a call: from the call's first Ask until End Call, a new script or quit, the call (and the
    /// microphone, with the mic icon) is heard and turned into text on this Mac, kept in memory only. Off until turned on.
    public var askKeepListening = false
    public var frame: [Double]? = nil
    public var lastScript: LastScript? = nil
    public var recents: [LastScript] = []
    public static let maxRecents = 5

    public static let defaultKeys: [Action: String] = [
        .toggle: "ctrl+opt+space", .back: "ctrl+opt+up", .forward: "ctrl+opt+down",
        .slower: "ctrl+opt+left", .faster: "ctrl+opt+right", .showHide: "ctrl+opt+h",
        .ask: "ctrl+opt+a", .history: "ctrl+opt+r", .type: "ctrl+opt+t",
        .askScreen: "ctrl+opt+s",
    ]
    static let storageKey = "cueline.presenter.settings"

    public init() {}

    private enum CodingKeys: String, CodingKey {
        case visible, theme, textSize, opacity, paperOpacity, defaultWpm, factor, keys, speechLocale, askHearing, askModel, askAssistant, askSaveChats, askChatInPlace, askChats, askMode, askInstructions, askRecapFolder, askIncludeScreen, askKeepListening, frame, lastScript, recents
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        visible = try c.decodeIfPresent(Int.self, forKey: .visible) ?? visible
        theme = (try? c.decodeIfPresent(String.self, forKey: .theme)) ?? theme
        textSize = try c.decodeIfPresent(Double.self, forKey: .textSize) ?? textSize
        opacity = try c.decodeIfPresent(Double.self, forKey: .opacity) ?? opacity
        paperOpacity = try c.decodeIfPresent(Double.self, forKey: .paperOpacity) ?? paperOpacity
        defaultWpm = try c.decodeIfPresent(Int.self, forKey: .defaultWpm) ?? defaultWpm
        factor = try c.decodeIfPresent(Double.self, forKey: .factor) ?? factor
        if let k = try? c.decodeIfPresent([String: String].self, forKey: .keys) {
            for (name, combo) in k { if let a = Action(rawValue: name) { keys[a] = combo } }  // unknown actions are ignored
        }
        speechLocale = try c.decodeIfPresent(String.self, forKey: .speechLocale)
        askHearing = (try? c.decodeIfPresent(Hearing.self, forKey: .askHearing)) ?? askHearing
        let model = (try? c.decodeIfPresent(String.self, forKey: .askModel)) ?? askModel
        askModel = Self.askModels.contains(model) ? model : "haiku"
        askAssistant = (try? c.decodeIfPresent(Assistant.self, forKey: .askAssistant)) ?? askAssistant
        askSaveChats = (try? c.decodeIfPresent(Bool.self, forKey: .askSaveChats)) ?? askSaveChats
        askChatInPlace = (try? c.decodeIfPresent(Bool.self, forKey: .askChatInPlace)) ?? askChatInPlace
        askChats = Self.decodeChats(c)
        askMode = (try? c.decodeIfPresent(AskMode.self, forKey: .askMode)) ?? askMode
        askInstructions = String(((try? c.decodeIfPresent(String.self, forKey: .askInstructions)) ?? askInstructions).prefix(AskPrompt.customLimit))
        let folder = (try? c.decodeIfPresent(String.self, forKey: .askRecapFolder)) ?? nil
        askRecapFolder = folder?.isEmpty == false ? folder : nil
        askIncludeScreen = (try? c.decodeIfPresent(Bool.self, forKey: .askIncludeScreen)) ?? askIncludeScreen
        askKeepListening = (try? c.decodeIfPresent(Bool.self, forKey: .askKeepListening)) ?? askKeepListening
        frame = try c.decodeIfPresent([Double].self, forKey: .frame)
        lastScript = try c.decodeIfPresent(LastScript.self, forKey: .lastScript)
        recents = (try? c.decodeIfPresent([LastScript].self, forKey: .recents)) ?? []
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(visible, forKey: .visible)
        try c.encode(theme, forKey: .theme)
        try c.encode(textSize, forKey: .textSize)
        try c.encode(opacity, forKey: .opacity)
        try c.encode(paperOpacity, forKey: .paperOpacity)
        try c.encode(defaultWpm, forKey: .defaultWpm)
        try c.encode(factor, forKey: .factor)
        var k: [String: String] = [:]
        for (a, s) in keys { k[a.rawValue] = s }
        try c.encode(k, forKey: .keys)
        try c.encodeIfPresent(speechLocale, forKey: .speechLocale)
        try c.encode(askHearing, forKey: .askHearing)
        try c.encode(askModel, forKey: .askModel)
        try c.encode(askAssistant, forKey: .askAssistant)
        try c.encode(askSaveChats, forKey: .askSaveChats)
        try c.encode(askChatInPlace, forKey: .askChatInPlace)
        try c.encode(askChats, forKey: .askChats)
        try c.encode(askMode, forKey: .askMode)
        try c.encode(askInstructions, forKey: .askInstructions)
        try c.encodeIfPresent(askRecapFolder, forKey: .askRecapFolder)
        try c.encode(askIncludeScreen, forKey: .askIncludeScreen)
        try c.encode(askKeepListening, forKey: .askKeepListening)
        try c.encodeIfPresent(frame, forKey: .frame)
        try c.encodeIfPresent(lastScript, forKey: .lastScript)
        try c.encode(recents, forKey: .recents)
    }

    /// The screen key is registered: the switch is on and the chosen assistant can take a picture. With the switch off, or
    /// with Antigravity, the key stays free for other apps.
    public var screenKeyOn: Bool { askIncludeScreen && askAssistant.acceptsImage }

    /// The picked chat of each assistant. A broken entry or an unknown assistant is dropped; the rest stays.
    private static func decodeChats(_ c: KeyedDecodingContainer<CodingKeys>) -> [String: ChatRef] {
        guard let raw = try? c.decode([String: LenientChat].self, forKey: .askChats) else { return [:] }
        return raw.reduce(into: [:]) { out, pair in
            if Assistant(rawValue: pair.key) != nil, let chat = pair.value.chat { out[pair.key] = chat }
        }
    }

    private struct LenientChat: Decodable {
        let chat: ChatRef?
        init(from decoder: Decoder) throws { chat = try? ChatRef(from: decoder) }
    }

    /// The chat picked for `assistant`, if any.
    public func askChat(for assistant: Assistant) -> ChatRef? { askChats[assistant.rawValue] }

    /// The recent list with `script` first, any earlier entry of the same name removed, at most 5 kept.
    public func addingRecent(_ script: LastScript) -> [LastScript] {
        Array(([script] + recents.filter { $0.name != script.name }).prefix(Self.maxRecents))
    }

    public static func load(_ d: UserDefaults) -> PresenterSettings {
        guard let data = d.data(forKey: storageKey),
              var s = try? JSONDecoder().decode(PresenterSettings.self, from: data)
        else { return PresenterSettings() }
        s.visible = min(5, max(2, s.visible))
        s.factor = min(1.5, max(0.8, s.factor))
        s.opacity = clampOpacity(s.opacity)
        s.paperOpacity = clampOpacity(s.paperOpacity)
        s.textSize = min(48, max(18, s.textSize))
        s.defaultWpm = min(200, max(100, s.defaultWpm))
        if !themes.contains(s.theme) { s.theme = "paper" }
        return s
    }

    public static func clampOpacity(_ v: Double) -> Double {
        v.isFinite ? min(opacityRange.upperBound, max(opacityRange.lowerBound, v)) : 1
    }

    /// The strip's look pill: Paper becomes Glass and Glass becomes Paper (each keeps its own opacity).
    public mutating func switchLook() { theme = theme == "glass" ? "paper" : "glass" }

    /// The opacity of the look in use; setting it changes only that look's value.
    public var lookOpacity: Double {
        get { theme == "glass" ? opacity : paperOpacity }
        set { if theme == "glass" { opacity = newValue } else { paperOpacity = newValue } }
    }

    /// True when the look (which look, or either look's opacity) differs, so the strip's shadow must be redrawn.
    public func lookDiffers(from o: PresenterSettings) -> Bool {
        theme != o.theme || opacity != o.opacity || paperOpacity != o.paperOpacity
    }

    /// Glass's real blur behind the page: full at the default opacity (0.85) and above. Below it, the screen shows
    /// through both the blur and the page's dark tint (alpha = opacity), so fading both with the slider made Glass
    /// stay solid for a while and then open up all at once. The blur fades just enough that what shows through,
    /// (1 - blur) x (1 - opacity), grows evenly: 1.2 x (0.85 - opacity), 90% at 10% as Paper is. No blur at 10%.
    public var glassBlurAlpha: Double {
        guard opacity < 0.85 else { return 1 }
        return min(1, max(0, 1 - 1.2 * (0.85 - opacity) / (1 - opacity)))
    }

    public func save(_ d: UserDefaults) {
        if let data = try? JSONEncoder().encode(self) { d.set(data, forKey: Self.storageKey) }
    }

    /// Actions whose combo is the same as an earlier action's in `actions` (later action -> the earlier one that has it).
    /// Two actions on one combo cannot both work, so the app registers only the earlier one and Settings names it.
    /// The new default keys come last in `Action`, so a key the user already gave another action keeps working.
    public func keyConflicts(in actions: [Action]) -> [Action: Action] {
        var seen: [(UInt32, UInt32, Action)] = []
        var out: [Action: Action] = [:]
        for a in actions {
            let c = combo(for: a)
            if let first = seen.first(where: { $0.0 == c.keyCode && $0.1 == c.carbonModifiers }) { out[a] = first.2 } else { seen.append((c.keyCode, c.carbonModifiers, a)) }
        }
        return out
    }

    /// The combo for an action; an unparseable stored string falls back to the default.
    public func combo(for action: Action) -> KeyCombo {
        if let s = keys[action], let c = KeyCombo(s) { return c }
        return KeyCombo(Self.defaultKeys[action]!)!
    }
}
