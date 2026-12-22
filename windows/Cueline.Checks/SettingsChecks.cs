using System.Text.Json;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The settings file: field names, defaults, clamps, round trips, and old, partial or broken files.</summary>
static class SettingsChecks
{
    static PresenterSettings SaveAndLoad(PresenterSettings s)
    {
        var path = TempFile("settings.json", []);
        SettingsFile.Save(s, path);
        return SettingsFile.Load(path);
    }

    public static void Run()
    {
        Check("settings defaults match the Mac", () =>
        {
            var s = new PresenterSettings();
            Equal(3, s.Visible);
            Equal("paper", s.Theme);
            Equal(28.0, s.TextSize);
            Equal(0.85, s.Opacity);
            Equal(0.97, s.PaperOpacity);
            Equal(150, s.DefaultWpm);
            Equal(1.0, s.Factor);
            Equal(7, s.Keys.Count);
            Equal(Hearing.CallerAndMe, s.AskHearing);
            Equal("haiku", s.AskModel);
            Expect(s.SpeechLocale is null && s.Frame is null && s.LastScript is null && s.Recents.Count == 0);
        });

        Check("settings round-trip through the file", () =>
        {
            var s = new PresenterSettings
            {
                Visible = 4, TextSize = 32, SpeechLocale = "en-GB", Frame = [10, 20, 760, 200], FrameScale = 1.5,
                LastScript = new LastScript("a.md", "hello\n\u2028\"quoted\" caf\u00E9", 3),
            };
            s.Keys[KeyAction.Faster] = "ctrl+shift+f";
            s.Recents = s.AddingRecent(new LastScript("b.md", "b", 1));
            Equal(s, SaveAndLoad(s));
        });

        Check("the file uses the Mac's field names", () =>
        {
            var s = new PresenterSettings { SpeechLocale = "en-US", Frame = [1, 2, 3, 4], LastScript = new LastScript("a", "t", 2) };
            s.Recents = s.AddingRecent(s.LastScript);
            using var doc = JsonDocument.Parse(s.ToJson());
            var names = doc.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
            Equal(new[] { "visible", "theme", "textSize", "opacity", "paperOpacity", "defaultWpm", "factor", "keys",
                          "speechLocale", "askHearing", "askModel", "frame", "lastScript", "recents" }, names);
            var last = doc.RootElement.GetProperty("lastScript");
            Equal(new[] { "name", "text", "line" }, last.EnumerateObject().Select(p => p.Name).ToArray());
            Equal("ctrl+alt+space", doc.RootElement.GetProperty("keys").GetProperty("toggle").GetString());
            var plain = JsonDocument.Parse(new PresenterSettings().ToJson()).RootElement;
            Expect(!plain.TryGetProperty("frame", out _) && !plain.TryGetProperty("frameScale", out _) && !plain.TryGetProperty("lastScript", out _), "empty optionals are left out");
        });

        Check("Ask settings: old files get the defaults, odd values too, and choices are kept", () =>
        {
            var old = PresenterSettings.Load("""{"theme":"glass"}""");
            Expect(old.AskHearing == Hearing.CallerAndMe && old.AskModel == "haiku" && old.Keys[KeyAction.Ask] == "ctrl+alt+a");
            var odd = PresenterSettings.Load("""{"askModel":"opus","askHearing":"x"}""");
            Expect(odd.AskHearing == Hearing.CallerAndMe && odd.AskModel == "haiku");
            var kept = PresenterSettings.Load("""{"askModel":"sonnet","askHearing":"caller"}""");
            Expect(kept.AskHearing == Hearing.Caller && kept.AskModel == "sonnet");
            Equal(kept, SaveAndLoad(kept));
            Expect(!kept.Equals(old) && !kept.Equals(new PresenterSettings { AskModel = "sonnet" }));
        });

        Check("settings clamp", () =>
        {
            var s = new PresenterSettings { Visible = 9, Factor = 3, Opacity = 0 };
            var l = SaveAndLoad(s);
            Equal(5, l.Visible);
            Equal(1.5, l.Factor);
            Expect(l.Opacity == 0.1 && l.PaperOpacity == 0.97);
            s.TextSize = 99; s.DefaultWpm = 999;
            l = SaveAndLoad(s);
            Expect(l.TextSize == 48 && l.DefaultWpm == 200);
            s.TextSize = 2; s.DefaultWpm = 5; s.Visible = 0; s.Factor = 0.1;
            l = SaveAndLoad(s);
            Equal(2, l.Visible);
            Equal(0.8, l.Factor);
            Expect(l.TextSize == 18 && l.DefaultWpm == 100);
        });

        Check("settings load defaults when the file is missing, empty or not JSON", () =>
        {
            var dir = Path.GetDirectoryName(TempFile("x", []))!;
            Equal(new PresenterSettings(), SettingsFile.Load(Path.Combine(dir, "missing.json")));
            Equal(new PresenterSettings(), SettingsFile.Load(TempFile("empty.json", [])));
            foreach (var junk in new[] { "not json", "[1,2]", "42", "null", "{\"theme\":", "\"text\"" })
                Equal(new PresenterSettings(), PresenterSettings.Load(junk), junk);
        });

        Check("old and partial files keep what they have and default the rest", () =>
        {
            var s = PresenterSettings.Load("""{"visible":4,"textSize":30,"opacity":0.6}""");
            Expect(s.Visible == 4 && s.TextSize == 30 && s.Opacity == 0.6);
            Expect(s.Theme == "paper" && s.PaperOpacity == 0.97 && s.DefaultWpm == 150 && s.Factor == 1.0);
            Expect(s.Recents.Count == 0 && s.LastScript is null && s.Frame is null);
        });

        Check("a broken field falls back on its own, the others stay", () =>
        {
            var json = """
                {"visible":"four","theme":7,"textSize":30,"opacity":"x","paperOpacity":0.5,"defaultWpm":120.5,
                 "factor":null,"keys":["ctrl+x"],"speechLocale":5,"frame":[1,"2",3,4],
                 "lastScript":{"name":"a.md","text":"hi"},"recents":"none"}
                """;
            var s = PresenterSettings.Load(json);
            var d = new PresenterSettings();
            Expect(s.TextSize == 30 && s.PaperOpacity == 0.5, "good fields are kept");
            Expect(s.Visible == d.Visible && s.Theme == d.Theme && s.Opacity == d.Opacity && s.DefaultWpm == d.DefaultWpm);
            Expect(s.Factor == d.Factor && s.SpeechLocale is null && s.Frame is null && s.LastScript is null);
            Equal(d.Keys[KeyAction.Toggle], s.Keys[KeyAction.Toggle]);
            Equal(0, s.Recents.Count);
        });

        Check("recents keep their good entries and at most 5", () =>
        {
            var json = """
                {"recents":[{"name":"a","text":"a","line":0},{"name":"b"},7,{"name":"c","text":"c","line":2},
                 {"name":"d","text":"d","line":0},{"name":"e","text":"e","line":0},{"name":"f","text":"f","line":0},
                 {"name":"g","text":"g","line":0}]}
                """;
            Equal(new[] { "a", "c", "d", "e", "f" }, PresenterSettings.Load(json).Recents.Select(r => r.Name).ToArray());
        });

        Check("recents keep 5 newest, de-duplicated by name", () =>
        {
            var s = new PresenterSettings();
            foreach (var n in new[] { "a", "b", "c", "d", "e", "f" }) s.Recents = s.AddingRecent(new LastScript(n, n, 0));
            Equal(new[] { "f", "e", "d", "c", "b" }, s.Recents.Select(r => r.Name).ToArray());
            s.Recents = s.AddingRecent(new LastScript("d", "new", 2));
            Equal(new[] { "d", "f", "e", "c", "b" }, s.Recents.Select(r => r.Name).ToArray());
            Equal("new", s.Recents[0].Text);
        });

        Check("keys are stored as a plain dictionary and unknown actions are ignored", () =>
        {
            var s = PresenterSettings.Load("""{"visible":4,"textSize":30,"keys":{"toggle":"ctrl+b","mystery":"ctrl+x","back":"hyper+q","faster":3}}""");
            Expect(s.Visible == 4 && s.TextSize == 30);
            Equal(KeyCombo.Parse("ctrl+b"), s.Combo(KeyAction.Toggle));
            Equal(KeyCombo.Parse("ctrl+alt+up"), s.Combo(KeyAction.Back));
            Equal(KeyCombo.Parse("ctrl+alt+right"), s.Combo(KeyAction.Faster));
            using var doc = JsonDocument.Parse(s.ToJson());
            Equal("ctrl+b", doc.RootElement.GetProperty("keys").GetProperty("toggle").GetString());
            Expect(!doc.RootElement.GetProperty("keys").TryGetProperty("mystery", out _));
        });

        Check("theme defaults to paper, including old settings without it", () =>
        {
            Equal("paper", new PresenterSettings().Theme);
            var g = new PresenterSettings { Theme = "glass" };
            Equal("glass", SaveAndLoad(g).Theme);
            g.Theme = "neon";
            Equal("paper", SaveAndLoad(g).Theme);
        });

        Check("saving replaces the file whole and makes its folder", () =>
        {
            var dir = Path.Combine(Path.GetDirectoryName(TempFile("x", []))!, "Cueline");
            var path = Path.Combine(dir, "settings.json");
            SettingsFile.Save(new PresenterSettings { TextSize = 40 }, path);
            SettingsFile.Save(new PresenterSettings { TextSize = 20 }, path);
            Equal(20.0, SettingsFile.Load(path).TextSize);
            Equal(new[] { "settings.json" }, Directory.GetFiles(dir).Select(Path.GetFileName).ToArray(), "no temporary file left");
        });

        Check("a damaged settings file is kept as .bad, not written over", () =>
        {
            foreach (var junk in new[] { "{\"textSize\":40,\"lastScript\":{\"name\":\"talk.md\",\"te", "\0\0\0\0", "[1,2]" })
            {
                var path = TempFile("settings.json", System.Text.Encoding.UTF8.GetBytes(junk));
                var s = SettingsFile.Load(path);
                Equal(new PresenterSettings(), s);
                SettingsFile.Save(s, path);
                Expect(File.Exists(path + ".bad"), "the damaged file is kept: " + junk);
                Equal(junk, File.ReadAllText(path + ".bad"));
                Equal(new PresenterSettings(), SettingsFile.Load(path), "the new file is good");
            }
        });

        Check("a settings file that is locked for a moment is still read", () =>
        {
            var path = TempFile("settings.json", System.Text.Encoding.UTF8.GetBytes(new PresenterSettings { TextSize = 40 }.ToJson()));
            var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var release = Task.Run(async () => { await Task.Delay(250); held.Dispose(); });
            Equal(40.0, SettingsFile.Load(path).TextSize);
            release.Wait();
        });

        Check("a settings file that could not be read at all is kept when settings are saved", () =>
        {
            var path = TempFile("settings.json", System.Text.Encoding.UTF8.GetBytes(new PresenterSettings { TextSize = 40 }.ToJson()));
            PresenterSettings s;
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) s = SettingsFile.Load(path);
            SettingsFile.Save(s, path);
            Equal(40.0, SettingsFile.Load(path + ".bad").TextSize);
        });

        Check("a broken character in the settings file loses only its own field", () =>
        {
            var s = PresenterSettings.Load("""{"textSize":40,"theme":"\ud800","lastScript":{"name":"\udc00","text":"a","line":0}}""");
            Expect(s.TextSize == 40 && s.Theme == "paper" && s.LastScript is null);
        });

        Check("the settings file lives in AppData\\Cueline", () =>
        {
            var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cueline", "settings.json");
            Equal(expected, SettingsFile.DefaultPath);
        });

        Check("clone and equality cover every field", () =>
        {
            var a = new PresenterSettings { Frame = [1, 2, 3, 4], LastScript = new LastScript("a", "b", 1) };
            var b = a.Clone();
            Equal(a, b);
            b.Frame![0] = 9;
            Expect(a.Frame[0] == 1, "the frame is copied");
            Expect(!a.Equals(b));
            b = a.Clone(); b.Keys[KeyAction.Back] = "ctrl+b";
            Expect(a.Keys[KeyAction.Back] == "ctrl+alt+up" && !a.Equals(b), "the keys are copied");
            b = a.Clone(); b.SpeechLocale = "fr-FR";
            Expect(!a.Equals(b));
        });
    }
}
