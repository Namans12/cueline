import AppKit
import PresenterCore

func check(_ name: String, _ body: () throws -> Void) {
    do { try body() } catch { preconditionFailure("\(name) threw \(error)") }
    print("ok \(name)")
}

let typesMessage = "Cueline opens .md, .txt, .docx, .doc, .rtf, .srt, .vtt and .json scripts."

func tempFile(_ name: String, _ data: Data) throws -> URL {
    let dir = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
    try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
    let url = dir.appendingPathComponent(name)
    try data.write(to: url)
    return url
}

func message(of error: Error) -> String {
    (error as? LocalizedError)?.errorDescription ?? "\(error)"
}

check("default keys parse and round-trip") {
    let defaults = PresenterSettings()
    for action in Action.allCases {
        let s = defaults.keys[action]!
        let combo = KeyCombo(s)
        precondition(combo != nil, "\(s) did not parse")
        precondition(combo!.string == s, "\(s) round-trip gave \(combo!.string)")
    }
    precondition(defaults.keys[.toggle] == "ctrl+opt+space")
    precondition(defaults.keys[.showHide] == "ctrl+opt+h")
}

check("key display") {
    precondition(KeyCombo("ctrl+opt+space")?.display == "⌃⌥Space")
    precondition(KeyCombo("ctrl+opt+up")?.display == "⌃⌥↑")
    precondition(KeyCombo("ctrl+opt+h")?.display == "⌃⌥H")
}

check("key codes") {
    precondition(KeyCombo("ctrl+opt+space")?.keyCode == 49)
    precondition(KeyCombo("ctrl+opt+up")?.keyCode == 126)
    precondition(KeyCombo("ctrl+opt+down")?.keyCode == 125)
    precondition(KeyCombo("ctrl+opt+left")?.keyCode == 123)
    precondition(KeyCombo("ctrl+opt+right")?.keyCode == 124)
    precondition(KeyCombo("ctrl+opt+h")?.keyCode == 4)
    precondition(KeyCombo("cmd+shift+f5")?.keyCode == 96)
}

check("bad key strings are rejected") {
    precondition(KeyCombo("hyper+q") == nil)
    precondition(KeyCombo("ctrl+opt") == nil)
    precondition(KeyCombo("space") == nil)
    precondition(KeyCombo("") == nil)
}

check("settings round-trip") {
    let suite = "cueline.checks.\(UUID().uuidString)"
    let d = UserDefaults(suiteName: suite)!
    defer { d.removePersistentDomain(forName: suite) }
    var s = PresenterSettings()
    s.visible = 4
    s.textSize = 32
    s.keys[.faster] = "cmd+shift+f"
    s.speechLocale = "en-GB"
    s.frame = [10, 20, 760, 200]
    s.lastScript = LastScript(name: "a.md", text: "hello", line: 3)
    s.save(d)
    precondition(PresenterSettings.load(d) == s)
}

check("settings clamp") {
    let suite = "cueline.checks.\(UUID().uuidString)"
    let d = UserDefaults(suiteName: suite)!
    defer { d.removePersistentDomain(forName: suite) }
    var s = PresenterSettings()
    s.visible = 9
    s.factor = 3
    s.opacity = 0
    s.save(d)
    let l = PresenterSettings.load(d)
    precondition(l.visible == 5)
    precondition(l.factor == 1.5)
    precondition(l.opacity == 0.3)
    s.textSize = 99
    s.defaultWpm = 999
    s.save(d)
    precondition(PresenterSettings.load(d).textSize == 48 && PresenterSettings.load(d).defaultWpm == 200)
    s.textSize = 2
    s.defaultWpm = 5
    s.visible = 0
    s.factor = 0.1
    s.save(d)
    let l2 = PresenterSettings.load(d)
    precondition(l2.visible == 2)
    precondition(l2.factor == 0.8)
    precondition(l2.textSize == 18 && l2.defaultWpm == 100)
}

check("settings load defaults when empty") {
    let suite = "cueline.checks.\(UUID().uuidString)"
    let d = UserDefaults(suiteName: suite)!
    defer { d.removePersistentDomain(forName: suite) }
    precondition(PresenterSettings.load(d) == PresenterSettings())
    precondition(PresenterSettings().visible == 3 && PresenterSettings().factor == 1.0)
}

