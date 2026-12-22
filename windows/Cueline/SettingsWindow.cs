using System.Runtime.InteropServices;
using Cueline.Core;
using Cueline.Native;
using Cueline.Windows;

namespace Cueline;

/// <summary>
/// The Settings window, titled "Cueline" (SettingsWindow.swift): the control panel. Everything the tray menu offers
/// is here too, on two pages: Strip (Script, Playback, Speech, Look and Keys) and Ask (Ask and Plugin), built in
/// SettingsSections.cs, SettingsKeys.cs, SettingsAsk.cs and SettingsPlugin.cs. It reads and changes everything through PresenterApp and follows it
/// through Changed, so it stays in step with the strip, the keys, the tray and the pill.
/// A normal window that takes focus (the key recorder needs it), hidden from screen capture, never in the taskbar.
/// While Cueline is in front it sits above the strip; when another app comes to the front it drops below that app
/// (the Mac's AppWindows levels). Closing it hides it, and focus goes back to the app that was in front.
/// </summary>
sealed partial class SettingsWindow : Form, ISettingsWindow
{
    readonly PresenterApp app;
    /// <summary>Two pages of two columns each, so the window fits a laptop screen at 250%: Strip (Script, Playback
    /// and Speech, then Look and Keys) and Ask (Ask, then Plugin). Rows go into `grid`, the column being built.</summary>
    readonly TableLayoutPanel stripPage = Page(), askPage = Page();
    readonly RadioButton stripTab = Tab("Strip"), askTab = Tab("Ask");
    TableLayoutPanel grid = Column();
    readonly ToolTip tips = new();
    bool placed;
    /// <summary>True while controls are set from the app's state, so their change events do nothing.</summary>
    bool syncing;

    public SettingsWindow(PresenterApp app)
    {
        this.app = app;
        SuspendLayout();   // first, as the designer does, so the scaling below covers every control
        // Sizes below are in 96 DPI pixels (the designer's way: Segoe UI 9 pt is 7 x 15 there); WinForms scales them
        // to the monitor's DPI, also when it changes.
        AutoScaleDimensions = new SizeF(7f, 15f);
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 9f);
        Text = "Cueline";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = SystemColors.Window;
        Icon = AppIcon.Load(SystemInformation.SmallIconSize);

