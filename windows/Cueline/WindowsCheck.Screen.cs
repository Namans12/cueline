using Cueline.Ask;
using Cueline.Core;
using Cueline.Windows;

namespace Cueline;

/// <summary>The windows check's items for Ask about my screen: a real picture that stays in memory (never written, sent or
/// shown), Cueline's own windows, and Codex's file with made-up bytes.</summary>
static partial class WindowsCheck
{
    static async Task CheckScreen(List<Item> items)
    {
        var who = new AskStandIn();
        using var s = await TestStrip.Start(p => p with { Ears = () => who, Assistant = () => who }, x => x.AskIncludeScreen = true);
        if (!await Until(() => s.Restored, 30000)) { items.Add(new("screen: the strip starts", "it did not", false)); return; }
        var screen = Screen.AllScreens.FirstOrDefault(x => x.Bounds.Contains(Cursor.Position)) ?? Screen.PrimaryScreen!;
        var w = s.App.Window;
        w.SetFrame(new Rectangle(-32000, -32000, (int)(Geometry.DefaultWidth * w.DpiScale), (int)(300 * w.DpiScale)));

        s.App.Perform(KeyAction.AskScreen);
        await Until(() => who.Listening, 3000);
        await Pump(400);
        var card = await Page(s, Card);
        items.Add(new("screen: the listening card has the Screen tag", card, card.Contains("Screen")));
        who.Hear("what is this chart about");
        s.App.Perform(KeyAction.Ask);
        await Until(() => who.Answer is not null, 9000);
        var shot = who.Screen;
        var size = ScreenAsk.Fit(screen.Bounds.Width, screen.Bounds.Height)!.Value;
        items.Add(new("screen: a picture of the screen under the pointer goes with it", $"{shot?.Width} x {shot?.Height}, {shot?.Jpeg.Length / 1024} KB of a {screen.Bounds.Width} x {screen.Bounds.Height} screen",
            shot is not null && (shot.Width, shot.Height) == size && shot.Jpeg.Length <= ScreenAsk.MaxBytes && who.Prompt.Contains(AskPrompt.ScreenLine)));
        if (shot is not null)
        {
            using var read = new Bitmap(new MemoryStream(shot.Jpeg));
            var seen = new HashSet<Color>();
            for (var y = 0; y < read.Height; y += 40) for (var x = 0; x < read.Width; x += 40) seen.Add(read.GetPixel(x, y));
            items.Add(new("screen: it is a JPEG with something in it", $"{seen.Count} colours", read.RawFormat.Guid == System.Drawing.Imaging.ImageFormat.Jpeg.Guid && seen.Count > 1));
        }

        items.Add(new("screen: Cueline's windows that show are all left out of it", "", ScreenCapture.OwnWindowsHidden()));
        Native.Win32.SetWindowDisplayAffinity(w.Handle, 0);
        var refused = !ScreenCapture.OwnWindowsHidden() && await ScreenCapture.Take() is null;
        items.Add(new("screen: with one that is not left out there is no picture", refused ? "refused" : "taken", refused && CaptureGuard.Exclude(w.Handle) is null));

        var folder = Directory.CreateTempSubdirectory("cueline-screen-check-").FullName;
        try
        {
            var made = new ScreenShot([1, 2, 3], 1, 1);
            var (one, two) = (ScreenFile.Write(made, folder), ScreenFile.Write(made, folder));
            File.WriteAllText(Path.Combine(folder, "screen-notes.txt"), "keep");
            ScreenFile.Delete(one);
            var deleted = one != two && !File.Exists(one) && File.ReadAllBytes(two).SequenceEqual(made.Jpeg);
            ScreenFile.Sweep(folder);
            var left = Directory.GetFiles(folder).Select(Path.GetFileName).ToArray();
            items.Add(new("screen: Codex's file goes when its run ends, and any left behind at the next start", string.Join(", ", left), deleted && left is ["screen-notes.txt"]));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
