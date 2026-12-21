using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The see-through looks.</summary>
static class LookChecks
{
    public static void Run()
    {
        Check("Cueline paper has its own opacity, 0.97 by default, also from old settings without it", () =>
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

        Check("Glass's blur is full at 85% and above, and fades with the opacity below it", () =>
        {
            var s = new PresenterSettings();
            Equal(1.0, s.GlassBlurAlpha, "Glass at 85% looks as before");
            s.Opacity = 1; Equal(1.0, s.GlassBlurAlpha);
            s.Opacity = 0.425; Expect(Math.Abs(s.GlassBlurAlpha - 0.5) < 1e-9);
            s.Opacity = 0.1; Expect(s.GlassBlurAlpha < 0.12);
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
            Expect(b.LookDiffers(a), "Cueline paper's opacity is part of the look");
            b = a.Clone(); b.Opacity = 0.5;
            Expect(b.LookDiffers(a));
            b = a.Clone(); b.Theme = "glass";
            Expect(b.LookDiffers(a));
        });
    }
}
