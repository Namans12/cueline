using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Cueline.Core;
using Microsoft.Web.WebView2.Core;

namespace Cueline;

/// <summary>The windows check's recovery items: the strip's own WebView2 processes are ended (never anyone
/// else's), and the strip must come back on the same line, until the third restart within a minute.</summary>
static partial class WindowsCheck
{
    const string RecoveryScript = "# Check\nThe first line.\nThe second line.\nThe third line.\nThe fourth line.\nThe fifth line.\n";
    const int RecoveryLine = 3;

    /// <summary>A real strip (off-screen, settings never written, no keys, no voice) showing a script at line 3.</summary>
    sealed class TestStrip : IDisposable
    {
        public readonly PresenterApp App;
        public int? Line;   // the line of the page's latest position message
        /// <summary>How visible the page was (CSS opacity) while it still showed its own sample; "0" is right.</summary>
        public Task<string>? SampleOpacity;

        TestStrip(PresenterApp app)
        {
            App = app;
            app.Settings.LastScript = new LastScript("check.md", RecoveryScript, RecoveryLine);   // in memory only (DryRun)
        }

        public static async Task<TestStrip> Start(Func<PresenterParts, PresenterParts>? change = null, Action<PresenterSettings>? set = null)
        {
            var parts = PresenterParts.Default with { HotKeys = _ => new NoHotKeys(), Voice = (page, _) => new SteadyOnlyVoice(page) };
            if (change is not null) parts = change(parts);
            var s = new TestStrip(new PresenterApp(parts) { DryRun = true });
            set?.Invoke(s.App.Settings);   // in memory only (DryRun)
            s.App.Web.Message += s.Note;
            await s.App.StartAsync(show: false, frame: new Rectangle(-32000, -32000, 760, 200));
            s.App.Window.ShowStrip();
            return s;
        }

        public const string Opacity = "getComputedStyle(document.documentElement).opacity";

        void Note(string json)
        {
            SampleOpacity ??= App.Web.Core!.ExecuteScriptAsync(Opacity);   // the first message is the sample's "loaded"
            using var d = JsonDocument.Parse(json);
            if (d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("type", out var t) &&
                t.GetString() == "position" && d.RootElement.TryGetProperty("line", out var l)) Line = l.GetInt32();
        }

        /// <summary>The script is back at its line, and positions are saved again.</summary>
        public bool Restored => App.Session.Phase == PagePhase.Live && App.Session.TrustPositions && Line == RecoveryLine;

        public int Kill(CoreWebView2ProcessKind? kind)
        {
            var core = App.Web.Core!;
            var pid = kind is { } k ? core.Environment.GetProcessInfos().First(p => p.Kind == k).ProcessId : (int)core.BrowserProcessId;
            Line = null;
            using var p = Process.GetProcessById(pid);
            p.Kill();
            return pid;
        }

        public static void FailNextRestarts(int n) => global::Cueline.Strip.StripWeb.FailRestartsForCheck = n;

        public void Dispose() => App.Dispose();
    }

    static async Task CheckRecovery(List<Item> items)
    {
        using (var s = await TestStrip.Start())
        {
            var up = await Until(() => s.Restored, 30000);
            items.Add(new("recovery: the strip shows the script at its line", $"line {s.Line}", up));
            if (!up) return;
            var pid = s.Kill(null);
            var back = await Until(() => s.Restored || !s.App.StripUsable, 30000) && s.Restored;
            items.Add(new("recovery: browser process ended, the strip comes back on the same line",
                $"ended msedgewebview2 {pid}; usable={YesNo(s.App.StripUsable)} line={s.Line} phase={s.App.Session.Phase}", back && s.App.StripUsable));
            if (!back) return;

            // Again, and this time the new environment cannot be made once: that counts as one more death (the
            // budget's third this minute), and the next try brings the strip back.
            TestStrip.FailNextRestarts(1);
            pid = s.Kill(null);
            back = await Until(() => s.Restored || !s.App.StripUsable, 30000) && s.Restored;
            items.Add(new("recovery: a failed restart goes through the budget and is tried again",
                $"ended msedgewebview2 {pid}; usable={YesNo(s.App.StripUsable)} line={s.Line}", back && s.App.StripUsable));
        }

        using (var s = await TestStrip.Start())
        {
            if (!await Until(() => s.Restored, 30000)) { items.Add(new("recovery: renderer budget", "the strip did not start", false)); return; }
            var results = new List<string>();
            CloseFailureAlert();
            for (var i = 1; i <= 4; i++)
            {
                var pid = s.Kill(CoreWebView2ProcessKind.Renderer);
                await Until(() => s.Restored || !s.App.StripUsable, 20000);
                results.Add($"{i}: ended {pid}, {(s.App.StripUsable ? (s.Restored ? "back at line " + s.Line : "not back") : "gave up")}");
                if (!s.App.StripUsable) break;
            }
            var ok = results.Count == 4 && results.Take(3).All(r => r.Contains("back at line")) && !s.App.StripUsable;
            items.Add(new("recovery: 3 renderer deaths in a minute come back, the 4th gives up", string.Join("; ", results), ok));
            await Pump(1500);   // the alert opens after the give-up; the timer closes it
        }
    }

    /// <summary>WebView2 pointed at an empty folder for its runtime (in this process only), as on a PC without it:
    /// the strip is not shown and the message says to install the runtime.</summary>
    static async Task CheckNoRuntime(List<Item> items)
    {
        const string Var = "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER";
        var empty = Directory.CreateTempSubdirectory("cueline-no-webview2-");
        var old = Environment.GetEnvironmentVariable(Var);
        Environment.SetEnvironmentVariable(Var, empty.FullName);
        try
        {
            CloseFailureAlert();
            using var s = await TestStrip.Start();
            await Until(() => s.App.FailureMessage is not null, 10000);
            var ok = !s.App.StripUsable && s.App.FailureMessage == StripFailure.RuntimeMessage;
            items.Add(new("no WebView2 runtime: the strip is not shown and the message says to install it",
                $"usable={YesNo(s.App.StripUsable)} message=\"{s.App.FailureMessage}\"", ok));
            await Pump(1000);   // the timer closes the alert
        }
        finally
        {
            Environment.SetEnvironmentVariable(Var, old);
            try { empty.Delete(); } catch (IOException) { }
        }
    }

    static async Task<bool> Until(Func<bool> condition, int ms)
    {
        var until = Environment.TickCount64 + ms;
        while (!condition())
        {
            if (Environment.TickCount64 > until) return false;
            await Task.Delay(50);
        }
        return true;
    }

    static string YesNo(bool b) => b ? "yes" : "no";

    /// <summary>The give-up alert (ShowStripFailure) is modal: click its OK button from a timer once it is up.</summary>
    static void CloseFailureAlert()
    {
        var t = new System.Windows.Forms.Timer { Interval = 300 };
        var left = 600;
        t.Tick += (_, _) =>
        {
            var found = false;
            EnumThreadWindows(Native.Win32.GetCurrentThreadId(), (h, _) =>
            {
                if (Native.Win32.IsWindowVisible(h) && ClassOf(h) == "#32770") { found = true; SendMessage(h, 0x0466 /* TDM_CLICK_BUTTON */, 1 /* IDOK */, IntPtr.Zero); }
                return true;
            }, IntPtr.Zero);
            if (found || --left == 0) t.Dispose();
        };
        t.Start();
    }

    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd, int msg, nint w, IntPtr l);
}