check("bad key string falls back to default") {
    var s = PresenterSettings()
    s.keys[.back] = "hyper+q"
    precondition(s.combo(for: .back) == KeyCombo("ctrl+opt+up")!)
    s.keys[.back] = "cmd+b"
    precondition(s.combo(for: .back) == KeyCombo("cmd+b")!)
}

check("recents keep 5 newest, de-duplicated by name") {
    var s = PresenterSettings()
    for n in ["a", "b", "c", "d", "e", "f"] { s.recents = s.addingRecent(LastScript(name: n, text: n, line: 0)) }
    precondition(s.recents.map { $0.name } == ["f", "e", "d", "c", "b"])
    s.recents = s.addingRecent(LastScript(name: "d", text: "new", line: 2))
    precondition(s.recents.map { $0.name } == ["d", "f", "e", "c", "b"])
    precondition(s.recents[0].text == "new")
}

check("keys are stored as a plain dictionary and unknown actions are ignored") {
    let json = #"{"visible":4,"textSize":30,"keys":{"toggle":"cmd+b","mystery":"ctrl+x","back":"hyper+q"}}"#
    let s = try JSONDecoder().decode(PresenterSettings.self, from: Data(json.utf8))
    precondition(s.visible == 4 && s.textSize == 30)
    precondition(s.combo(for: .toggle) == KeyCombo("cmd+b")!)
    precondition(s.combo(for: .back) == KeyCombo("ctrl+opt+up")!)
    precondition(s.combo(for: .faster) == KeyCombo("ctrl+opt+right")!)
    let out = try JSONEncoder().encode(s)
    let obj = try JSONSerialization.jsonObject(with: out) as! [String: Any]
    precondition((obj["keys"] as? [String: String])?["toggle"] == "cmd+b")
}

check("combo from a pressed key") {
    precondition(KeyCombo(keyCode: 49, ctrl: true, opt: true, shift: false, cmd: false) == KeyCombo("ctrl+opt+space"))
    precondition(KeyCombo(keyCode: 4, ctrl: true, opt: false, shift: true, cmd: false)?.string == "ctrl+shift+h")
    precondition(KeyCombo(keyCode: 96, ctrl: true, opt: false, shift: false, cmd: false)?.string == "ctrl+f5")
    precondition(KeyCombo(keyCode: 49, ctrl: false, opt: false, shift: false, cmd: false) == nil)
    precondition(KeyCombo(keyCode: 53, ctrl: true, opt: false, shift: false, cmd: false) == nil)
}

check("combos need Control or Command") {
    for m in ["shift", "opt", "opt+shift"] { precondition(KeyCombo("\(m)+p") == nil, m) }
    precondition(KeyCombo("ctrl+p") != nil && KeyCombo("cmd+p") != nil && KeyCombo("ctrl+shift+p") != nil)
    precondition(KeyCombo(keyCode: 35, ctrl: false, opt: false, shift: true, cmd: false) == nil)
    precondition(KeyCombo(keyCode: 35, ctrl: false, opt: true, shift: false, cmd: false) == nil)
    precondition(KeyCombo(keyCode: 35, ctrl: false, opt: true, shift: true, cmd: false) == nil)
    precondition(KeyCombo(keyCode: 35, ctrl: false, opt: true, shift: false, cmd: true) != nil)
    var s = PresenterSettings()
    s.keys[.back] = "shift+p"
    precondition(s.combo(for: .back) == KeyCombo("ctrl+opt+up")!)  // a stored Shift-only key falls back
}

check("word and rtf files are read as text, one paragraph per line") {
    let doc = NSAttributedString(string: "# Intro\nHello there, café.\nSecond line.\n\nThird {say: three}.")
    let kinds: [(String, NSAttributedString.DocumentType)] = [("docx", .officeOpenXML), ("doc", .docFormat), ("rtf", .rtf)]
    for (ext, type) in kinds {
        let data = try doc.data(from: NSRange(location: 0, length: doc.length), documentAttributes: [.documentType: type])
        let r = try ScriptFile.read(try tempFile("talk.\(ext)", data))
        precondition(r.name == "talk.\(ext)")
        let lines = r.text.components(separatedBy: "\n").map { $0.trimmingCharacters(in: .whitespaces) }
        precondition(lines.starts(with: ["# Intro", "Hello there, café.", "Second line.", "", "Third {say: three}."]), "\(ext): \(lines)")
        precondition(!r.text.contains("\r") && !r.text.contains("\u{2028}") && !r.text.contains("\u{2029}"), ext)
    }
}

