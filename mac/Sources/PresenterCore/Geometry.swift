import Foundation
import CoreGraphics

public enum Geometry {
    public static func height(visible: Int, textSize: Double) -> Double {
        Double(visible) * textSize * 1.28 + Double(visible) * textSize * 0.6 + 44
    }

    /// The number of visible lines (2 to 5) whose strip height is closest to a dragged height.
    public static func visibleLines(forHeight h: Double, textSize: Double) -> Int {
        (2...5).min { abs(height(visible: $0, textSize: textSize) - h) < abs(height(visible: $1, textSize: textSize) - h) } ?? 3
    }

    /// Frame in AppKit screen coordinates (origin bottom-left).
    public static func defaultFrame(in visible: CGRect, width: Double = 760, height: Double) -> CGRect {
        let w = min(width, Double(visible.width) - 32)
        let x = Double(visible.midX) - w / 2
        let y = Double(visible.maxY) - 8 - height
        return CGRect(x: x, y: y, width: w, height: height)
    }

    /// A stored frame is used only if it has 4 finite values with positive size and its top-centre point
    /// lies inside some screen's visible area (so the strip can always be grabbed).
    public static func validFrame(_ stored: [Double]?, screens visibleFrames: [CGRect]) -> CGRect? {
        guard let a = stored, a.count == 4, a.allSatisfy({ $0.isFinite }), a[2] > 0, a[3] > 0 else { return nil }
        let r = CGRect(x: a[0], y: a[1], width: a[2], height: a[3])
        let px = r.midX, py = r.maxY
        let inside = visibleFrames.contains { px >= $0.minX && px <= $0.maxX && py >= $0.minY && py <= $0.maxY }
        return inside ? r : nil
    }
}
