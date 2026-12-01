using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Cueline's own windows: hidden from capture before they show.</summary>
static class WindowChecks
{
    public static void Run()
    {
        Check("a window is excluded from capture on the messages sent just before it shows, not after", () =>
        {
            Expect(CaptureTiming.AboutToShow(CaptureTiming.WM_SHOWWINDOW, 1, 0), "ShowWindow");
            Expect(!CaptureTiming.AboutToShow(CaptureTiming.WM_SHOWWINDOW, 0, 0), "a hide is not a show");
            Expect(CaptureTiming.AboutToShow(CaptureTiming.WM_WINDOWPOSCHANGING, 0, CaptureTiming.SWP_SHOWWINDOW | 0x13),
                   "SetWindowPos with SWP_SHOWWINDOW (menus, drop-downs, tooltips)");
            Expect(!CaptureTiming.AboutToShow(CaptureTiming.WM_WINDOWPOSCHANGING, 0, 0x13), "a move or resize is not a show");
            Expect(!CaptureTiming.AboutToShow(0x0047 /* WM_WINDOWPOSCHANGED */, 0, CaptureTiming.SWP_SHOWWINDOW),
                   "once it has changed, the window is already visible: too late");
        });
    }
}
