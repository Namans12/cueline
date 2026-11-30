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

    /// A stored frame is used only if it has 4 finite values with positive size and still touches a screen.
    public static func validFrame(_ stored: [Double]?, screens: [CGRect]) -> CGRect? {
        guard let a = stored, a.count == 4, a.allSatisfy({ $0.isFinite }), a[2] > 0, a[3] > 0 else { return nil }
        let r = CGRect(x: a[0], y: a[1], width: a[2], height: a[3])
        return screens.contains { $0.intersects(r) } ? r : nil
    }
}
