using System.Text;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The Copy AI Prompt text: word for word the Mac's.</summary>
static class PromptChecks
{
    public static void Run()
    {
        Check("script prompt is byte for byte the Mac's ScriptPrompt.swift", () =>
        {
            var mac = SwiftPrompt.Build(RepoFiles.Read("mac/Sources/PresenterCore/ScriptPrompt.swift"));
            var win = ScriptPrompt.Build();
            if (win == mac) return;
            var i = 0;
            while (i < Math.Min(win.Length, mac.Length) && win[i] == mac[i]) i++;
            throw new CheckFailed($"first difference at character {i}: Mac \"{Around(mac, i)}\", Windows \"{Around(win, i)}\"");
        });

        Check("script prompt is identical as UTF-8 bytes too", () =>
        {
            var mac = SwiftPrompt.Build(RepoFiles.Read("mac/Sources/PresenterCore/ScriptPrompt.swift"));
            Expect(Encoding.UTF8.GetBytes(ScriptPrompt.Build()).AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(mac)));
            Expect(!ScriptPrompt.Build().Contains('\r'), "LF line endings, whatever git did to the source files");
        });

        Check("script prompt covers every rule", () =>
        {
            var p = ScriptPrompt.Build();
            foreach (var s in new[] { "script, slides, notes or draft", "pasted after this prompt", "reshape it without changing its meaning",
                                      "write one from the material", "title", "wpm: 140", "# Heading", "6 to 16 words", "No times",
                                      "> notes", "never read aloud", "{say: ...}", "numbers, versions, acronyms", "{pause: 1}",
                                      "no filler", "no em dashes", "no new claims", "<talk-name>.cueline.md", "coding agent",
                                      "chat AI", "one fenced markdown block", "outside the block", "unsure" })
                Expect(p.Contains(s), "missing: " + s);
            Expect(p.Contains("```markdown"), "has a format example");
        });

        Check("script prompt has no dashes and no form fields", () =>
        {
            var p = ScriptPrompt.Build();
            NoDashes(p);
            foreach (var s in new[] { "Audience:", "Tone:", "Target length", "## The talk", "## Material to use" })
                Expect(!p.Contains(s), "left over: " + s);
            Expect(p.Contains(".cueline.md"), "mentions the file extension");
        });

        Check("the Swift reader understands escapes, interpolation and indentation", () =>
        {
            var swift = string.Join("\n",
                "enum P {",
                "    static let b = \"x\\ty\"",
                "    static let a = \"\"\"",
                "    one",
                "      two \\(b)",
                "",
                "    \"\"\"",
                "    public static func build() -> String {",
                "        [\"q\\\"\\n\\(a)\", \"\"\"",
                "            z",
                "            \"\"\",].joined(separator: \"--\")",
                "    }",
                "}");
            Equal("q\"\none\n  two x\ty\n--z", SwiftPrompt.Build(swift));
        });
    }

    static string Around(string s, int i) => s.Substring(Math.Max(0, i - 20), Math.Min(40, s.Length - Math.Max(0, i - 20))).Replace("\n", "\\n");
}
