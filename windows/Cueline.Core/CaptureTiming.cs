namespace Cueline.Core;

/// <summary>
/// When a window must be excluded from capture: on the messages Windows sends just before a window becomes
/// visible, so it is never on screen, even for one frame, while it could be captured. WM_SHOWWINDOW (shown, not
/// hidden) comes first for ShowWindow; WM_WINDOWPOSCHANGING with SWP_SHOWWINDOW comes for every way of showing a
/// window (ShowWindow, SetWindowPos, menus, drop-downs, tooltips, dialogs).
/// </summary>
public static class CaptureTiming
{
    public const uint WM_SHOWWINDOW = 0x0018, WM_WINDOWPOSCHANGING = 0x0046;
    public const uint SWP_SHOWWINDOW = 0x0040;

    /// <summary>`swpFlags` is WINDOWPOS.flags, read only for WM_WINDOWPOSCHANGING.</summary>
    public static bool AboutToShow(uint message, long wParam, uint swpFlags) => message switch
    {
        WM_SHOWWINDOW => wParam != 0,
        WM_WINDOWPOSCHANGING => (swpFlags & SWP_SHOWWINDOW) != 0,
        _ => false,
    };
}
