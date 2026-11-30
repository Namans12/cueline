/// Window levels, from the window server's dragging-window level (500 on macOS).
public enum WindowLevels {
    /// The strip: one below the dragging level, the highest level the window server still routes file drags to.
    public static func strip(draggingWindow: Int) -> Int { draggingWindow - 1 }
    /// The app's own windows (Settings, the AI prompt, Open): just above the strip, so they are never behind it.
    public static func appWindow(draggingWindow: Int) -> Int { strip(draggingWindow: draggingWindow) + 1 }
}
