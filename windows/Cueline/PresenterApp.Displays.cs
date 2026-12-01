using Cueline.Core;
using Cueline.Native;
using Microsoft.Win32;

namespace Cueline;

/// <summary>Monitors that change while Cueline runs: the strip's frame is checked at start (InitialFrame), and again
/// after every display change, so unplugging the monitor that holds the strip brings it back onto a screen.</summary>
public sealed partial class PresenterApp
{
    /// <summary>Display changes come in bursts (each monitor, then the layout): act once they have settled.</summary>
    readonly System.Windows.Forms.Timer displaysSettle = new() { Interval = 500 };

    void WatchDisplays()
    {
        displaysSettle.Tick += (_, _) =>
        {
            displaysSettle.Stop();
            KeepOnScreen();
        };
        SystemEvents.DisplaySettingsChanged += DisplaysChanged;   // on the UI thread, after Screen has the new monitors
    }

    void DisplaysChanged(object? sender, EventArgs e)
    {
        displaysSettle.Stop();
        displaysSettle.Start();
    }

    /// <summary>If the strip's top edge is on no screen any more, it moves to the primary screen with the same size
    /// in DIPs (Geometry.Rescue), and the frame is saved.</summary>
    internal void KeepOnScreen()
    {
        if (!window.IsHandleCreated) return;
        var areas = Screen.AllScreens.Select(s => ToRect(s.WorkingArea)).ToList();
        var primary = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var to = Geometry.Rescue(ToRect(window.Bounds), window.DpiScale, areas, ToRect(primary.WorkingArea),
            Win32.ScaleAt(primary.Bounds), settings.TextSize);
        if (to is not { } r) return;
        Log.Write("the strip was on no screen after a display change; moved to the primary screen");
        window.SetFrame(FromRect(r));
        SaveFrame();
    }

    void StopWatchingDisplays()
    {
        SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
        displaysSettle.Dispose();
    }
}
