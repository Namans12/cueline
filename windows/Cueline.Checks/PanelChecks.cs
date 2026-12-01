using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>
/// The Settings control panel's pure parts. The Mac's window-level checks have no Windows counterpart: Windows has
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
    }
}
