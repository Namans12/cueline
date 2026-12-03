using System.Runtime.InteropServices;
using System.Text;
using Cueline.Native;
using Cueline.Windows;

namespace Cueline;

/// <summary>The windows check's capture items: every kind of top-level window Cueline opens is already excluded
/// from capture at the moment it first becomes visible, not some time after.</summary>
static partial class WindowsCheck
{
    /// <summary>
    /// Records each top-level window of this thread at the moment it first becomes visible: WM_WINDOWPOSCHANGED with
    /// SWP_SHOWWINDOW, which Windows sends right after showing it and before anything else runs on this thread, so
    /// the WinEvent backstop (queued, out of context) cannot have acted yet. Windows of other threads of this
    /// process are listed from EVENT_OBJECT_SHOW, read when that event arrives.
    /// </summary>
    sealed class ShowProbe : IDisposable
    {
        public readonly List<(string Class, uint Affinity, bool Visible)> Shown = [];
        public readonly List<(string Class, uint Affinity)> OtherThreads = [];
        readonly HashSet<IntPtr> seen = [];
        readonly Win32.HookProc proc;
        readonly Win32.WinEventProc eventProc;
        readonly IntPtr hook, eventHook;
        readonly uint thread = Win32.GetCurrentThreadId();

        public ShowProbe()
        {
            proc = OnMessage;
            hook = Win32.SetWindowsHookEx(Win32.WH_CALLWNDPROC, proc, IntPtr.Zero, thread);
            eventProc = (_, _, hwnd, idObject, _, _, _) =>
            {
                if (idObject != Win32.OBJID_WINDOW || Win32.GetAncestor(hwnd, Win32.GA_ROOT) != hwnd) return;
                if (Win32.GetWindowThreadProcessId(hwnd, out _) == thread || !seen.Add(hwnd)) return;
                OtherThreads.Add((ClassOf(hwnd), CaptureGuard.Read(hwnd)));
            };
            eventHook = Win32.SetWinEventHook(Win32.EVENT_OBJECT_SHOW, Win32.EVENT_OBJECT_SHOW, IntPtr.Zero, eventProc,
                (uint)Environment.ProcessId, 0, Win32.WINEVENT_OUTOFCONTEXT);
        }

        IntPtr OnMessage(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var m = Marshal.PtrToStructure<Win32.CWPSTRUCT>(l);
                if (m.message == Win32.WM_WINDOWPOSCHANGED &&
                    (Marshal.PtrToStructure<Win32.WINDOWPOS>(m.lParam).flags & Win32.SWP_SHOWWINDOW) != 0 &&
                    Win32.GetAncestor(m.hwnd, Win32.GA_ROOT) == m.hwnd && seen.Add(m.hwnd))
                    Shown.Add((ClassOf(m.hwnd), CaptureGuard.Read(m.hwnd), Win32.IsWindowVisible(m.hwnd)));
            }
            return Win32.CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        public void Dispose()
        {
            Win32.UnhookWindowsHookEx(hook);
            Win32.UnhookWinEvent(eventHook);
        }
    }

