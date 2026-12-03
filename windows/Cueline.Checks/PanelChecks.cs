using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>
/// The Settings control panel's pure parts: the playback state, the key recorder and the speech language list. The Mac's window-level checks have no Windows counterpart: Windows has
/// one topmost band instead of numbered levels, so there is no WindowLevels to check.
/// </summary>
static class PanelChecks
{
    public static void Run()
    {
        Check("the control panel shows the playback state the way the menu and the pill do", () =>
        {
            var p = new PanelState(ScriptName: null, Voice: false, Playing: false, Factor: 1.05, StripVisible: true);
            Equal("Sample script", p.ScriptTitle, "the built-in sample before any script loads");
            Expect(p.PauseTitle == "Resume" && p.ModeIndex == 0);
            Expect(p.PaceText == "105%" && p.PaceEnabled, p.PaceText);
            Equal("Hide Strip", p.StripTitle);
            p = p with { Playing = true, StripVisible = false, Factor = 0.8, ScriptName = "Launch talk.md" };
            Expect(p.PauseTitle == "Pause" && p.StripTitle == "Show Strip" && p.PaceText == "80%");
            Equal("Launch talk.md", p.ScriptTitle);
            p = p with { Voice = true };
            Expect(p.ModeIndex == 1 && !p.PaceEnabled && p.PaceText == "Follows your voice", "no pace in voice mode");
            foreach (var t in new[] { p.ScriptTitle, p.PauseTitle, p.StripTitle, p.PaceText, string.Concat(PanelState.Modes) }) NoDashes(t);
            Equal(new[] { "Steady pace", "Follow my voice" }, PanelState.Modes.ToArray(), "the same names as the menu");
        });

        Check("the menu's pace line reads like the pill and Settings, from the live pace", () =>
        {
            var p = new PanelState(null, false, true, 1, true);
            Equal("Pace: 100%", p.PaceTitle);
            Equal("Pace: 115%", (p with { Factor = 1.15 }).PaceTitle);
            Equal("Pace: 113%", (p with { Factor = 1.125 }).PaceTitle, "halves round up, as on the Mac");
            Equal("Pace: follows your voice", (p with { Voice = true }).PaceTitle);
        });

        Check("once the strip cannot be shown, the menu and Settings say so and offer nothing", () =>
        {
            var p = new PanelState(null, false, false, 1, StripVisible: false);
            Expect(p.StripUsable && p.StripTitle == "Show Strip", "usable by default");
            p = p with { StripUsable = false };
            Equal("Strip unavailable", p.StripTitle);
            Equal("Strip unavailable", (p with { StripVisible = true }).StripTitle, "never Hide Strip for a strip that is gone");
            Expect(StripFailure.Message.Contains("Quit and reopen Cueline"), StripFailure.Message);
            NoDashes(StripFailure.Message);
            NoDashes(StripFailure.Title);
        });

        Check("when WebView2 can't start at all, the message says to install it, not to reopen", () =>
        {
            Equal((StripFailure.Title, StripFailure.Message), StripFailure.For(StripProblem.Stopped));
            var (title, message) = StripFailure.For(StripProblem.NoRuntime);
            Expect(message.Contains("Microsoft Edge WebView2 Runtime") && !message.Contains("Quit and reopen"), message);
            Expect(StripFailure.For(StripProblem.MissingFiles).Message.Contains("Install Cueline again"));
            foreach (var p in Enum.GetValues<StripProblem>())
            {
                NoDashes(StripFailure.For(p).Title);
                NoDashes(StripFailure.For(p).Message);
            }
            NoDashes(title);
        });

        Check("the key recorder waits for the real key, cancels on Escape and records a usable combo", () =>
        {
            const uint VkControl = 0x11, VkLControl = 0xA2, VkMenu = 0x12, VkShift = 0x10, VkLWin = 0x5B, VkJ = 0x4A, VkF6 = 0x75;
            foreach (var m in new[] { VkControl, VkLControl, VkMenu, VkShift, VkLWin })
                Equal(KeyRecorder.Kind.Wait, KeyRecorder.Press(m, ctrl: true, alt: true, shift: false, win: false).Kind, $"modifier 0x{m:X} alone");
            Equal(KeyRecorder.Kind.Cancel, KeyRecorder.Press(KeyRecorder.VkEscape, false, false, false, false).Kind);
            Equal(KeyRecorder.Kind.Cancel, KeyRecorder.Press(KeyRecorder.VkEscape, true, true, false, false).Kind, "Escape cancels with modifiers too");
            var r = KeyRecorder.Press(VkJ, ctrl: true, alt: false, shift: true, win: false);
            Equal(KeyRecorder.Kind.Recorded, r.Kind);
            Equal("ctrl+shift+j", r.Combo?.Canonical);
            Equal("Ctrl+Alt+F6", KeyRecorder.Press(VkF6, true, true, false, false).Combo?.Display);
            Equal("alt+win+j", KeyRecorder.Press(VkJ, false, true, false, true).Combo?.Canonical);
        });

        Check("the key recorder says why a key cannot be used, as the Mac does", () =>
        {
            var r = KeyRecorder.Press(0x4A, ctrl: false, alt: true, shift: false, win: false);
            Equal(KeyRecorder.Kind.Refused, r.Kind);
            Equal(KeyCombo.NeedsCtrlMessage, r.Message, "no Ctrl or Win");
            Equal(KeyCombo.NeedsCtrlMessage, KeyRecorder.Press(0x20, false, false, false, false).Message, "Space alone");
            Equal(KeyCombo.UnusableMessage, KeyRecorder.Press(0x09, true, false, false, false).Message, "Ctrl+Tab");
            Equal(KeyCombo.UnusableMessage, KeyRecorder.Press(0x2E, false, false, false, true).Message, "Win+Delete");
            Expect(KeyRecorder.Press(0x09, true, false, false, false).Combo is null);
            NoDashes(KeyRecorder.DuplicateMessage);
        });

        Check("a refused key says whether another app or a key above has it", () =>
        {
            var s = new PresenterSettings();
            s.Keys[KeyAction.Faster] = "ctrl+alt+space";
            var combos = s.Combos();
            IReadOnlyList<KeyAction> refused = [KeyAction.Back, KeyAction.Faster];
            Equal("", KeyRecorder.Refusal(KeyAction.Toggle, combos, refused), "registered");
            Equal(KeyCombo.TakenMessage, KeyRecorder.Refusal(KeyAction.Back, combos, refused), "the system refused it");
            Equal(KeyRecorder.DuplicateMessage, KeyRecorder.Refusal(KeyAction.Faster, combos, refused), "Pause or resume has it");
            Equal("", KeyRecorder.Refusal(KeyAction.Faster, combos, []), "nothing refused");
        });

        Check("speech languages are listed by name, sorted, unknown names as is", () =>
        {
            var named = SpeechLanguage.Named(["fr-FR", "en-US", "de-DE"]);
            Equal(3, named.Count);
            var names = named.Select(n => n.Name).ToArray();
            Equal(names.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray(), names, "sorted by name");
            Expect(named.All(n => n.Name.Length > 0 && n.Name != n.Id), string.Join(", ", names));
            Equal("en-US", named.First(n => n.Name == SpeechLanguage.DisplayName("en-US")).Id);
            Equal(SpeechLanguage.DisplayName("en-US"), SpeechLanguage.DisplayName("en_US"), "underscore form");
            Equal("", SpeechLanguage.DisplayName(""));
            Equal("not a language!", SpeechLanguage.DisplayName("not a language!"));
        });
    }
}
