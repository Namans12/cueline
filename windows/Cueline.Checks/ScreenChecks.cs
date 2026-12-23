using System.Text.Json;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Ask about my screen (ScreenChecks.swift): the picture's size, how it goes to each assistant, the chat plan, the
/// words of the prompt, the key and the setting. No picture is taken here.</summary>
static class ScreenChecks
{
    static readonly ScreenShot Shot = new([0xFF, 0xD8, 0xFF, 0xE0, 0x2F, 0x2B, 0x7E, 0], 1600, 900);

    public static void Run()
    {
        Check("a picture is cut to 1600 pixels on its long side, never grown, its shape kept", () =>
        {
            Equal((1600, 1034), ScreenAsk.Fit(3456, 2234));
            Equal((1034, 1600), ScreenAsk.Fit(2234, 3456), "portrait");
            Equal((1600, 900), ScreenAsk.Fit(5120, 2880));
            Equal((800, 600), ScreenAsk.Fit(800, 600), "small stays");
            Equal((1600, 1000), ScreenAsk.Fit(1600, 1000), "exactly the limit stays");
            Equal((1600, 998), ScreenAsk.Fit(1601, 999), "just over: cut, even");
            Equal((801, 601), ScreenAsk.Fit(801, 601), "odd and small: untouched");
            Equal((1200, 1200), ScreenAsk.Fit(3000, 3000, ScreenAsk.RetryLong));
            Equal((1600, 2), ScreenAsk.Fit(7000, 1));
            Expect(ScreenAsk.Fit(0, 100) is null && ScreenAsk.Fit(100, -1) is null);
        });

        Check("Claude Code gets one JSON line with the picture and then the text; the others' input is as before", () =>
        {
            var user = "Talk: \"T\"\nline two with a / slash, a \\ and caf\u00e9\n";
            var line = Assistant.Claude.Input("R", user, Shot);
            Expect(line.EndsWith('\n') && line.Count(c => c == '\n') == 1, line);
            var r = JsonDocument.Parse(line).RootElement;
            Equal("user", r.GetProperty("type").GetString());
            Equal("user", r.GetProperty("message").GetProperty("role").GetString());
            var content = r.GetProperty("message").GetProperty("content");
            Equal(2, content.GetArrayLength());
            Equal("image", content[0].GetProperty("type").GetString());
            var source = content[0].GetProperty("source");
            Equal("base64 image/jpeg", source.GetProperty("type").GetString() + " " + source.GetProperty("media_type").GetString());
            Expect(source.GetProperty("data").GetBytesFromBase64().SequenceEqual(Shot.Jpeg));
            Equal("text", content[1].GetProperty("type").GetString());
            Equal(user, content[1].GetProperty("text").GetString());
            Equal("U", Assistant.Claude.Input("R", "U"));
            Equal(Assistant.Codex.Input("R", "U"), Assistant.Codex.Input("R", "U", Shot), "Codex takes a file");
            Equal("", Assistant.Antigravity.Input("R", "U", Shot));
            Expect(Assistant.Claude.AcceptsImage() && Assistant.Codex.AcceptsImage() && !Assistant.Antigravity.AcceptsImage());
        });

        Check("only the picture's own arguments are added, and nothing that keeps the assistant shut is lost", () =>
        {
            string[] Args(Assistant a, ChatPlan p, bool screen, string? file) => [.. a.Arguments(p, "haiku", "R", "p", null, screen, file)];
            var plain = Args(Assistant.Claude, ChatPlan.Plain, false, null);
            var with = Args(Assistant.Claude, ChatPlan.Plain, true, null);
            Equal(new[] { "-p", "--input-format", "stream-json" }, with[..3]);
            Equal(plain, [with[0], .. with[3..]]);
            Expect(!plain.Contains("--input-format") && with.Contains("--no-session-persistence") && with[Array.IndexOf(with, "--tools") + 1] == "");
            foreach (var plan in new[] { ChatPlan.Plain, ChatPlan.ForScreen(Assistant.Codex, "abc-123") })
            {
                var before = Args(Assistant.Codex, plan, false, null);
                var after = Args(Assistant.Codex, plan, true, @"C:\a b\screen-1.jpg");
                Equal(new[] { @"--image=C:\a b\screen-1.jpg", "-" }, after[^2..], "the = form, so the - is never another file");
                Equal(before[..^1], after[..^2]);
                Expect(after.Contains("--ephemeral") && after.Contains("read-only"), string.Join(" ", after));
            }
            Equal(Args(Assistant.Antigravity, ChatPlan.Plain, false, null), Args(Assistant.Antigravity, ChatPlan.Plain, true, null));
        });

        Check("a screen Ask is never saved, named or the call's chat; a picked chat goes as text or an unsaved fork", () =>
        {
            foreach (var none in new[] { null, "" }) Equal(ChatPlan.Plain, ChatPlan.ForScreen(Assistant.Claude, none));
            Equal(new ChatPlan(ExcerptOf: "p1"), ChatPlan.ForScreen(Assistant.Claude, "p1"));
            Equal(new ChatPlan("p1", Fork: true), ChatPlan.ForScreen(Assistant.Codex, "p1"));
            Equal(ChatPlan.Plain, ChatPlan.ForScreen(Assistant.Antigravity, "p1"));
            foreach (var a in new[] { Assistant.Claude, Assistant.Codex }) Expect(!ChatPlan.ForScreen(a, "p1").Save && ChatPlan.ForScreen(a, "p1").IncludeEarlier);
        });

        Check("the prompt and the rules speak of a picture only when there is one, with the Mac's words", () =>
        {
            var script = new ScriptContext("T", "", ["one"], 0);
            var plain = AskPrompt.User("Them: hi", script);
            Equal(plain, AskPrompt.User("Them: hi", script, screen: false));
            foreach (var request in new[] { null, AskRequest.Preset(AskPreset.Check) })
            {
                var with = AskPrompt.User("Them: hi", script, request: request, screen: true);
                Expect(with.Contains("\n" + AskPrompt.ScreenLine + "\n\nHeard on the call:\nThem: hi\n"), with);
            }
            Equal(AskPrompt.Rules + "\n\n" + AskPrompt.ScreenRule, AskPrompt.RulesFor(AskMode.General, "", true));
            Expect(AskPrompt.RulesFor(AskMode.Sales, "Be brief.", true).StartsWith(AskPrompt.Rules + "\n\n" + AskPrompt.ScreenRule + "\n\nMode: Sales."));
            var mac = RepoFiles.Read("mac/Sources/PresenterCore/AskPrompt.swift");
            Expect(mac.Contains(AskPrompt.ScreenRule) && mac.Contains(AskPrompt.ScreenLine));
            foreach (var t in new[] { ScreenAsk.FailureText, ScreenAsk.AntigravityNote, ScreenAsk.OffNote, ScreenAsk.DroppedOff, ScreenAsk.DroppedAntigravity }) NoDashes(t);
            foreach (var t in new[] { ScreenAsk.AntigravityNote, ScreenAsk.OffNote, ScreenAsk.DroppedOff, ScreenAsk.DroppedAntigravity }) Expect(t.Length <= 60, t);
        });

        Check("the screen key takes a picture at the press that starts or ends a listen, not at the hold that cancels", () =>
        {
            foreach (var s in new AskState[] { new AskState.Idle(), new AskState.Answer(), new AskState.Error("x"), new AskState.Thinking(0) })
                Expect(ScreenAsk.TakesPicture(s, false, 0.1), s.ToString());
            var listening = new AskState.Listening(0);
            Expect(ScreenAsk.TakesPicture(listening, false, 0.1) && !ScreenAsk.TakesPicture(listening, true, 0.1) && !ScreenAsk.TakesPicture(listening, false, 0.9));
        });

        Check("the setting is off by default, kept, and holds the key only while the assistant takes pictures", () =>
        {
            var s = new PresenterSettings();
            Equal("ctrl+alt+s", s.Keys[KeyAction.AskScreen]);
            Expect(!s.AskIncludeScreen && !s.ScreenKeyOn && !s.Combos().ContainsKey(KeyAction.AskScreen) && s.Combos().Count == KeyActions.All.Count - 1);
            s.AskIncludeScreen = true;
            Expect(s.ScreenKeyOn && s.Combos().ContainsKey(KeyAction.AskScreen));
            Expect(SettingsJson.Decode(SettingsJson.Encode(s)).AskIncludeScreen);
            s.AskAssistant = Assistant.Antigravity;
            Expect(!s.ScreenKeyOn);
            foreach (var bad in new[] { "\"yes\"", "1", "null", "[]" }) Expect(!SettingsJson.Decode($"{{\"askIncludeScreen\":{bad}}}").AskIncludeScreen, bad);
            Expect(!SettingsJson.Decode("{\"theme\":\"glass\"}").AskIncludeScreen);
        });

        Check("a picture that fails is the error card from every state, and nothing is sent", () =>
        {
            var failed = new AskEvent.ScreenFailed("no");
            AskFlow At(params AskEvent[] events) { var f = new AskFlow(); foreach (var e in events) f.Handle(e, true); return f; }
            void Fails(AskFlow f, params AskEffect[] effects) { Equal(effects, f.Handle(failed, true).ToArray()); Equal(new AskState.Error("no"), f.State); }
            Fails(At(), new AskEffect.PausePlayback());
            Fails(At(new AskEvent.PillClick(0)), new AskEffect.StopListening());
            Fails(At(new AskEvent.PillClick(0), new AskEvent.Sendable(true), new AskEvent.PillClick(2)), new AskEffect.CancelAnswer());
            Fails(At(new AskEvent.Show()));
        });
    }
}
