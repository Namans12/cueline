using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Cueline's own windows: hidden from capture before they show, and focus after the tray menu.</summary>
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

        Check("after the tray menu, focus goes back to the window in front, unless the item opened a window", () =>
        {
            Expect(MenuFocus.ShouldReturn(itemOpensWindow: false, focusInTrayWindow: true, haveFront: true), "Pause, a recent, Escape");
            Expect(!MenuFocus.ShouldReturn(itemOpensWindow: true, focusInTrayWindow: true, haveFront: true), "Open and Settings take focus themselves");
            Expect(!MenuFocus.ShouldReturn(itemOpensWindow: false, focusInTrayWindow: false, haveFront: true),
                   "the menu was closed by clicking another window: focus stays there");
            Expect(!MenuFocus.ShouldReturn(itemOpensWindow: false, focusInTrayWindow: true, haveFront: false), "that window has closed");
        });
    }
}
