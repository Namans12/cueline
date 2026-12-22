using System.Runtime.InteropServices;
using Cueline.Native;
using Cueline.Strip;
using Cueline.Windows;

namespace Cueline;

/// <summary>
/// `Cueline.exe --self-check [file]`: makes the real strip off-screen (never shown on a monitor, settings never
/// written), loads its page, and reports what Windows and WebView2 say about it. Exits 0 only when every required
/// item is right. The report goes to the console that started it and, if given, to a file.
/// </summary>
static partial class SelfCheck
{
    sealed record Item(string Name, string Value, bool Ok, bool Required = true);

    public static async Task<int> RunAsync(string? outFile)
    {
        var items = new List<Item>();
        var app = new PresenterApp(PresenterParts.Default) { DryRun = true };
        var offScreen = new Rectangle(-32000, -32000, 760, 200);
        await app.StartAsync(show: false, frame: offScreen);
        var w = app.Window;
        w.ShowStrip();

        // Wait for the page to load and post its first message (the sample), up to 30 s.
        var waited = 0;
        while (app.Session.Phase == Core.PagePhase.WaitingForSample && waited < 30000) { await Task.Delay(100); waited += 100; }
        var pageLoaded = app.Session.Phase != Core.PagePhase.WaitingForSample;

        items.Add(new("crashes not reported to Microsoft", $"WER ExcludedApplications has this exe for this user: {YesNo(ErrorReporting.Excluded)}", ErrorReporting.Excluded));
        items.Add(new("os build",$"{Environment.OSVersion.Version} (needs {CaptureGuard.MinBuild} or later)", CaptureGuard.OsSupported));

        var ex = w.ExStyle;
        bool Has(int flag) => (ex & flag) == flag;
        items.Add(new("strip ex styles", $"0x{ex:X8}", true, false));
        items.Add(new("  WS_EX_NOACTIVATE", YesNo(Has(Win32.WS_EX_NOACTIVATE)), Has(Win32.WS_EX_NOACTIVATE)));
        items.Add(new("  WS_EX_TOOLWINDOW", YesNo(Has(Win32.WS_EX_TOOLWINDOW)), Has(Win32.WS_EX_TOOLWINDOW)));
        items.Add(new("  WS_EX_TOPMOST", YesNo(Has(Win32.WS_EX_TOPMOST)), Has(Win32.WS_EX_TOPMOST)));
        items.Add(new("  WS_EX_APPWINDOW (taskbar button)", YesNo(Has(Win32.WS_EX_APPWINDOW)), !Has(Win32.WS_EX_APPWINDOW)));
        items.Add(new("  WS_EX_NOREDIRECTIONBITMAP", YesNo(Has(Win32.WS_EX_NOREDIRECTIONBITMAP)), true, false));

        var affinity = CaptureGuard.Read(w.Handle);
        var excluded = affinity == Win32.WDA_EXCLUDEFROMCAPTURE;
        items.Add(new("display affinity", $"0x{affinity:X} EXCLUDEFROMCAPTURE={YesNo(excluded)}", excluded));
        items.Add(new("--show-in-capture", CaptureGuard.ShowInCapture ? "set (verification only)" : "not set", !CaptureGuard.ShowInCapture));
        items.Add(new("other windows excluded before they show", YesNo(CaptureGuard.ExcludesBeforeShow), CaptureGuard.ExcludesBeforeShow || CaptureGuard.ShowInCapture));
        if (app.CaptureProblem is { } why) items.Add(new("capture problem", why, false));

        items.Add(new("webview2 runtime", app.Web.RuntimeVersion ?? "none", app.Web.RuntimeVersion is not null));
        var core = app.Web.Core;
        var s = core?.Settings;
        var visibleChildren = ChildWindows(w.Handle);
        items.Add(new("input hosting", $"visual (composition controller), child windows that can take clicks={visibleChildren} [{string.Join(", ", Children)}]", app.Web.Started && visibleChildren == 0));
        items.Add(new("dev tools off", YesNo(s is { AreDevToolsEnabled: false }), s is { AreDevToolsEnabled: false }));
        items.Add(new("context menus off", YesNo(s is { AreDefaultContextMenusEnabled: false }), s is { AreDefaultContextMenusEnabled: false }));
        items.Add(new("browser accelerator keys off", YesNo(s is { AreBrowserAcceleratorKeysEnabled: false }), s is { AreBrowserAcceleratorKeysEnabled: false }));
        items.Add(new("zoom off", YesNo(s is { IsZoomControlEnabled: false, IsPinchZoomEnabled: false }), s is { IsZoomControlEnabled: false, IsPinchZoomEnabled: false }));
        items.Add(new("autofill and password saving off", YesNo(s is { IsGeneralAutofillEnabled: false, IsPasswordAutosaveEnabled: false }), s is { IsGeneralAutofillEnabled: false, IsPasswordAutosaveEnabled: false }));

        var webOk = File.Exists(Path.Combine(StripWeb.WebFolder, "strip.html")) && File.Exists(Path.Combine(StripWeb.WebFolder, "parse.js"));
        items.Add(new("web folder", $"{StripWeb.WebFolder} (strip.html and parse.js {(webOk ? "present" : "MISSING")})", webOk));
        var source = core?.Source ?? "";
        var mapped = source.StartsWith(StripWeb.PageUrl, StringComparison.Ordinal) && pageLoaded;
        items.Add(new("web folder mapping", $"{StripWeb.Host} -> web, page {source}, loaded={YesNo(pageLoaded)}", mapped));

        // A request off the page's host must be refused by the app (127.0.0.1, so a failure stays on this PC).
        var before = app.Web.Blocked;
        if (core is not null)
        {
            await core.ExecuteScriptAsync("fetch('http://127.0.0.1:9/cueline-self-check',{mode:'no-cors'}).catch(function(){})");
            for (var i = 0; i < 30 && app.Web.Blocked == before; i++) await Task.Delay(100);
        }
        var blocked = app.Web.Blocked > before;
        items.Add(new("network block", blocked ? $"yes (refused {app.Web.LastBlocked})" : "no", blocked));
        var dropTarget = GetProp(w.Handle, "OleDropTargetInterface") != IntPtr.Zero;
        items.Add(new("drop target on the strip window", YesNo(dropTarget), dropTarget));
        items.Add(new("browser arguments", StripWeb.NoNetworkArguments, true, false));

        foreach (var line in app.Tray.Describe()) items.Add(new("tray menu", line, true, false));
        CheckKeysAndSettings(app, items);

        var helper = File.Exists(Path.Combine(AppContext.BaseDirectory, Core.PluginWire.HelperName));
        items.Add(new("plugin helper beside the exe", helper ? "present" : "MISSING", helper));

        // Follow my voice: the model is beside the exe and libvosk (beside it too) loads it. No microphone here.
        Speech.SpeechCheck.Files((ok, name, value) => items.Add(new(name, value, ok)));

        var failed = items.Count(i => i.Required && !i.Ok);
        var lines = new List<string> { "Cueline self-check" };
        lines.AddRange(items.Select(i => $"{(i.Required ? (i.Ok ? "ok  " : "FAIL") : "    ")} {i.Name}: {i.Value}"));
        lines.Add(failed == 0 ? "self-check: all required items ok" : $"self-check: {failed} required item(s) failed");
        Report(lines, outFile);

        app.Dispose();
        return failed == 0 ? 0 : 1;
    }

