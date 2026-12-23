using Cueline.Core;
using Cueline.Windows;

namespace Cueline;

/// <summary>
/// The tray icon and its menu (StatusMenu.swift). The menu is rebuilt each time it opens, from the app's state,
/// so it always reads like the strip's pill. Left or right click opens it. While it is open the strip stops
/// re-asserting topmost (MenuOpen), so the menu never opens behind the strip. When it closes, focus goes back to
/// the window that was in front before the tray was clicked, unless the chosen item opens a window (MenuFocus).
/// </summary>
sealed class TrayMenu : IDisposable
{
    readonly PresenterApp app;
    readonly NotifyIcon icon = new();
    readonly ContextMenuStrip menu = new() { ShowImageMargin = false, ShowCheckMargin = true };
    DateTime copiedUntil = DateTime.MinValue;   // the item reads "Copied" if the menu is reopened within 3 s
    bool opensWindow;   // the chosen item opens a window (Open, Settings), which takes focus itself

    /// <summary>True as the menu opens, false once it has closed.</summary>
    public event Action<bool>? MenuOpen;

    public TrayMenu(PresenterApp app)
    {
        this.app = app;
        icon.Text = "Cueline";
        icon.Icon = AppIcon.Load(SystemInformation.SmallIconSize);
        icon.ContextMenuStrip = menu;
        menu.Items.Add("Cueline");   // ContextMenuStrip shows nothing on the first open if it starts empty
        menu.Opening += (_, _) =>
        {
            opensWindow = false;
            app.MenuOpening();
            Build();
            MenuOpen?.Invoke(true);
        };
        menu.Closed += (_, _) =>
        {
            MenuOpen?.Invoke(false);
            // After the chosen item's click (posted, so the order of Closed and Click does not matter).
            Later(() => app.MenuClosed(opensWindow));
        };
        menu.Opened += (_, _) => Raise(menu);
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowMenu(); };
    }

    public void Show() => icon.Visible = true;

    /// <summary>Keep listening's dot on the icon, hollow while nothing is heard, and the tip that says so.</summary>
    public void ShowLive(bool on, bool hearing)
    {
        icon.Text = !on ? "Cueline" : hearing ? "Cueline is listening to the call" : "Keep listening is on, but not hearing the call now";
        var old = icon.Icon;
        icon.Icon = AppIcon.Load(SystemInformation.SmallIconSize, on, hearing);
        old?.Dispose();
    }

    internal NotifyIcon Icon => icon;

    /// <summary>The menu as it would open now, one line per item (submenus indented), for the self-check.</summary>
    public IEnumerable<string> Describe()
    {
        Build();
        foreach (ToolStripItem it in menu.Items)
        {
            if (it is ToolStripSeparator) { yield return "-"; continue; }
            var mi = (ToolStripMenuItem)it;
            yield return Line(mi, "");
            foreach (ToolStripItem sub in mi.DropDownItems) if (sub is ToolStripMenuItem s) yield return Line(s, "  ");
        }
    }

    static string Line(ToolStripMenuItem it, string indent) =>
        indent + it.Text + (string.IsNullOrEmpty(it.ShortcutKeyDisplayString) ? "" : "  [" + it.ShortcutKeyDisplayString + "]") +
        (it.Checked ? " (checked)" : "") + (it.Enabled ? "" : " (disabled)");

    /// <summary>For the windows check: open the menu as a tray click does, and the menu itself.</summary>
    internal void OpenAsFromTray() => ShowMenu();
    internal ContextMenuStrip Menu => menu;

    /// <summary>Left click opens the same menu as right click (NotifyIcon's own way, which brings it to the front).</summary>
    void ShowMenu() =>
        typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.Invoke(icon, null);

    void Build()
    {
        Clear(menu.Items);
        var s = app.Settings;
        var st = app.State;
        Add("Open Script...", app.OpenScript, opens: true);
        Add("Paste Script", app.PasteScript);

        var recent = Sub("Recent Scripts");
        if (s.Recents.Count == 0) recent.DropDownItems.Add(new ToolStripMenuItem("No recent scripts") { Enabled = false });
        foreach (var r in s.Recents)
        {
            var script = r;
            recent.DropDownItems.Add(new ToolStripMenuItem(Escape(r.Name), null, (_, _) => app.OpenRecent(script)));
        }
        menu.Items.Add(recent);
        Add(DateTime.Now < copiedUntil ? "Copied" : "Copy AI Prompt", () =>
        {
            app.CopyPrompt();
            copiedUntil = DateTime.Now.AddSeconds(3);
        });
        menu.Items.Add(new ToolStripSeparator());

        var mode = Sub("Mode");
        for (var i = 0; i < PanelState.Modes.Count; i++)
        {
            var voice = i == 1;
            mode.DropDownItems.Add(new ToolStripMenuItem(PanelState.Modes[i], null, (_, _) => app.SetMode(voice)) { Checked = st.ModeIndex == i });
        }
        menu.Items.Add(mode);

        var hears = Sub("Ask Hears");
        foreach (var (title, h) in new[] { ("Caller only", Hearing.Caller), ("Caller and me", Hearing.CallerAndMe) })
            hears.DropDownItems.Add(new ToolStripMenuItem(title, null, (_, _) => app.SetHearing(h)) { Checked = s.AskHearing == h });
        menu.Items.Add(hears);
        Add(app.Ask.Recapping ? "Writing Recap..." : "End Call and Write Recap", app.Ask.EndCall);
        menu.Items[^1].Enabled = app.Ask.CanEndCall;

        // Voice mode moves with the voice, so pace does not apply there.
        menu.Items.Add(new ToolStripMenuItem(st.PaceTitle) { Enabled = false });
        Keyed("Slower", KeyAction.Slower, s).Enabled = st.PaceEnabled;
        Keyed("Faster", KeyAction.Faster, s).Enabled = st.PaceEnabled;
        Keyed(st.PauseTitle, KeyAction.Toggle, s).Enabled = st.StripUsable;
        menu.Items.Add(new ToolStripSeparator());

        Keyed(st.StripTitle, KeyAction.ShowHide, s).Enabled = st.StripUsable;
        if (app.CaptureProblem is not null) menu.Items.Add(new ToolStripMenuItem(CaptureGuard.MenuNote) { Enabled = false });
        Add("Settings...", app.OpenSettings, opens: true);
        menu.Items.Add(new ToolStripSeparator());
        Add("Quit Cueline", app.Quit);
    }

    /// <summary>The action runs once the menu has closed, so a dialog it opens is not tangled with the menu.</summary>
    /// <summary>Menus are topmost windows like the strip; the one opening last goes above it, so the strip never
    /// covers the menu (on the Mac the strip drops below the menu instead).</summary>
    static void Raise(ToolStripDropDown d) =>
        Native.Win32.SetWindowPos(d.Handle, Native.Win32.HWND_TOPMOST, 0, 0, 0, 0,
            Native.Win32.SWP_NOMOVE | Native.Win32.SWP_NOSIZE | Native.Win32.SWP_NOACTIVATE);

    static ToolStripMenuItem Sub(string title)
    {
        var it = new ToolStripMenuItem(title);
        it.DropDown.Opened += (_, _) => Raise(it.DropDown);
        return it;
    }

    void Add(string title, Action action, bool opens = false) =>
        menu.Items.Add(new ToolStripMenuItem(title, null, (_, _) =>
        {
            opensWindow = opens;
            Later(action);
        }));

    static void Later(Action action) => (SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext()).Post(_ => action(), null);

    ToolStripMenuItem Keyed(string title, KeyAction a, PresenterSettings s)
    {
        var it = new ToolStripMenuItem(title, null, (_, _) => app.Perform(a)) { ShortcutKeyDisplayString = s.Combo(a).Display };
        menu.Items.Add(it);
        return it;
    }

    /// <summary>Empties a menu and disposes what was in it: Clear alone keeps every old item and its submenu's
    /// window alive, and the menu is rebuilt on every open.</summary>
    internal static void Clear(ToolStripItemCollection items)
    {
        var old = items.Cast<ToolStripItem>().ToList();
        items.Clear();
        foreach (var it in old) it.Dispose();   // a menu item disposes its submenu and the submenu's items
    }

    /// <summary>A file name shown as is: "&amp;" would otherwise mark a mnemonic.</summary>
    static string Escape(string name) => name.Replace("&", "&&");

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
    }
}
