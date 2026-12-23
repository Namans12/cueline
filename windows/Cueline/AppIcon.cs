namespace Cueline;

/// <summary>The app icon (16 to 256 px, made from assets/icon-512.png at build time by make-icon.ps1), embedded in
/// the exe both as its Win32 icon and as a resource for the tray.</summary>
static class AppIcon
{
    /// <summary>The icon at the size closest to `size` (the tray asks for its small icon size).</summary>
    public static Icon Load(Size size)
    {
        using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("Cueline.ico")
            ?? throw new InvalidOperationException("The app icon is missing from the build.");
        return new Icon(s, size);
    }

    /// <summary>The same with Keep listening's dot (`live`) in the top right corner, hollow while nothing is heard.</summary>
    public static Icon Load(Size size, bool live, bool hearing)
    {
        var plain = Load(size);
        if (!live) return plain;
        using var picture = plain.ToBitmap();
        plain.Dispose();
        using (var g = Graphics.FromImage(picture))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var d = picture.Width * 0.5f;
            var at = new RectangleF(picture.Width - d - 0.5f, 0.5f, d, d);
            using var ring = new SolidBrush(Color.White);
            using var dot = new SolidBrush(hearing ? Color.FromArgb(224, 60, 40) : Color.FromArgb(40, 44, 52));
            g.FillEllipse(ring, at);
            var edge = d * 0.2f;
            g.FillEllipse(dot, RectangleF.Inflate(at, -edge, -edge));
        }
        var handle = picture.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);   // it does not own the handle
            return (Icon)borrowed.Clone();
        }
        finally { DestroyIcon(handle); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);
}