check("a broken word file says it could not be read") {
    for ext in ["docx", "doc", "rtf"] {
        let url = try tempFile("bad.\(ext)", Data([1, 2, 3]))
        do { _ = try ScriptFile.read(url); preconditionFailure("should throw") }
        catch { precondition(message(of: error) == "That file could not be read. Try saving it as .docx or .txt.", message(of: error)) }
    }
}

check("the open panel and drops allow the same types") {
    precondition(ScriptFile.allowed == ["md", "markdown", "txt", "docx", "doc", "rtf", "srt", "vtt", "json"])
}

check("pdf is refused with the allowed types message") {
    let url = try tempFile("talk.pdf", Data([1, 2, 3]))
    do { _ = try ScriptFile.read(url); preconditionFailure("should throw") }
    catch { precondition(message(of: error) == typesMessage, message(of: error)) }
}

check("utf-16 with BOM is decoded") {
    var data = Data([0xFF, 0xFE])
    data.append("Héllo\nworld".data(using: .utf16LittleEndian)!)
    let url = try tempFile("u16.txt", data)
    let r = try ScriptFile.read(url)
    precondition(r.text == "Héllo\nworld", r.text)
    precondition(r.name == "u16.txt")
}

check("utf-8 and latin-1 are decoded") {
    let a = try ScriptFile.read(try tempFile("a.md", "café".data(using: .utf8)!))
    precondition(a.text == "café")
    let b = try ScriptFile.read(try tempFile("b.txt", Data([0x63, 0x61, 0x66, 0xE9])))
    precondition(b.text == "café", b.text)
}

check("bridge call is one safe line") {
    let js = Bridge.call("load", ["a.md", "x\"</script>\n\u{2028}y"])
    precondition(!js.contains("\n") && !js.contains("\r"))
    precondition(!js.contains("\u{2028}") && !js.contains("\u{2029}"))
    precondition(js.hasPrefix("presenter.load(") && js.hasSuffix(")"))
    let inner = String(js.dropFirst("presenter.load(".count).dropLast())
    let parsed = try JSONSerialization.jsonObject(with: Data(("[" + inner + "]").utf8)) as! [Any]
    precondition(parsed[0] as? String == "a.md")
    precondition(parsed[1] as? String == "x\"</script>\n\u{2028}y")
}

check("bridge call fragments") {
    precondition(Bridge.call("setFactor", [1.25]) == "presenter.setFactor(1.25)")
    precondition(Bridge.call("pause", []) == "presenter.pause()")
}

check("minimum height grows with text size and fits the bar plus a two-row current line") {
    precondition(Geometry.minHeight(textSize: 18) < Geometry.minHeight(textSize: 28))
    precondition(Geometry.minHeight(textSize: 28) < Geometry.minHeight(textSize: 48))
    for ts in [18.0, 28, 48] {
        // strip.css: 67 pt of padding, border, bar and progress line; a current line of two rows
        // (2 x 1.28) with its margins (0.12 + 0.14) is 2.82 x the text size.
        precondition(Geometry.minHeight(textSize: ts) >= 67 + ts * 2.82, "\(ts)")
        precondition(Geometry.defaultHeight(textSize: ts) > Geometry.minHeight(textSize: ts), "\(ts)")
    }
}

check("default frame is centred and 8 pt from the top") {
    let screen = CGRect(x: 100, y: 50, width: 1440, height: 850)
    let f = Geometry.defaultFrame(in: screen, width: 760, height: 200)
    precondition(f.midX == screen.midX)
    precondition(f.maxY == screen.maxY - 8)
    precondition(f.width == 760 && f.height == 200)
    let narrow = CGRect(x: 0, y: 0, width: 500, height: 800)
    let g = Geometry.defaultFrame(in: narrow, width: 760, height: 200)
    precondition(g.width == 468 && g.minX >= 0 && g.maxX <= 500)
}

check("bridge call survives NaN and infinity") {
    precondition(Bridge.call("setFactor", [Double.nan]) == "presenter.setFactor(null)")
    precondition(Bridge.call("x", [Double.infinity, ["a": -Double.infinity]]) == "presenter.x(null,{\"a\":null})")
}