    static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        GetClassName(hwnd, sb, sb.Capacity);
        var s = sb.ToString();
        return s.StartsWith("WindowsForms10.", StringComparison.Ordinal) ? "WindowsForms10." + s.Split('.')[1] : s;
    }

    /// <summary>A form that shows without taking focus, off every screen, to host the controls under test.</summary>
    sealed class QuietHost : Form
    {
        public QuietHost()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(-32000, -32000, 300, 120);
        }
        protected override bool ShowWithoutActivation => true;
    }

    static async Task CheckCapture(List<Item> items)
    {
        using var probe = new ShowProbe();
        using var host = new QuietHost();
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(10, 10), Width = 200 };
        combo.Items.AddRange(["English (United States)", "English (United Kingdom)"]);
        host.Controls.Add(combo);

        var kinds = new List<(string Kind, int From, int To)>();
        async Task Kind(string kind, Func<Task> open)
        {
            var from = probe.Shown.Count;
            await open();
            await Pump(250);
            kinds.Add((kind, from, probe.Shown.Count));
        }

        await Kind("form (Settings)", () => { host.Show(); return Task.CompletedTask; });

        await Kind("menu and submenu (tray, Recent)", async () =>
        {
            using var menu = new ContextMenuStrip();
            var sub = new ToolStripMenuItem("Recent Scripts");
            sub.DropDownItems.Add("talk.md");
            menu.Items.Add(sub);
            menu.Items.Add("Settings...");
            menu.Show(Screen.PrimaryScreen!.WorkingArea.Location);
            await Pump(150);
            sub.ShowDropDown();
            await Pump(150);
            menu.Close();
        });
        await Kind("drop-down list (Speech language)", async () =>
        {
            combo.DroppedDown = true;
            await Pump(150);
            combo.DroppedDown = false;
        });
        await Kind("tooltip", async () =>
        {
            using var tip = new ToolTip();
            tip.Show("Slower", host, 10, 40, 1000);
            await Pump(250);
            tip.Hide(host);
        });
        await Kind("native menu (#32768)", () =>
        {
            var m = CreatePopupMenu();
            AppendMenu(m, 0, 1, "Close");
            AfterAWhile(() => EndMenu());
            TrackPopupMenuEx(m, 0x0100 /* TPM_RETURNCMD */, Screen.PrimaryScreen!.WorkingArea.X, Screen.PrimaryScreen.WorkingArea.Y, host.Handle, IntPtr.Zero);
            DestroyMenu(m);
            return Task.CompletedTask;
        });
        await Kind("alert (TaskDialog)", () =>
        {
            var page = new TaskDialogPage { Caption = "Cueline", Heading = "Windows check", Text = "Closes by itself.", Buttons = { TaskDialogButton.OK } };
            AfterAWhile(() => page.Buttons[0].PerformClick());
            using var owner = new TopOwner();
            TaskDialog.ShowDialog(owner, page);
            return Task.CompletedTask;
        });
        await Kind("Open dialog", () =>
        {
            AfterAWhile(CloseOurDialogs);
            using var owner = new TopOwner();
            using var d = new OpenFileDialog { Title = "Open Script", InitialDirectory = AppContext.BaseDirectory };
            d.ShowDialog(owner);
            return Task.CompletedTask;
        });

        foreach (var (kind, from, to) in kinds)
        {
            var shown = probe.Shown.Skip(from).Take(to - from).ToList();
            var all = shown.Count > 0 && shown.All(s => s.Affinity == Win32.WDA_EXCLUDEFROMCAPTURE && s.Visible);
            var list = string.Join(", ", shown.Select(s => $"{s.Class} 0x{s.Affinity:X}"));
            items.Add(new($"excluded at first show: {kind}", shown.Count == 0 ? "no window seen" : list, all));
        }
        var others = string.Join(", ", probe.OtherThreads.Select(o => $"{o.Class} 0x{o.Affinity:X}"));
        items.Add(new("windows shown by other threads", probe.OtherThreads.Count == 0 ? "none" : others, true, false));
    }

    /// <summary>Runs `a` once, about 0.6 s from now, from a timer (which modal dialogs and menus keep running).</summary>
    static void AfterAWhile(Action a)
    {
        var t = new System.Windows.Forms.Timer { Interval = 600 };
        t.Tick += (_, _) => { t.Dispose(); a(); };
        t.Start();
    }

    /// <summary>Closes the dialogs (#32770) this thread has open: the Open dialog.</summary>
    static void CloseOurDialogs() =>
        EnumThreadWindows(Win32.GetCurrentThreadId(), (h, _) =>
        {
            if (Win32.IsWindowVisible(h) && ClassOf(h) == "#32770") PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);

    delegate bool EnumProc(IntPtr hwnd, IntPtr l);

    [DllImport("user32.dll")]
    static extern bool EnumThreadWindows(uint thread, EnumProc proc, IntPtr l);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    [DllImport("user32.dll")]
    static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool AppendMenu(IntPtr menu, uint flags, nint id, string text);

    [DllImport("user32.dll")]
    static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);

    [DllImport("user32.dll")]
    static extern bool EndMenu();

    [DllImport("user32.dll")]
    static extern bool DestroyMenu(IntPtr menu);
}
