import Foundation
import CoreGraphics

public enum Geometry {
    /// The smallest strip height: the top bar plus two lines at this text size (the page's layout in strip.css:
    /// about 70 pt of bar, padding and progress line, then the current line and one more).
    public static func minHeight(textSize: Double) -> Double {
        (70 + textSize * 2.6).rounded(.up)
    }

    /// Height of a new strip: the top bar, the past line, the current line and the next one.
    public static func defaultHeight(textSize: Double) -> Double {
        (80 + textSize * 3.6).rounded(.up)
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
