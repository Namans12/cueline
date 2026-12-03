using System.Text;
using System.Text.RegularExpressions;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Opening and dropping script files: allowed types, refusals, text encodings and the RTF hook.</summary>
static class FileChecks
{
    const string TypesMessage = "Cueline opens .md, .txt, .docx, .doc, .rtf, .srt, .vtt and .json scripts.";
    const string Unreadable = "That file could not be read. Try saving it as .docx or .txt.";

    public static void Run()
    {
        Check("the open dialog and drops allow the same types", () =>
        {
            Equal(new[] { "md", "markdown", "txt", "docx", "doc", "rtf", "srt", "vtt", "json" }, ScriptFile.Allowed.ToArray());
            Equal(TypesMessage, ScriptFile.TypesMessage);
        });

        Check("the refusal matches the page's dropCheck in mac/web/strip.js", () =>
        {
            var js = RepoFiles.Read("mac/web/strip.js");
            var message = Regex.Match(js, @"const TYPES_MESSAGE = '([^']*)';");
            var types = Regex.Match(js, @"const DROP_TYPES = \[([^\]]*)\];");
            Expect(message.Success && types.Success, "strip.js still declares TYPES_MESSAGE and DROP_TYPES");
            Equal(message.Groups[1].Value, ScriptFile.TypesMessage);
            var list = types.Groups[1].Value.Split(',').Select(t => t.Trim().Trim('\'')).ToArray();
            Equal(list, ScriptFile.Allowed.ToArray());
        });

        Check("refusal by name works like dropCheck", () =>
        {
            Expect(ScriptFile.Refusal("talk.md") is null && ScriptFile.Refusal("TALK.DOCX") is null && ScriptFile.Refusal("a.b.srt") is null);
            Equal(TypesMessage, ScriptFile.Refusal("talk.pdf"));
            Equal(TypesMessage, ScriptFile.Refusal("README"));
            Equal(TypesMessage, ScriptFile.Refusal("folder.md/notes"));
        });

        Check("pdf is refused with the allowed types message", () =>
        {
            var path = TempFile("talk.pdf", [1, 2, 3]);
            Throws(() => ScriptFile.Read(path), TypesMessage);
        });

        Check("an old .doc is refused with a plain message suggesting .docx", () =>
        {
            var path = TempFile("talk.doc", [0xD0, 0xCF, 0x11, 0xE0]);
            Throws(() => ScriptFile.Read(path), ScriptFile.DocMessage);
            Expect(ScriptFile.DocMessage.Contains(".docx"));
            NoDashes(ScriptFile.DocMessage);
        });

        Check("utf-16 with BOM is decoded", () =>
        {
            var le = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes("H\u00E9llo\nworld")).ToArray();
            var r = ScriptFile.Read(TempFile("u16.txt", le));
            Equal("H\u00E9llo\nworld", r.Text);
            Equal("u16.txt", r.Name);
            var be = new byte[] { 0xFE, 0xFF }.Concat(Encoding.BigEndianUnicode.GetBytes("big end")).ToArray();
            Equal("big end", ScriptFile.Read(TempFile("u16be.md", be)).Text);
        });

        Check("utf-8 and latin-1 are decoded", () =>
        {
            Equal("caf\u00E9", ScriptFile.Read(TempFile("a.md", Encoding.UTF8.GetBytes("caf\u00E9"))).Text);
            Equal("caf\u00E9", ScriptFile.Read(TempFile("b.txt", [0x63, 0x61, 0x66, 0xE9])).Text);
            var bom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("# Hi")).ToArray();
            Equal("# Hi", ScriptFile.Read(TempFile("c.md", bom)).Text, "the BOM is dropped");
            Equal("", ScriptFile.Read(TempFile("d.txt", [])).Text);
        });

        Check("a broken word or rtf file says it could not be read", () =>
        {
            Throws(() => ScriptFile.Read(TempFile("bad.docx", [1, 2, 3])), Unreadable);
            Throws(() => ScriptFile.Read(TempFile("bad.rtf", [1, 2, 3]), _ => throw new FormatException("bad")), Unreadable);
            Throws(() => ScriptFile.Read(TempFile("none.rtf", [1, 2, 3])), Unreadable);
        });

        Check("rtf is read by the app's converter, one paragraph per line", () =>
        {
            var path = TempFile("talk.rtf", Encoding.ASCII.GetBytes(@"{\rtf1 hi}"));
            string? seen = null;
            var r = ScriptFile.Read(path, p => { seen = p; return "# Intro\r\nHello\u2028there\rSecond\u2029\fThird\uFFFC."; });
            Equal(path, seen);
            Equal("talk.rtf", r.Name);
            Equal("# Intro\nHello\nthere\nSecond\n\nThird.", r.Text);
        });

        Check("a missing file says it could not be read", () =>
        {
            var dir = Path.GetDirectoryName(TempFile("x", []))!;
            Throws(() => ScriptFile.Read(Path.Combine(dir, "gone.md")), ScriptFile.OpenFailedMessage);
            Equal("That file could not be opened.", ScriptFile.OpenFailedMessage);
        });

        Check("script file messages are plain", () =>
        {
            foreach (var m in new[] { ScriptFile.TypesMessage, ScriptFile.UnreadableMessage, ScriptFile.NotTextMessage, ScriptFile.DocMessage, ScriptFile.DropUnreadableMessage, ScriptFile.OpenFailedMessage })
                NoDashes(m);
        });
    }
}
