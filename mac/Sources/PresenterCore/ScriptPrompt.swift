import Foundation

/// The "Write a Script with AI" prompt: one prompt that works in any chat AI or coding agent and asks for a
/// Cueline presenting script. Modelled on Cueline's src/prompt.js, but for a live talk rather than a video.
public enum ScriptPrompt {
    public struct Fields: Equatable {
        public var about = ""
        public var audience = ""
        public var minutes = 5
        public var tone = ""
        public var sections = ""     // one per line
        public var material = ""     // pasted notes, facts or an outline
        public init() {}
    }

    public static let wordsPerMinute = 140

    static let example = """
    ---
    title: <short title>
    wpm: 140
    ---

    # <Slide or section name>
    > <optional note for me: a slide change or an action, never read aloud>
    <first spoken line>
    <line with a number, version or acronym> {say: <how to say it>}
    <line before a deliberate pause> {pause: 1}
    """

    static let rules = """
    Rules:
    - Start with front matter giving the title and wpm: 140.
    - One "# Heading" for each slide or section. Headings are not read aloud.
    - One spoken sentence or clause per line, usually 6 to 16 words. Split long sentences.
    - No times. Cueline paces the lines from their word count and follows my voice.
    - Lines starting with ">" are notes to me, such as "> Next slide" or "> Open the demo". They are never read aloud.
    - Add {say: ...} at the end of a line when the spoken words differ from the written ones (numbers, versions, acronyms).
    - Add {pause: 1} at the end of a line where I should stop for a moment, such as after a question or before the key point.
    - Plain spoken English: short words, active voice, no filler, no hype, no claims beyond the material.
    - No emoji, no stage directions inside spoken lines, no em dashes.
    - Write about 140 words for each minute of the target length.
    - End on one clear line the audience should remember.
    """

    private static func clean(_ s: String) -> String { s.trimmingCharacters(in: .whitespacesAndNewlines) }

    /// Sections, one per line: blank lines dropped, a leading "-", "*" or "•" bullet removed.
    static func sectionList(_ s: String) -> [String] {
        s.components(separatedBy: .newlines).compactMap { line in
            var t = clean(line)
            if let first = t.first, "-*•".contains(first) { t = clean(String(t.dropFirst())) }
            return t.isEmpty ? nil : t
        }
    }

    public static func build(_ f: Fields) -> String {
        let minutes = max(1, f.minutes)
        let about = clean(f.about), audience = clean(f.audience), tone = clean(f.tone), material = clean(f.material)
        let sections = sectionList(f.sections)

        var talk = [about.isEmpty
            ? "(Describe the talk: what it is about, what it is for, and the one thing listeners should remember.)"
            : about]
        if !audience.isEmpty { talk.append("Audience: \(audience)") }
        if !tone.isEmpty { talk.append("Tone: \(tone)") }
        talk.append("Target length: \(minutes) minute\(minutes == 1 ? "" : "s"), so about \(minutes * wordsPerMinute) spoken words in total.")

        var parts = [
            "You are writing the script for a live talk. I will read it aloud from Cueline, a teleprompter that sits at the top of my screen while I present and follows along as I speak. Write the words I will say, ready to read, not slide text or an essay.",
            "## The talk\n" + talk.joined(separator: "\n"),
        ]
        if !sections.isEmpty {
            parts.append("## Slides or sections\nWrite one \"# Heading\" for each of these, in this order:\n"
                + sections.map { "- \($0)" }.joined(separator: "\n"))
        }
        if !material.isEmpty {
            parts.append("## Material to use\nUse only this material for any claim, number or name:\n\n\"\"\"\n\(material)\n\"\"\"")
        } else {
            parts.append("## Facts\nIf a line needs a fact, number or name I have not given you, write a short placeholder such as [number] instead of guessing.")
        }
        parts.append("## Cueline format\nThe script looks like this:\n\n```markdown\n\(example)\n```\n\n\(rules)")
        parts.append("""
        ## Where to put it
        - If you are a coding agent that can write files: save the script as `talk.cueline.md` in the current folder, with no code fence around it, then reply with its path and list each line you were unsure about (a fact, a name or a pronunciation), one short bullet each.
        - If you are a chat AI: reply with the script in one fenced ```markdown block, then, outside the block, list each line you were unsure about (a fact, a name or a pronunciation), one short bullet each.
        """)
        return parts.joined(separator: "\n\n")
    }
}
