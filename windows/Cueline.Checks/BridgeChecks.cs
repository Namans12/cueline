using System.Text.Json;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Calls from native code into the page: `presenter.fn(args)` on one safe line.</summary>
static class BridgeChecks
{
    public static void Run()
    {
        Check("bridge call is one safe line", () =>
        {
            var js = Bridge.Call("load", "a.md", "x\"</script>\n\u2028y\u2029");
            Expect(!js.Contains('\n') && !js.Contains('\r'));
            Expect(!js.Contains('\u2028') && !js.Contains('\u2029'));
            Expect(!js.Contains("</script>"), "no closing tag even inside a string");
            Expect(js.StartsWith("presenter.load(") && js.EndsWith(")"));
            var inner = js["presenter.load(".Length..^1];
            using var parsed = JsonDocument.Parse("[" + inner + "]");
            Equal("a.md", parsed.RootElement[0].GetString());
            Equal("x\"</script>\n\u2028y\u2029", parsed.RootElement[1].GetString());
        });

        Check("bridge call fragments", () =>
        {
            Equal("presenter.setFactor(1.25)", Bridge.Call("setFactor", 1.25));
            Equal("presenter.pause()", Bridge.Call("pause"));
            Equal("presenter.setMode(\"voice\",true)", Bridge.Call("setMode", "voice", true));
            Equal("presenter.clickAt(12.5,3)", Bridge.Call("clickAt", 12.5, 3));
            Equal("presenter.x(null)", Bridge.Call("x", [null]));
        });

        Check("bridge call survives NaN and infinity", () =>
        {
            Equal("presenter.setFactor(null)", Bridge.Call("setFactor", double.NaN));
            Equal("presenter.x(null,{\"a\":null})", Bridge.Call("x", double.PositiveInfinity, new Dictionary<string, object?> { ["a"] = double.NegativeInfinity }));
            Equal("presenter.x([1,null,null])", Bridge.Call("x", new List<object?> { 1, float.NaN, double.NaN }));
            Equal("presenter.restore({\"line\":3,\"factor\":null})", Bridge.Call("restore", new { line = 3, factor = double.NaN }));
        });

        Check("configure sends the settings the page reads", () =>
        {
            var s = new PresenterSettings { Theme = "glass", TextSize = 30, Opacity = 0.5, PaperOpacity = 0.9, DefaultWpm = 140 };
            var js = Bridge.Call("configure", s.PageConfig());
            Expect(js.StartsWith("presenter.configure(") && js.EndsWith(")"));
            using var cfg = JsonDocument.Parse(js["presenter.configure(".Length..^1]);
            var r = cfg.RootElement;
            Equal("glass", r.GetProperty("theme").GetString());
            Equal(30.0, r.GetProperty("textSize").GetDouble());
            Equal(0.5, r.GetProperty("opacity").GetDouble());
            Equal(0.9, r.GetProperty("paperOpacity").GetDouble());
            Equal(140, r.GetProperty("defaultWpm").GetInt32());
            // Only what Windows can do yet: `typing` would show controls that do nothing.
            Equal("""{"available":true,"hearing":"callerAndMe","presets":true,"history":true}""", r.GetProperty("ask").GetRawText());
        });
    }
}
