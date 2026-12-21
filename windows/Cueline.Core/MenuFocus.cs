namespace Cueline.Core;

/// <summary>
/// The tray menu and focus. Opening the menu from the tray puts Cueline's hidden tray window in front (Windows needs
/// that for the menu to close when you click elsewhere), so after the menu closes focus must go back to the window
/// that was in front before the tray was clicked, like the Mac's menu bar, which never takes focus.
/// </summary>
public static class MenuFocus
{
    /// <summary>Give focus back after the menu closed? Not when the chosen item opens a window (Open, Settings:
    /// they take focus and hand it back when they close), not when focus has already moved on (you clicked another
    /// window to close the menu), and only when there is a window to go back to.</summary>
    /// <param name="itemOpensWindow">The chosen item opens one of Cueline's windows.</param>
    /// <param name="focusInTrayWindow">Focus is still in Cueline's hidden tray window.</param>
    /// <param name="haveFront">The window in front before the menu opened still exists.</param>
    public static bool ShouldReturn(bool itemOpensWindow, bool focusInTrayWindow, bool haveFront) =>
        !itemOpensWindow && focusInTrayWindow && haveFront;
}
