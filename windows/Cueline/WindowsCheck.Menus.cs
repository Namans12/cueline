using System.Runtime.InteropServices;
using Cueline.Core;

namespace Cueline;

/// <summary>The windows check's menu items: opening the tray menu and its submenus again and again must not leave
/// window handles or other USER objects behind (the menu is rebuilt on every open).</summary>
static partial class WindowsCheck
{
    static async Task CheckMenus(List<Item> items)
    {
        var parts = PresenterParts.Default with
        {
            HotKeys = _ => new NoHotKeys(), Voice = (page, _) => new SteadyOnlyVoice(page), Settings = a => new NoSettingsWindow(a),
        };
        using var app = new PresenterApp(parts) { DryRun = true };
        app.Settings.Recents = [new LastScript("a.md", "a", 0), new LastScript("b.md", "b", 0)];   // in memory only
        var menu = app.Tray.Menu;
        var at = Screen.PrimaryScreen!.WorkingArea.Location;

        async Task OpenAll()
        {
            menu.Show(at);
            await Task.Delay(30);
            foreach (var sub in menu.Items.OfType<ToolStripMenuItem>().Where(i => i.HasDropDownItems))
            {
                sub.ShowDropDown();
                await Task.Delay(30);
                sub.HideDropDown();
            }
            menu.Close();
            await Task.Delay(30);
        }

        await OpenAll();   // the first open makes what is kept (the menu's own window)
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var before = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 1 /* GR_USEROBJECTS */);
        const int Times = 25;
        for (var i = 0; i < Times; i++) await OpenAll();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await Pump(200);
        var after = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 1);
        // A few may come and go with the system's own caches; a leak grows with every open (2 submenus each time).
        items.Add(new($"tray menu opened {Times} times with its submenus", $"USER objects {before} -> {after}", after - before < 5));
    }

    [DllImport("user32.dll")]
    static extern uint GetGuiResources(IntPtr process, uint flags);
}