    static string YesNo(bool b) => b ? "yes" : "no";

    /// <summary>Child windows that could take mouse input: visible and not empty. With visual hosting WebView2 keeps
    /// only a 0 x 0 helper window here, which no click can reach.</summary>
    static int ChildWindows(IntPtr hwnd)
    {
        var n = 0;
        EnumChildWindows(hwnd, (c, _) => { if (Win32.IsWindowVisible(c) && GetWindowRect(c, out var r) && r.Right > r.Left && r.Bottom > r.Top) n++; Children.Add(Describe(c)); return true; }, IntPtr.Zero);
        return n;
    }

    static readonly List<string> Children = [];

    static string Describe(IntPtr c)
    {
        var sb = new System.Text.StringBuilder(128);
        GetClassName(c, sb, sb.Capacity);
        GetWindowRect(c, out var r);
        return $"{sb} visible={YesNo(Win32.IsWindowVisible(c))} enabled={YesNo(IsWindowEnabled(c))} style=0x{Win32.GetWindowLongPtr(c, -16):X} ex=0x{Win32.GetWindowLongPtr(c, -20):X} size={r.Right - r.Left}x{r.Bottom - r.Top}";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetProp(IntPtr hwnd, string name);

    [DllImport("user32.dll")]
    static extern bool IsWindowEnabled(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out Win32.RECT r);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);

    delegate bool EnumProc(IntPtr hwnd, IntPtr l);

    [DllImport("user32.dll")]
    static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr l);

    /// <summary>To the console the exe was started from (or its redirected output), and to `outFile`.</summary>
    internal static void Report(List<string> lines, string? outFile)
    {
        var text = string.Join(Environment.NewLine, lines) + Environment.NewLine;
        if (outFile is not null)
        {
            try { File.WriteAllText(outFile, text); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { text += $"could not write {outFile}: {e.Message}{Environment.NewLine}"; }
        }
        try
        {
            if (Console.IsOutputRedirected) { Console.Out.Write(text); Console.Out.Flush(); return; }
            if (!Win32.AttachConsole(-1)) return;   // started from Explorer: the file is the report
            using var con = new StreamWriter(new FileStream("CONOUT$", FileMode.Open, FileAccess.Write));
            con.Write(text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
