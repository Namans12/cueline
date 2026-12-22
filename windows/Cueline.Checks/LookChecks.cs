using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The see-through looks.</summary>
static class LookChecks
{
    public static void Run()
    {
        Check("Paper has its own opacity, 0.97 by default, also from old settings without it", () =>
        {
            Expect(new PresenterSettings().PaperOpacity == 0.97 && new PresenterSettings().Opacity == 0.85);
            var s = PresenterSettings.Load("""{"visible":4,"textSize":30,"opacity":0.6,"theme":"glass"}""");
            Expect(s.PaperOpacity == 0.97 && s.Opacity == 0.6);
            Equal(s, PresenterSettings.Load(s.ToJson()), "paperOpacity is saved");
        });

        Check("both opacities clamp to 10% to 100%", () =>
        {
            var s = new PresenterSettings { Opacity = 0.05, PaperOpacity = 0.01 };
            var l = PresenterSettings.Load(s.ToJson());
            Expect(l.Opacity == 0.1 && l.PaperOpacity == 0.1);
            s.Opacity = 0.1; s.PaperOpacity = 0.15;
            l = PresenterSettings.Load(s.ToJson());
            Expect(l.Opacity == 0.1 && l.PaperOpacity == 0.15, "10% itself is kept");
            s.Opacity = 2; s.PaperOpacity = 1.5;
            l = PresenterSettings.Load(s.ToJson());
            Expect(l.Opacity == 1 && l.PaperOpacity == 1);
            Equal(1.0, PresenterSettings.ClampOpacity(double.NaN), "not a number is fully opaque, as on the Mac");
        });

        Check("Glass's blur is full at 85% and above; below it what shows through grows evenly, as on the Mac", () =>
        {
            var s = new PresenterSettings();
            Equal(1.0, s.GlassBlurAlpha, "Glass at 85% looks as before");
            s.Opacity = 1; Equal(1.0, s.GlassBlurAlpha);
            foreach (var (opacity, through) in new[] { (0.85, 0.0), (0.75, 0.12), (0.55, 0.36), (0.35, 0.6), (0.1, 0.9) })
            {
                s.Opacity = opacity;
                Expect(Math.Abs((1 - s.GlassBlurAlpha) * (1 - opacity) - through) < 1e-9, $"at {opacity}");
            }
        });

        Check("the look pill switches Paper and Glass, each at its own opacity", () =>
        {
            var s = new PresenterSettings { Opacity = 0.3, PaperOpacity = 0.4 };
            s.SwitchLook();
            Expect(s.Theme == "glass" && s.LookOpacity == 0.3);
            s.SwitchLook();
            Expect(s.Theme == "paper" && s.LookOpacity == 0.4);
            s.Theme = "odd";
            s.SwitchLook();
            Equal("glass", s.Theme);
        });

        Check("the Opacity slider edits the look in use; the other look keeps its value", () =>
        {
            var s = new PresenterSettings();
            Equal(0.97, s.LookOpacity, "paper by default");
            s.LookOpacity = 0.4;
            Expect(s.PaperOpacity == 0.4 && s.Opacity == 0.85);
            s.Theme = "glass";
            Equal(0.85, s.LookOpacity);
            s.LookOpacity = 0.5;
            Expect(s.Opacity == 0.5 && s.PaperOpacity == 0.4);
        });

        Check("a look change is any change of the look or either look's opacity", () =>
        {
            var a = new PresenterSettings();
            var b = a.Clone();
            Expect(!b.LookDiffers(a));
            b.TextSize = 40; b.Factor = 1.2;
            Expect(!b.LookDiffers(a), "text size and pace are not the look");
            b = a.Clone(); b.PaperOpacity = 0.5;
            Expect(b.LookDiffers(a), "Paper's opacity is part of the look");
            b = a.Clone(); b.Opacity = 0.5;
            Expect(b.LookDiffers(a));
            b = a.Clone(); b.Theme = "glass";
            Expect(b.LookDiffers(a));
        });
    }
}
