using System.Runtime.InteropServices;
using Cueline.Core;
using Cueline.Native;
using Cueline.Windows;

namespace Cueline;

/// <summary>The windows check's typing items: the strip over a full-screen window of the check's own (a stand-in for a
/// slideshow), a few seconds on the main screen. The strip takes the keyboard only while the follow-up field is open and
/// gives it back. Keys and clicks are posted to the strip's own windows, never sent to whatever is in front. Takes focus,
/// so `--no-focus` leaves it out.</summary>
static partial class WindowsCheck
{
    static async Task CheckTyping(List<Item> items)
    {
        var before = Win32.GetForegroundWindow();
        var who = new AskStandIn();
        using var s = await TestStrip.Start(p => p with { Ears = () => who, Assistant = () => who });
        if (!await Until(() => s.Restored, 30000)) { items.Add(new("typing: the strip starts", "it did not", false)); return; }
        var screen = Screen.PrimaryScreen!;
        using var slides = new Form { Text = "Cueline typing check", FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Bounds = screen.Bounds, BackColor = Color.DimGray };
        slides.Show();
        Foreground.Take(slides.Handle);
        var w = s.App.Window;
        w.SetFrame(new Rectangle(screen.Bounds.X + 60, screen.Bounds.Y + 60, (int)(Geometry.DefaultWidth * w.DpiScale), (int)(200 * w.DpiScale)));
        await Pump(400);
        IntPtr Front() => Win32.GetForegroundWindow();
        if (Front() != slides.Handle) { items.Add(new("typing", "skipped: Windows did not let the check put its window in front", true, false)); return; }

        async Task Is(string name, Func<bool> ok, Func<Task<string>> value)
        {
            await Until(ok, 3000);
            items.Add(new("typing: " + name, await value(), ok()));
        }
        Task<string> Where() => Task.FromResult(Front() == slides.Handle ? "the slideshow is in front" : Front() == w.Handle ? "the strip is in front" : "another window is in front");
        Task Click(string act) => Page(s, $"(()=>{{const r=document.querySelector('[data-act={act}]').getBoundingClientRect();presenter.clickAt(r.x+r.width/2,r.y+r.height/2)}})()");
        async Task<string> Field(string of) => await Page(s, $"(f=>f?String(f.{of}):'none')(document.getElementById('askin'))");

        s.App.Perform(KeyAction.Ask);
        await Until(() => who.Listening, 3000);
        who.Hear("what does the kettle cost");
        s.App.Perform(KeyAction.Ask);
        await Until(() => who.Answer is not null, 3000);
        who.Answer!(new ClaudeEvent.Text("Five dollars."));
        who.Answer(new ClaudeEvent.Done());
        await Pump(200);
        await Is("an Ask by key and its card leave the slideshow in front", () => Front() == slides.Handle, Where);
        await Click("askType");
        await Is("the Type chip gives the strip the keyboard", () => Front() == w.Handle, Where);
        await Pump(400);
        var active = await Page(s, "document.hasFocus()+' '+(document.activeElement||{}).id");
        items.Add(new("typing: the page's field has the focus", active, active == "\"true askin\""));
        var bar = FindWindow("Shell_TrayWnd", null);
        GetWindowRect(bar, out var r);
        var over = Win32.GetAncestor(WindowFromPoint(new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2)), Win32.GA_ROOT);
        items.Add(new("typing: the slideshow stays full screen, over the taskbar", YesNo(over != bar), over != bar));
        items.Add(new("typing: the strip is still never activated by a click", $"0x{w.ExStyle:X}", (w.ExStyle & Win32.WS_EX_NOACTIVATE) != 0));

        var keys = Keyboard();
        foreach (var c in "And tea?") PostMessage(keys, WM_CHAR, c, 0);
        await Pump(300);
        items.Add(new("typing: keys go into the field", await Field("value"), await Field("value") == "\"And tea?\""));

        // A click inside the field, as the strip's window gets it: near its left end, so the caret moves to the start.
        var box = System.Text.Json.JsonSerializer.Deserialize<string>(await Page(s, "(r=>r.left+' '+(r.top+r.height/2))(document.getElementById('askin').getBoundingClientRect())"))!
            .Split(' ').Select(x => (int)(double.Parse(x, System.Globalization.CultureInfo.InvariantCulture) * w.DpiScale)).ToArray();
        var at = (nint)(((box[1] & 0xFFFF) << 16) | ((box[0] + 6) & 0xFFFF));
        PostMessage(w.Handle, 0x0201, 1, at);
        PostMessage(w.Handle, 0x0202, 0, at);
        await Pump(300);
        var caret = await Field("selectionStart");
        items.Add(new("typing: a click in the field moves the caret there", caret, caret == "\"0\"" && Front() == w.Handle));

        who.Answer = null;
        PostMessage(keys, WM_KEYDOWN, 0x0D, 0x001C0001);
        await Is("Return asks with the typed text and gives the keyboard back", () => who.Answer is not null && who.Prompt.Contains("Asked for: And tea?") && Front() == slides.Handle, Where);
        who.Answer?.Invoke(new ClaudeEvent.Text("Two dollars."));
        who.Answer?.Invoke(new ClaudeEvent.Done());

        s.App.Perform(KeyAction.Type);
        await Until(() => Front() == w.Handle, 3000);
        await Pump(400);
        PostMessage(Keyboard(), WM_KEYDOWN, 0x1B, 0x00010001);
        await Is("Escape closes the field and gives the keyboard back", () => Front() == slides.Handle, Where);
        await Pump(200);
        items.Add(new("typing: and the answer stays up", await Page(s, Card), (await Page(s, Card)).Contains("Two dollars.") && await Field("value") == "\"none\""));

        using var other = new FrontForm();
        other.Show();
        Foreground.Take(slides.Handle);
        s.App.Perform(KeyAction.Type);
        await Until(() => Front() == w.Handle, 3000);
        Foreground.Take(other.Handle);
        await Pump(500);
        items.Add(new("typing: going to another window closes the field and leaves that window in front", YesNo(Front() == other.Handle), Front() == other.Handle && await Field("value") == "\"none\""));

        Foreground.Take(slides.Handle);
        s.App.Perform(KeyAction.Type);
        await Until(() => Front() == w.Handle, 3000);
        s.App.Perform(KeyAction.ShowHide);
        await Is("hiding the strip gives the keyboard back", () => Front() == slides.Handle && !w.IsShown, Where);

        if (before != IntPtr.Zero && Win32.IsWindow(before)) Foreground.Take(before);
    }

    const uint WM_KEYDOWN = 0x0100, WM_CHAR = 0x0102;

    /// <summary>The window that gets the keys now.</summary>
    static IntPtr Keyboard()
    {
        var info = new GUITHREADINFO { Size = Marshal.SizeOf<GUITHREADINFO>() };
        return GetGUIThreadInfo(Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out _), ref info) ? info.Focus : IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO { public int Size, Flags; public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret; public Win32.RECT CaretRect; }

    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    static extern bool PostMessage(IntPtr hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string? title);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out Win32.RECT r);

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point p);
}
