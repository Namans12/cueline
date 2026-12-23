using Cueline.Core;

namespace Cueline.Strip;

/// <summary>
/// Every mouse event on the strip (StripWebView in StripController.swift). The page never sees one: a press
/// released within 3 pixels and 0.6 s is a click, reported as page CSS pixels; moved further it drags the window;
/// the left and right edges resize the width and the grip in the bottom-right corner resizes both, with the top
/// edge fixed (Geometry.Resize, in physical pixels on the window's monitor). Right and middle buttons and the wheel
/// do nothing, so there is no context menu and no zoom.
/// </summary>
sealed class StripInput
{
    const double Edge = 8, Grip = 24, Slop = 3, ClickTime = 0.6;   // DIPs, seconds

    readonly StripWindow window;
    readonly Func<double> textSize;
    enum Zone { Body, Left, Right, Grip }

    Zone pressZone;
    bool pressed, dragging;
    Point pressScreen, pressClient;
    PointF grabDip;   // where the window was grabbed, in DIPs from its top-left corner
    Rectangle pressFrame;
    long pressTicks;

    /// <summary>A click at (x, y) in page CSS pixels.</summary>
    public event Action<double, double>? Click;
    /// <summary>A drag or resize ended: save the frame.</summary>
    public event Action? FrameChanged;
    public bool Busy => pressed;
    /// <summary>The follow-up field's frame in client pixels while it is open: the mouse there belongs to the page.</summary>
    public Rectangle? Field { get; set; }
    /// <summary>A mouse event for the page's field: the button going down (true), up (false) or a move (null).</summary>
    public event Action<bool?, Point>? FieldMouse;
    bool inField;   // a press that began in the field, until it is released

    public StripInput(StripWindow window, Func<double> textSize)
    {
        this.window = window;
        this.textSize = textSize;
        window.MouseDown += Down;
        window.MouseMove += Move;
        window.MouseUp += Up;
        window.MouseCaptureChanged += (_, _) => { if (!window.Capture) { inField = false; if (pressed) End(); } };
    }

    Zone ZoneAt(Point p)
    {
        var s = window.DpiScale;
        var size = window.ClientSize;
        if (p.X >= size.Width - Grip * s && p.Y >= size.Height - Grip * s) return Zone.Grip;
        if (p.X <= Edge * s) return Zone.Left;
        if (p.X >= size.Width - Edge * s) return Zone.Right;
        return Zone.Body;
    }

    void Down(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (Field is { } f && f.Contains(e.Location))
        {
            inField = true;
            window.Capture = true;
            FieldMouse?.Invoke(true, e.Location);
            return;
        }
        pressed = true;
        dragging = false;
        pressZone = ZoneAt(e.Location);
        pressScreen = Cursor.Position;
        pressClient = e.Location;
        grabDip = new PointF((float)(e.X / window.DpiScale), (float)(e.Y / window.DpiScale));
        pressFrame = window.Bounds;
        pressTicks = Environment.TickCount64;
        window.Capture = true;
    }

    void Move(object? sender, MouseEventArgs e)
    {
        if (inField) { FieldMouse?.Invoke(null, e.Location); return; }
        if (!pressed)
        {
            if (Field is { } f && f.Contains(e.Location)) { window.Cursor = Cursors.IBeam; return; }
            window.Cursor = ZoneAt(e.Location) switch
            {
                Zone.Left or Zone.Right => Cursors.SizeWE,
                Zone.Grip => Cursors.SizeNWSE,
                _ => Cursors.Default,
            };
            return;
        }
        var now = Cursor.Position;
        int dx = now.X - pressScreen.X, dy = now.Y - pressScreen.Y;
        if (pressZone != Zone.Body)
        {
            var work = Screen.FromRectangle(pressFrame).WorkingArea;
            var zone = pressZone switch { Zone.Left => ResizeZone.Left, Zone.Right => ResizeZone.Right, _ => ResizeZone.Grip };
            var r = Geometry.Resize(ToRect(pressFrame), zone, dx, dy, ToRect(work), textSize(), window.DpiScale);
            window.SetFrame(FromRect(r));
            return;
        }
        if (!dragging && Math.Sqrt(dx * dx + dy * dy) > Slop * window.DpiScale) dragging = true;
        // Moves only: crossing to a monitor with another DPI resizes the window (WM_DPICHANGED), and the point that
        // was grabbed stays under the mouse at the new scale.
        if (dragging)
        {
            var s = window.DpiScale;
            window.MoveTo(new Point(now.X - (int)Math.Round(grabDip.X * s), now.Y - (int)Math.Round(grabDip.Y * s)));
        }
    }

    void Up(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && inField)
        {
            inField = window.Capture = false;
            FieldMouse?.Invoke(false, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left || !pressed) return;
        var quick = (Environment.TickCount64 - pressTicks) / 1000.0 <= ClickTime;
        var click = pressZone == Zone.Body && !dragging && quick;
        End();
        if (click)
        {
            var s = window.DpiScale;
            Click?.Invoke(pressClient.X / s, pressClient.Y / s);
        }
    }

    void End()
    {
        if (!pressed) return;
        var moved = dragging || pressZone != Zone.Body;
        pressed = false;
        dragging = false;
        window.Capture = false;
        if (moved) FrameChanged?.Invoke();
    }

    static RectD ToRect(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);
    static Rectangle FromRect(RectD r) =>
        new((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));
}
