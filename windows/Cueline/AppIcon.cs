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
}