        BuildScript();
        BuildPlayback();
        BuildSpeech();
        NextColumn(stripPage, 0);
        BuildLook();
        BuildKeys();
        NextColumn(stripPage, 1);
        BuildAsk();
        NextColumn(askPage, 0);
        BuildPlugin();
        NextColumn(askPage, 1);
        var tabs = Line(stripTab, askTab);
        tabs.Margin = new Padding(14, 12, 0, 0);
        stripTab.Checked = true;
        askPage.Visible = false;
        BoldTab();
        stripTab.CheckedChanged += (_, _) => ShowPage(askTab.Checked);
        var all = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Location = Point.Empty };
        all.Controls.AddRange([tabs, stripPage, askPage]);
        Controls.Add(all);
        ResumeLayout(false);
        PerformLayout();

        SyncState();
        app.Changed += OnChanged;
        Activated += (_, _) => Raise();
        Deactivate += (_, _) => { StopRecording(); BeginInvoke(DropBelowFront); };
    }

    // ---- layout ----

    static TableLayoutPanel Page() => new()
    {
        ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(14, 0, 18, 16), Margin = Padding.Empty,
    };

    /// <summary>The two at the top work as one choice: click, or the arrow keys.</summary>
    static RadioButton Tab(string title) => new()
    {
        Text = title, Appearance = Appearance.Button, AutoSize = true, MinimumSize = new Size(90, 0), Margin = new Padding(0, 0, 6, 0),
        TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(8, 2, 8, 2), AccessibleRole = AccessibleRole.PageTab, UseMnemonic = false,
    };

    void BoldTab()
    {
        foreach (var t in new[] { stripTab, askTab }) t.Font = new Font(Font, t.Checked ? FontStyle.Bold : FontStyle.Regular);
    }

    /// <summary>Puts the finished column on its page and starts a new one.</summary>
    void NextColumn(TableLayoutPanel on, int at)
    {
        if (at > 0) grid.Margin = new Padding(24, 3, 3, 3);
        on.Controls.Add(grid, at, 0);
        grid = Column();
    }

    /// <summary>The pages differ in size, so the window is kept on its screen.</summary>
    internal void ShowPage(bool ask)
    {
        StopRecording();
        SuspendLayout();
        stripPage.Visible = !ask;
        askPage.Visible = ask;
        askTab.Checked = ask;
        BoldTab();
        ResumeLayout();
        if (!placed) return;
        var area = Screen.FromControl(this).WorkingArea;
        Location = new Point(Math.Max(area.Left, Math.Min(Left, area.Right - Width)), Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
    }

    static TableLayoutPanel Column() => new()
    {
        ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Top | AnchorStyles.Left,
    };

    Label Caption(string t) => new()
    {
        Text = t, AutoSize = true, Anchor = AnchorStyles.Right, TextAlign = ContentAlignment.MiddleRight,
        Margin = new Padding(3, 6, 10, 6), UseMnemonic = false,
    };

    void Row(string title, Control view, Control? extra = null)
    {
        var r = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(Caption(title), 0, r);
        view.Anchor = AnchorStyles.Left;
        grid.Controls.Add(view, 1, r);
        if (extra is null) return;
        extra.Anchor = AnchorStyles.Left;
        grid.Controls.Add(extra, 2, r);
    }

    /// <summary>A section heading across the whole width, with room above it.</summary>
    void Section(string title)
    {
        var h = new Label
        {
            Text = title, AutoSize = true, Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold),
            Margin = new Padding(0, grid.RowCount == 0 ? 8 : 18, 0, 4),
        };
        var r = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(h, 0, r);
        grid.SetColumnSpan(h, 3);
    }

    /// <summary>A line of plain grey text under the controls, across the last two columns.</summary>
    void Note(string text)
    {
        var l = new Label
        {
            Text = text, AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(340, 0),
            Margin = new Padding(3, 2, 3, 4), UseMnemonic = false,
        };
        var r = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(l, 1, r);
        grid.SetColumnSpan(l, 2);
    }

    static Button MakeButton(string title, Action click, int minWidth = 0)
    {
        var b = new Button
        {
            Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, UseMnemonic = false,
            MinimumSize = new Size(minWidth, 0), Padding = new Padding(8, 2, 8, 2),
        };
        b.Click += (_, _) => click();
        return b;
    }

    static FlowLayoutPanel Line(params Control[] items)
    {
        var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        f.Controls.AddRange(items);
        return f;
    }

    // ---- in step with the strip ----

    void OnChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(SyncState); return; }
        SyncState();
    }

    /// <summary>Shows the current script, recents, mode, pace, pause state, strip state and look. Runs whenever any of
    /// them changes (the tray, a global key, the strip's pill, a script load).</summary>
    void SyncState()
    {
        var st = app.State;
        syncing = true;
        try { SyncScript(st); SyncPlayback(st); SyncLook(); SyncAsk(); }
        finally { syncing = false; }
    }

    // ---- showing, closing, focus ----

    /// <summary>The snapshot shows the window off-screen without activating it.</summary>
    internal bool Quiet { get; init; }
    protected override bool ShowWithoutActivation => Quiet;

    public bool IsOpen => Visible;

    void ISettingsWindow.Show()
    {
        SyncState();
        if (!placed || !Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(Bounds)))
        {
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(area.X + (area.Width - Width) / 2, area.Y + Math.Max(0, (area.Height - Height) / 3));
            placed = true;
        }
        LookForClaude();
        LookForPlugin();
        Show();
        Raise();
        Activate();
        if (Win32.GetForegroundWindow() != Handle) ForceForeground();
    }

    /// <summary>Open Script from Settings: hide without handing focus back.</summary>
    void ISettingsWindow.Close()
    {
        StopRecording();
        Hide();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        CaptureGuard.Exclude(Handle);   // before it is ever shown; CaptureGuard also catches it as it shows
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Only quitting or Windows shutting down really closes it; any other close (the X, Alt+F4, a WM_CLOSE) hides.
        if (e.CloseReason is CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown) { base.OnFormClosing(e); return; }
        e.Cancel = true;   // kept for next time, in step all along
        StopRecording();
        app.SettingsClosed();   // focus back to the app that was in front, while this window still has it
        Hide();
    }

    /// <summary>Above the strip (the top of the topmost band).</summary>
    void Raise() => Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);

    /// <summary>Another app came to the front: leave the topmost band and go just below it, never above it.</summary>
    void DropBelowFront()
    {
        if (IsDisposed || !Visible || Win32.GetForegroundWindow() == Handle) return;
        var front = Win32.GetForegroundWindow();
        var frontTopmost = front != IntPtr.Zero && (Win32.GetWindowLongPtr(front, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_TOPMOST) != 0;
        var after = front == IntPtr.Zero || frontTopmost || Win32.IsOurs(front) ? HWND_NOTOPMOST : front;
        Win32.SetWindowPos(Handle, after, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    /// <summary>When Windows refuses to bring the window forward (another app holds the foreground), join that
    /// app's input queue for a moment, which Windows accepts.</summary>
    void ForceForeground()
    {
        var front = Win32.GetForegroundWindow();
        var theirs = Win32.GetWindowThreadProcessId(front, out _);
        var mine = GetCurrentThreadId();
        if (front == IntPtr.Zero || theirs == mine) { Win32.SetForegroundWindow(Handle); return; }
        AttachThreadInput(mine, theirs, true);
        Win32.SetForegroundWindow(Handle);
        AttachThreadInput(mine, theirs, false);
    }

    static readonly IntPtr HWND_NOTOPMOST = new(-2);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint from, uint to, bool attach);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            app.Changed -= OnChanged;
            tips.Dispose();
            recentMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
