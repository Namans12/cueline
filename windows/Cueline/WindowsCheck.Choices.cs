using Cueline.Core;
using Microsoft.Web.WebView2.Core;

namespace Cueline;

/// <summary>The windows check's choices items, in the real page: a script chosen while the page is starting or
/// restarting is the one that shows, a locked file says so, and a click on the strip's look pill switches the look, in the page, the
/// settings and the open Settings window. Off every screen, settings never written.</summary>
static partial class WindowsCheck
{
    const string Chosen = "# Chosen\nThe chosen script.\nIts second line.\n";

    static async Task CheckChoices(List<Item> items)
    {
        using var s = await TestStrip.Start();
        s.App.Load("chosen at start.md", Chosen);   // the page has not even loaded its sample yet
        items.Add(new("a script chosen while the strip starts is the one that shows", await Shown(s, "chosen at start.md", "Chosen"), Ok(s, "chosen at start.md")));

        var atStart = s.SampleOpacity is { } o ? await o : "not seen";
        var later = await Page(s, TestStrip.Opacity);
        items.Add(new("the page's own sample is never seen at start", $"opacity with the sample {atStart}, with the script {later}", atStart == "\"0\"" && later == "\"1\""));

        s.Kill(CoreWebView2ProcessKind.Renderer);
        await Until(() => s.App.Session.Phase == PagePhase.WaitingForSample, 5000);
        s.App.Load("first.md", "# First\nNot this one.\n");
        s.App.Load("chosen at restart.md", Chosen);
        items.Add(new("a script chosen while the strip restarts is the one that shows, the newest if there are two",
            await Shown(s, "chosen at restart.md", "Chosen"), Ok(s, "chosen at restart.md")));

        var generation = s.App.Session.Generation;
        s.App.Load("a.md", "# A\nFirst.\n");
        s.App.Load("b.md", Chosen);
        var both = await Shown(s, "b.md", "Chosen");
        await Pump(500);
        items.Add(new("two scripts chosen at once: the second one shows, without a restart", both,
            Ok(s, "b.md") && s.App.Session.Generation == generation));

        var path = Path.Combine(Path.GetTempPath(), $"cueline-check-{Environment.ProcessId}.txt");
        try
        {
            using var locked = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            var w = s.App.Window;
            w.SetFrame(new Rectangle(-32000, -32000, (int)(Geometry.DefaultWidth * w.DpiScale), (int)(200 * w.DpiScale)));
            s.App.LoadFile(path);   // as a drop does (the Open dialog refuses such a file itself)
            await Pump(300);
            var pill = await Page(s, "(e=>e.scrollWidth<=e.clientWidth?e.innerText:'cut: '+e.innerText)(document.querySelector('[data-act=toggle]'))");
            items.Add(new("a file another app has locked: the strip says to close it, and the message fits", pill, pill == $"\"{ScriptFile.InUseMessage}\""));
        }
        finally { File.Delete(path); }

        using var window = new SettingsWindow(s.App) { Quiet = true };
        window.CreateControl();
        var results = new List<string>();
        var ok = true;
        var first = s.App.Settings.Theme;   // the checks run with the user's own look and opacities
        foreach (var want in new[] { first == "glass" ? "paper" : "glass", first })
        {
            await Page(s, "(()=>{const r=document.querySelector('[data-act=look]').getBoundingClientRect();presenter.clickAt(r.x+r.width/2,r.y+r.height/2)})()");
            await Until(() => s.App.Settings.Theme == want, 3000);
            await Pump(200);
            var page = await Page(s, "document.documentElement.dataset.theme");
            results.Add($"settings={s.App.Settings.Theme} page={page} Settings window={window.LookShown}");
            ok &= s.App.Settings.Theme == want && page == $"\"{want}\"" && window.LookShown == $"{(want == "glass" ? "Glass" : "Paper")} {Math.Round(s.App.Settings.LookOpacity * 100)}%";
        }
        items.Add(new("a click on the strip's look pill switches Paper and Glass, and Settings follows", string.Join("; ", results), ok));
    }

    static bool Ok(TestStrip s, string name) =>
        s.App.Settings.LastScript?.Name == name && s.App.Settings.Recents.FirstOrDefault()?.Name == name && s.App.StripUsable;

    /// <summary>Waits until the script is recorded, then gives what the page shows.</summary>
    static async Task<string> Shown(TestStrip s, string name, string title)
    {
        await Until(() => Ok(s, name), 30000);
        await Pump(300);
        return $"recorded={s.App.Settings.LastScript?.Name}, the page shows {await Page(s, "document.getElementById('strip').innerText.replace(/\\s+/g,' ').slice(0,90)")} ({title})";
    }

    static Task<string> Page(TestStrip s, string js) => s.App.Web.Core!.ExecuteScriptAsync(js);
}