check("stored frame is validated") {
    let screens = [CGRect(x: 0, y: 0, width: 1440, height: 900)]
    precondition(Geometry.validFrame([100, 100, 700, 200], screens: screens) != nil)
    precondition(Geometry.validFrame(nil, screens: screens) == nil)
    precondition(Geometry.validFrame([1, 2, 3], screens: screens) == nil)
    precondition(Geometry.validFrame([.nan, 0, 700, 200], screens: screens) == nil)
    precondition(Geometry.validFrame([5000, 5000, 700, 200], screens: screens) == nil)
    precondition(Geometry.validFrame([0, 0, 0, 200], screens: screens) == nil)
    // top-centre must be on a screen: a frame mostly off the left edge with its centre off-screen is refused
    precondition(Geometry.validFrame([-800, 100, 700, 200], screens: screens) == nil)
    precondition(Geometry.validFrame([-300, 100, 700, 200], screens: screens) != nil)
    precondition(Geometry.validFrame([100, 700, 700, 200], screens: screens) != nil)   // top exactly on the edge
    precondition(Geometry.validFrame([100, 750, 700, 200], screens: screens) == nil)   // top above the screen
}

check("theme defaults to paper, including old settings without it") {
    precondition(PresenterSettings().theme == "paper")
    let old = #"{"visible":4,"textSize":30,"opacity":0.6}"#
    let s = try JSONDecoder().decode(PresenterSettings.self, from: Data(old.utf8))
    precondition(s.theme == "paper" && s.textSize == 30 && s.opacity == 0.6)
    let suite = "cueline.checks.\(UUID().uuidString)"
    let d = UserDefaults(suiteName: suite)!
    defer { d.removePersistentDomain(forName: suite) }
    var g = PresenterSettings()
    g.theme = "glass"
    g.save(d)
    precondition(PresenterSettings.load(d).theme == "glass")
    g.theme = "neon"
    g.save(d)
    precondition(PresenterSettings.load(d).theme == "paper")
}

let dashes = ["\u{2014}", "\u{2013}"]

check("script prompt has every filled field") {
    var f = ScriptPrompt.Fields()
    f.about = "Our new offline mode"
    f.audience = "Support leads"
    f.minutes = 3
    f.tone = "Warm and direct"
    f.sections = "Why offline\n\n- How it works\n  Questions  \n"
    f.material = "Offline mode shipped on 12 May.\nIt syncs within 5 seconds."
    let p = ScriptPrompt.build(f)
    for s in ["Our new offline mode", "Audience: Support leads", "Tone: Warm and direct", "3 minutes", "about 420 spoken words",
              "- Why offline\n- How it works\n- Questions\n", "Offline mode shipped on 12 May.\nIt syncs within 5 seconds."] {
        precondition(p.contains(s), "missing: \(s)")
    }
    precondition(!p.contains("- - How"), "bullets are not doubled")
    precondition(!p.contains("Describe the talk"), "no placeholder when the talk is described")
}

check("script prompt leaves out empty fields and defaults to 5 minutes") {
    var f = ScriptPrompt.Fields()
    f.audience = "   "
    f.sections = "\n \n"
    let p = ScriptPrompt.build(f)
    precondition(ScriptPrompt.Fields().minutes == 5)
    for s in ["Audience:", "Tone:", "## Slides or sections", "## Material to use"] { precondition(!p.contains(s), "should leave out: \(s)") }
    precondition(p.contains("5 minutes") && p.contains("about 700 spoken words"))
    precondition(p.contains("Describe the talk"), "an empty topic asks the reader to describe it")
    f.minutes = 0
    precondition(ScriptPrompt.build(f).contains("about 140 spoken words"), "at least one minute")
}

check("script prompt asks for Cueline's presenting format") {
    let p = ScriptPrompt.build(ScriptPrompt.Fields())
    for s in ["title:", "wpm: 140", "# ", "6 to 16 words", "No times", "> ", "{say: ", "{pause: 1}", "no em dashes",
              "talk.cueline.md", "```markdown", "unsure", "End on one clear line"] {
        precondition(p.contains(s), "missing: \(s)")
    }
    for d in dashes { precondition(!p.contains(d), "the template has an em or en dash") }
    precondition(p.contains("reply with the script in one fenced ```markdown block, then, outside the block, list each line you were unsure about"))
    precondition(!p.contains("reply with only the script"), "the unsure lines go outside the block")
}

voiceChecks()

panelChecks()
