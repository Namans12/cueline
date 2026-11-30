import Foundation
import PresenterCore

/// Checks for the app's own windows (above the strip) and the Settings control panel's pure parts.
func panelChecks() {
    check("the strip sits just below the drag level and app windows sit above the strip") {
        let dragging = 500
        precondition(WindowLevels.strip(draggingWindow: dragging) == 499)
        precondition(WindowLevels.appWindow(draggingWindow: dragging) == 500)
        precondition(WindowLevels.appWindow(draggingWindow: dragging) > WindowLevels.strip(draggingWindow: dragging))
    }
}
