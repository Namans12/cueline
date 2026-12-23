using System.Security.AccessControl;
using System.Security.Principal;
using Cueline.Ask;
using Cueline.Core;

namespace Cueline;

/// <summary>The windows check's recap items: End Call from the tray menu's item on the real page with stand-ins, and the
/// file it writes, in a new folder in the temporary folder that is removed at the end.</summary>
static partial class WindowsCheck
{
    static async Task CheckRecap(List<Item> items)
    {
        var folder = Directory.CreateTempSubdirectory("cueline-recap-check-").FullName;
        try
        {
            var at = new DateTime(2026, 12, 18, 14, 5, 0);
            var (one, two) = (RecapWriter.Write("first", "Plan", at, folder), RecapWriter.Write("second", "Plan", at, folder));
            items.Add(new("recap: a second recap of the same minute gets its own file", string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName)),
                one.Path is not null && two.Path is not null && File.ReadAllText(one.Path) == "first" && two.Path.EndsWith(" Plan 2.md") && Directory.GetFiles(folder).Length == 2));
            var rules = new FileInfo(one.Path!).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(r => r.IdentityReference).ToHashSet();
            items.Add(new("recap: only this user and Windows can read it", $"{rules.Count} allowed", rules.SetEquals([WindowsIdentity.GetCurrent().User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)])));
            items.Add(new("recap: a folder that is gone is not made again", RecapWriter.Write("x", "", at, folder + "-gone").Failure ?? "written", !Directory.Exists(folder + "-gone")));

            var who = new AskStandIn();
            var recap = new AskStandIn();
            var runners = new Queue<IAskRunner>([who, recap]);
            using var s = await TestStrip.Start(p => p with { Ears = () => who, Assistant = runners.Dequeue }, x => x.AskRecapFolder = folder);
            if (!await Until(() => s.Restored, 30000)) { items.Add(new("recap: the strip starts", "it did not", false)); return; }
            var w = s.App.Window;
            w.SetFrame(new Rectangle(-32000, -32000, (int)(Geometry.DefaultWidth * w.DpiScale), (int)(300 * w.DpiScale)));
            string Item() => s.App.Tray.Describe().First(l => l.Contains("Recap") && !l.StartsWith(' '));
            var off = Item();
            s.App.Perform(KeyAction.Ask);
            await Until(() => who.Listening, 3000);
            who.Hear("what does the kettle cost");
            s.App.Perform(KeyAction.Ask);
            await Until(() => who.Answer is not null, 3000);
            who.Answer!(new ClaudeEvent.Text("Five dollars."));
            who.Answer(new ClaudeEvent.Done());
            var on = Item();
            s.App.Ask.EndCall();
            var writing = Item();
            items.Add(new("recap: the tray item is off, on after an answer, and off while it is written", $"{off} | {on} | {writing}",
                off == "End Call and Write Recap (disabled)" && on == "End Call and Write Recap" && writing == "Writing Recap... (disabled)"));
            recap.Answer!(new ClaudeEvent.Text("Summary\nThe kettle costs five dollars.\nAction items\n- Sam sends the quote."));
            recap.Answer(new ClaudeEvent.Done());
            string card = "";
            await Until(() => Directory.GetFiles(folder).Length == 3, 3000);
            await Pump(400);
            card = await Page(s, Card);
            items.Add(new("recap: its card shows with no chips", card, card.Contains("Recap") && card.Contains("Sam sends the quote.") && !card.Contains("Sum up") && !card.Contains("Type")));
            var file = Directory.GetFiles(folder).Single(f => !f.Contains(" Plan"));
            items.Add(new("recap: and its file is written", Path.GetFileName(file), File.ReadAllText(file).Contains("## Action items\n\n- Sam sends the quote.")));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
