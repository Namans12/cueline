import Foundation
import CoreGraphics

public enum Geometry {
    public static func height(visible: Int, textSize: Double) -> Double {
        Double(visible) * textSize * 1.28 + Double(visible) * textSize * 0.6 + 44
    }

    /// Frame in AppKit screen coordinates (origin bottom-left).
    public static func defaultFrame(in visible: CGRect, width: Double = 760, height: Double) -> CGRect {
        let w = min(width, Double(visible.width) - 32)
        let x = Double(visible.midX) - w / 2
        let y = Double(visible.maxY) - 8 - height
        return CGRect(x: x, y: y, width: w, height: height)
    }
}
