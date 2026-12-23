using Cueline.Core;
using Cueline.Native;
using Cueline.Windows;

namespace Cueline.Strip;

/// <summary>
/// The only time the strip takes the keyboard (StripController+Typing.swift): while the follow-up field is open. The
/// strip becomes the active window and the page gets the keys; when typing ends the window that was active is active
/// again. Clicks never do this: the strip stays WS_EX_NOACTIVATE. When the user goes to another window meanwhile, that
/// one keeps the keyboard and Lost is raised.
/// </summary>
sealed class StripTyping
{
    readonly StripWindow window;
    readonly StripWeb web;
    readonly StripInput input;
    IntPtr before;

    public bool Active { get; private set; }
    public event Action? Lost;

    public StripTyping(StripWindow window, StripWeb web, StripInput input)
    {
        (this.window, this.web, this.input) = (window, web, input);
        window.Deactivated += () =>
        {
            if (!Active) return;
            before = IntPtr.Zero;   // the user chose another window (Windows may still name the strip as the one in front here)
            Lost?.Invoke();
        };
        input.FieldMouse += web.Mouse;
    }

    /// <summary>`front`: the window in front now, which gets the keyboard back. False when Windows does not let the strip
    /// have it.</summary>
    public bool Begin(IntPtr front)
    {
        if (!Active) before = front == window.Handle ? IntPtr.Zero : front;
        if (!Foreground.Take(window.Handle)) return false;
        Active = true;
        web.Focus();
        return true;
    }

    public void End()
    {
        input.Field = null;
        if (!Active) return;
        Active = false;
        if (Win32.GetForegroundWindow() == window.Handle && before != IntPtr.Zero && Win32.IsWindow(before)) Win32.SetForegroundWindow(before);
    }

    /// <summary>Where the page's field is, in page pixels.</summary>
    public void SetBox(RectD r)
    {
        if (!Active) return;
        var s = window.DpiScale;
        input.Field = Rectangle.FromLTRB((int)(r.X * s), (int)(r.Y * s), (int)Math.Ceiling((r.X + r.Width) * s), (int)Math.Ceiling((r.Y + r.Height) * s));
    }
}
