/// Window levels, from the window server's dragging-window level (500 on macOS).
public enum WindowLevels {
    /// The strip: one below the dragging level, the highest level the window server still routes file drags to.
    public static func strip(draggingWindow: Int) -> Int { draggingWindow - 1 }
    /// The app's own windows (Settings, the AI prompt, Open): just above the strip, so they are never behind it.
    public static func appWindow(draggingWindow: Int) -> Int { strip(draggingWindow: draggingWindow) + 1 }
    /// The strip while the menu bar menu is open: just below the pop-up menu level (101), so the menu opens above it.
    public static func stripWhileMenuOpen(popUpMenu: Int) -> Int { popUpMenu - 1 }
}
