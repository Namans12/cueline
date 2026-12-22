namespace Cueline.Core;

/// <summary>A rectangle in Windows screen coordinates: origin top-left, y grows downward.</summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double MidX => X + Width / 2;
    public double MidY => Y + Height / 2;

    /// <summary>Edges count as inside.</summary>
    public bool Contains(PointD p) => p.X >= Left && p.X <= Right && p.Y >= Top && p.Y <= Bottom;
}

public readonly record struct PointD(double X, double Y);

/// <summary>Where a resize drag started: the left or right edge (width only) or the bottom-right grip (both).</summary>
public enum ResizeZone { Left, Right, Grip }

/// <summary>
/// The strip's size and place. Port of Geometry.swift plus the frame rules from AppDelegate.swift and
/// StripController.swift, in Windows coordinates (y down), so "the top edge stays fixed" means Y never changes.
/// Sizes are in device-independent pixels (the Mac's points); pass `scale` (the monitor's DPI / 96) when the
/// rectangles are physical pixels.
/// </summary>
public static class Geometry
{
    public const double MinWidth = 360;
    public const double DefaultWidth = 760;
    const double TopGap = 8, SideGap = 16;

    /// <summary>The smallest strip height: the top bar plus a current line of two rows at this text size. From
    /// strip.css: 67 of padding (11 + 13), border (2), bar (24 + 6) and progress line (8 + 3), then 2 rows x 1.28
    /// plus the current line's margins (0.12 + 0.14) = 2.82 x the text size; rounded up to 70 + 2.9 x for slack.
    /// Longer lines are fitted by the page (see fit() in strip.html).</summary>
    public static double MinHeight(double textSize) => Math.Ceiling(70 + textSize * 2.9);

    /// <summary>Height of a new strip: the top bar, the past line, the current line and the next one.</summary>
    public static double DefaultHeight(double textSize) => Math.Ceiling(80 + textSize * 3.6);

    /// <summary>A new strip: centred near the top of the work area, at most its width less a margin each side.</summary>
    public static RectD DefaultFrame(RectD workArea, double height, double width = DefaultWidth, double scale = 1)
    {
        var w = Math.Min(width * scale, workArea.Width - 2 * SideGap * scale);
        return new RectD(workArea.MidX - w / 2, workArea.Top + TopGap * scale, w, height * scale);
    }

    /// <summary>A stored frame is used only if it has 4 finite values with positive size and its top-centre point
    /// lies inside some monitor's work area (so the strip can always be grabbed).</summary>
    public static RectD? ValidFrame(IReadOnlyList<double>? stored, IEnumerable<RectD> workAreas)
    {
        if (stored is not { Count: 4 } a || !a.All(double.IsFinite) || a[2] <= 0 || a[3] <= 0) return null;
        var r = new RectD(a[0], a[1], a[2], a[3]);
        var topCentre = new PointD(r.MidX, r.Top);
        return workAreas.Any(w => w.Contains(topCentre)) ? r : null;
    }

    /// <summary>The strip's frame at start: the stored one when it is still on a monitor (never below the minimum
    /// size, top edge where it was), else a new strip on the primary monitor. Unplugging the monitor that held the
    /// strip brings it back this way. `scale` is the monitor's display scale now and `storedScale` the one the
    /// frame was saved at (null when not known): when they differ, the strip keeps its size in DIPs, its top edge
    /// and its centre, and is made no larger than the work area.</summary>
    public static RectD InitialFrame(IReadOnlyList<double>? stored, IReadOnlyList<RectD> workAreas, RectD primaryWorkArea,
                                     double textSize, double scale = 1, double? storedScale = null)
    {
        if (ValidFrame(stored, workAreas) is { } r)
        {
            if (storedScale is { } was && double.IsFinite(was) && was > 0 && was != scale)
            {
                var area = workAreas.First(a => a.Contains(new PointD(r.MidX, r.Top)));
                var width = Math.Min(Math.Max(MinWidth * scale, r.Width * scale / was), area.Width);
                r = new RectD(r.MidX - width / 2, r.Top, width, Math.Min(r.Height * scale / was, area.Height));
            }
            var h = Math.Max(MinHeight(textSize) * scale, r.Height);
            return r with { Width = Math.Max(MinWidth * scale, r.Width), Height = h };
        }
        return DefaultFrame(primaryWorkArea, DefaultHeight(textSize), scale: scale);
    }

    /// <summary>The strip after the monitors changed while it runs (one unplugged, a resolution or layout change):
    /// null while its top-centre point is still on some work area (the rule ValidFrame uses at start). Otherwise
    /// it moves where InitialFrame puts a new strip, near the top of the primary work area and centred, keeping its
    /// size in DIPs (`frameScale` is the DPI scale it was sized at, `primaryScale` the primary monitor's), never
    /// below the minimum size nor larger than that work area.</summary>
    public static RectD? Rescue(RectD frame, double frameScale, IReadOnlyList<RectD> workAreas, RectD primaryWorkArea,
                                double primaryScale, double textSize)
    {
        if (workAreas.Any(w => w.Contains(new PointD(frame.MidX, frame.Top)))) return null;
        var minH = MinHeight(textSize);
        var maxH = Math.Max(minH, primaryWorkArea.Height / primaryScale - TopGap);
        var height = Math.Clamp(frame.Height / frameScale, minH, maxH);
        var width = Math.Max(MinWidth, frame.Width / frameScale);
        return DefaultFrame(primaryWorkArea, height, width, primaryScale);
    }

    /// <summary>The height is the user's; it only grows (downward) when the text size needs more room.</summary>
    public static RectD FitMinHeight(RectD frame, double textSize, double scale = 1)
    {
        var minH = MinHeight(textSize) * scale;
        return frame.Height < minH ? frame with { Height = minH } : frame;
    }

    /// <summary>The frame while a resize drag is `dx`, `dy` from where it started. Width: 360 to the work area's
    /// width. Height (grip only): from the minimum for the text size to the work area's height. The top edge stays
    /// fixed; the left edge moves only when it is the one dragged.</summary>
    public static RectD Resize(RectD start, ResizeZone zone, double dx, double dy, RectD workArea, double textSize, double scale = 1)
    {
        var minW = Math.Min(MinWidth * scale, workArea.Width);
        var maxW = Math.Max(minW, workArea.Width);
        var minH = Math.Min(MinHeight(textSize) * scale, workArea.Height);
        var maxH = Math.Max(minH, workArea.Height);
        switch (zone)
        {
            case ResizeZone.Left:
                var w = Math.Clamp(start.Width - dx, minW, maxW);
                return start with { X = start.Right - w, Width = w };
            case ResizeZone.Right:
                return start with { Width = Math.Clamp(start.Width + dx, minW, maxW) };
            default:
                return start with { Width = Math.Clamp(start.Width + dx, minW, maxW), Height = Math.Clamp(start.Height + dy, minH, maxH) };
        }
    }

    /// <summary>The settings file's `frame`: x, y, width, height.</summary>
    public static double[] Store(RectD frame) => [frame.X, frame.Y, frame.Width, frame.Height];
}
