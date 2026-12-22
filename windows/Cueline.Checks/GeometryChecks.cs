using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The strip's size and place. Windows screen coordinates: origin top-left, y grows downward.</summary>
static class GeometryChecks
{
    static readonly RectD Screen = new(0, 0, 1440, 900);

    public static void Run()
    {
        Check("minimum height grows with text size and fits the bar plus a two-row current line", () =>
        {
            Expect(Geometry.MinHeight(18) < Geometry.MinHeight(28));
            Expect(Geometry.MinHeight(28) < Geometry.MinHeight(48));
            foreach (var ts in new[] { 18.0, 28, 48 })
            {
                Expect(Geometry.MinHeight(ts) >= 67 + ts * 2.82, $"{ts}");
                Expect(Geometry.DefaultHeight(ts) > Geometry.MinHeight(ts), $"{ts}");
            }
            Equal(152.0, Geometry.MinHeight(28), "70 + 2.9 x 28 = 151.2, rounded up");
            Equal(181.0, Geometry.DefaultHeight(28), "80 + 3.6 x 28 = 180.8, rounded up");
            Equal(360.0, Geometry.MinWidth);
        });

        Check("default frame is centred and 8 from the top of the work area", () =>
        {
            var work = new RectD(100, 50, 1440, 850);
            var f = Geometry.DefaultFrame(work, height: 200);
            Equal(work.MidX, f.MidX);
            Equal(work.Top + 8, f.Top);
            Expect(f.Width == 760 && f.Height == 200);
            var g = Geometry.DefaultFrame(new RectD(0, 0, 500, 800), height: 200, width: 760);
            Expect(g.Width == 468 && g.Left >= 0 && g.Right <= 500, g.ToString());
            var big = Geometry.DefaultFrame(work, height: 200, scale: 2);
            Expect(big.Width == 1440 - 64 && big.Top == work.Top + 16, "scaled for a high-DPI monitor: " + big);
        });

        Check("a monitor unplugged while running: the strip moves to the primary screen, same size in DIPs", () =>
        {
            var primary = new RectD(0, 0, 1920, 1040);
            var second = new RectD(1920, 0, 2560, 1400);
            var onSecond = new RectD(2400, 100, 1200, 300);   // at 150% on the second monitor: 800 x 200 DIPs
            Equal<RectD?>(null, Geometry.Rescue(onSecond, 1.5, [primary, second], primary, 1, 28), "still on a screen: left alone");
            var moved = Geometry.Rescue(onSecond, 1.5, [primary], primary, 1, 28)!.Value;
            Equal(new RectD(560, 8, 800, 200), moved, "centred near the top of the primary screen at 100%");
            var hiDpi = Geometry.Rescue(onSecond, 1.5, [primary], primary, 2, 28)!.Value;
            Expect(hiDpi.Width == 1600 && hiDpi.Height == 400 && hiDpi.Top == 16, "at 200%: " + hiDpi);
            var huge = Geometry.Rescue(new RectD(-5000, 0, 4000, 3000), 1, [primary], primary, 1, 28)!.Value;
            Expect(huge.Width == 1920 - 32 && huge.Bottom <= primary.Bottom, "never larger than the work area: " + huge);
            var tiny = Geometry.Rescue(new RectD(-5000, 0, 100, 20), 1, [primary], primary, 1, 28)!.Value;
            Expect(tiny.Width == Geometry.MinWidth && tiny.Height == Geometry.MinHeight(28), "never below the minimum: " + tiny);
        });

        Check("stored frame is validated", () =>
        {
            RectD[] screens = [Screen];
            Expect(Geometry.ValidFrame([100, 100, 700, 200], screens) is not null);
            Expect(Geometry.ValidFrame(null, screens) is null);
            Expect(Geometry.ValidFrame([1, 2, 3], screens) is null);
            Expect(Geometry.ValidFrame([double.NaN, 0, 700, 200], screens) is null);
            Expect(Geometry.ValidFrame([0, double.PositiveInfinity, 700, 200], screens) is null);
            Expect(Geometry.ValidFrame([5000, 5000, 700, 200], screens) is null);
            Expect(Geometry.ValidFrame([0, 0, 0, 200], screens) is null);
            Expect(Geometry.ValidFrame([0, 0, 700, -1], screens) is null);
            // The top centre must be on a screen, so the strip can always be grabbed.
            Expect(Geometry.ValidFrame([-800, 100, 700, 200], screens) is null);
            Expect(Geometry.ValidFrame([-300, 100, 700, 200], screens) is not null);
            Expect(Geometry.ValidFrame([100, 900, 700, 200], screens) is not null, "top exactly on the bottom edge");
            Expect(Geometry.ValidFrame([100, 901, 700, 200], screens) is null, "top below the screen");
            Expect(Geometry.ValidFrame([100, -50, 700, 200], screens) is null, "top above the screen");
            Expect(Geometry.ValidFrame([1500, 100, 700, 200], [Screen, new RectD(1440, 0, 1920, 1080)]) is not null, "on the second monitor");
        });

        Check("an off-screen frame (an unplugged monitor) comes back on the primary screen", () =>
        {
            RectD[] screens = [Screen];
            var f = Geometry.InitialFrame([3000, 100, 700, 200], screens, Screen, textSize: 28);
            Equal(Geometry.DefaultFrame(Screen, Geometry.DefaultHeight(28)), f);
            Equal(Geometry.DefaultFrame(Screen, Geometry.DefaultHeight(28)), Geometry.InitialFrame(null, screens, Screen, 28));
        });

        Check("a stored frame keeps its top edge and never goes below the minimum size", () =>
        {
            RectD[] screens = [Screen];
            Equal(new RectD(100, 40, 700, 200), Geometry.InitialFrame([100, 40, 700, 200], screens, Screen, 28));
            Equal(new RectD(100, 40, 360, 152), Geometry.InitialFrame([100, 40, 300, 90], screens, Screen, 28), "top stays at 40");
            Equal(new RectD(100, 40, 720, 304), Geometry.InitialFrame([100, 40, 300, 90], screens, Screen, 28, scale: 2));
        });

        Check("a change in display scaling between runs keeps the strip's size in DIPs, its top edge and its centre", () =>
        {
            var work = new RectD(0, 0, 2880, 1700);
            RectD At(double scale, double? was) => Geometry.InitialFrame([1040, 16, 800, 400], [work], work, 28, scale, was);
            Equal(new RectD(840, 16, 1200, 600), At(1.5, 1), "saved at 100%, now 150%: still 800 x 400 DIPs");
            Equal(new RectD(1040, 16, 800, 400), At(1.5, 1.5), "no change");
            Equal(new RectD(1040, 16, 800, 400), At(1.5, null), "a file from before 0.2.3 does not say: left as it is");
            Equal(new RectD(1240, 16, 400, 200), At(1, 2), "and smaller again");
            Equal(new RectD(1260, 16, 360, 152), At(1, 3), "never below the minimum, still centred");
            var full = Geometry.InitialFrame([0, 0, 2880, 1700], [work], work, 28, 2, 1);
            Equal(new RectD(0, 0, 2880, 1700), full, "never larger than the work area");
            foreach (var odd in new[] { 0, -1, double.NaN }) Equal(800.0, At(1, odd).Width, $"a scale of {odd} is ignored");
        });

        Check("a larger text size grows the strip downward, the top edge fixed", () =>
        {
            var f = new RectD(100, 40, 700, 160);
            Equal(f, Geometry.FitMinHeight(f, 28), "152 fits in 160");
            Equal(new RectD(100, 40, 700, 210), Geometry.FitMinHeight(f, 48), "70 + 2.9 x 48 = 209.2, rounded up");
        });

        Check("resizing: width from 360 to the work area, height from the minimum, top edge fixed", () =>
        {
            var f = new RectD(300, 40, 700, 200);
            Equal(new RectD(300, 40, 800, 200), Geometry.Resize(f, ResizeZone.Right, 100, 50, Screen, 28), "the right edge only widens");
            Equal(new RectD(300, 40, 360, 200), Geometry.Resize(f, ResizeZone.Right, -1000, 0, Screen, 28));
            Equal(new RectD(300, 40, 1440, 200), Geometry.Resize(f, ResizeZone.Right, 5000, 0, Screen, 28));
            Equal(new RectD(200, 40, 800, 200), Geometry.Resize(f, ResizeZone.Left, -100, 0, Screen, 28), "the right edge stays put");
            Equal(new RectD(640, 40, 360, 200), Geometry.Resize(f, ResizeZone.Left, 600, 0, Screen, 28));
            Equal(new RectD(300, 40, 750, 260), Geometry.Resize(f, ResizeZone.Grip, 50, 60, Screen, 28), "the grip sets both");
            Equal(new RectD(300, 40, 700, 152), Geometry.Resize(f, ResizeZone.Grip, 0, -500, Screen, 28), "never below the minimum");
            Equal(new RectD(300, 40, 700, 900), Geometry.Resize(f, ResizeZone.Grip, 0, 5000, Screen, 28), "at most the screen's height");
            var tiny = new RectD(0, 0, 300, 120);
            Equal(new RectD(0, 0, 300, 120), Geometry.Resize(new RectD(0, 0, 300, 120), ResizeZone.Grip, -100, -100, tiny, 28), "a screen smaller than the minimum");
            Equal(new RectD(300, 40, 720, 304), Geometry.Resize(f, ResizeZone.Grip, -1000, -1000, Screen, 28, scale: 2), "scaled minimums");
        });

        Check("a frame is stored as x, y, width, height", () =>
        {
            Equal(new[] { 1.0, 2, 3, 4 }, Geometry.Store(new RectD(1, 2, 3, 4)));
            Equal(new RectD(1, 2, 3, 4), Geometry.ValidFrame(Geometry.Store(new RectD(1, 2, 3, 4)), [Screen]));
        });
    }
}
