using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Cueline.Core;
using Cueline.Native;
using Cueline.Windows;

namespace Cueline.Ask;

/// <summary>One picture of the screen under the pointer (else the main one) for an Ask about the screen, as a JPEG cut to
/// size (ScreenCapture.swift). Cueline's own windows are never in it: Windows leaves them out of every capture
/// (CaptureGuard), and there is no picture at all when one that shows is not left out.</summary>
static class ScreenCapture
{
    /// <summary>Call on the UI thread. Null when no picture could be taken, or after 8 s.</summary>
    public static async Task<ScreenShot?> Take()
    {
        var at = Cursor.Position;
        var screen = Screen.AllScreens.FirstOrDefault(s => s.Bounds.Contains(at)) ?? Screen.PrimaryScreen;
        if (screen is null || !OwnWindowsHidden()) { Log.Write("screen: no picture was taken"); return null; }
        var work = Task.Run(() => Grab(screen.Bounds));
        return await Task.WhenAny(work, Task.Delay(8000)) == work ? await work : null;
    }

    /// <summary>Every visible window of this process is excluded from capture.</summary>
    internal static bool OwnWindowsHidden()
    {
        var hidden = true;
        EnumWindows((hwnd, _) =>
        {
            if (Win32.IsOurs(hwnd) && Win32.IsWindowVisible(hwnd) && CaptureGuard.Read(hwnd) != Win32.WDA_EXCLUDEFROMCAPTURE) hidden = false;
            return true;
        }, 0);
        return hidden;
    }

    static ScreenShot? Grab(Rectangle bounds)
    {
        try
        {
            using var whole = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(whole)) g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            return Encode(whole);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ExternalException or ArgumentException)
        {
            Log.Write("screen: the picture failed: " + e.GetType().Name);   // a locked screen, or an administrator's prompt
            return null;
        }
    }

    /// <summary>Over 3 MB, once more smaller.</summary>
    internal static ScreenShot? Encode(Bitmap whole)
    {
        foreach (var (longest, quality) in new[] { (ScreenAsk.MaxLong, ScreenAsk.Quality), (ScreenAsk.RetryLong, ScreenAsk.RetryQuality) })
        {
            if (ScreenAsk.Fit(whole.Width, whole.Height, longest) is not { } size) return null;
            using var small = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(whole, new Rectangle(Point.Empty, small.Size));
            }
            using var how = new EncoderParameters(1);
            how.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
            using var ms = new MemoryStream();
            small.Save(ms, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), how);
            if (ms.Length <= ScreenAsk.MaxBytes) return new(ms.ToArray(), size.Width, size.Height);
        }
        return null;
    }

    delegate bool EnumProc(IntPtr hwnd, nint state);

    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumProc proc, nint state);
}

/// <summary>The picture's file, for Codex only: Claude Code reads the picture from its input. In the ask folder, which only
/// this user can read, and deleted when the run ends. Any left by a run that was killed goes when Cueline starts or quits.</summary>
static class ScreenFile
{
    public static string Write(ScreenShot shot, string folder)
    {
        var path = Path.Combine(folder, $"screen-{Guid.NewGuid():N}.jpg");
        using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        f.Write(shot.Jpeg);
        return path;
    }

    public static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Sweep(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var f in Directory.GetFiles(folder, "screen-*.jpg")) Delete(f);
    }
}
