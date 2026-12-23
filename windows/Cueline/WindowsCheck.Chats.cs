using Cueline.Ask;
using Cueline.Core;
using Cueline.Plugin;

namespace Cueline;

/// <summary>The windows check's Settings items for the assistants and chats, on a Settings window that is off every screen,
/// and `--only plugin-add`. Chats are counted, never named.</summary>
static partial class WindowsCheck
{
    static IEnumerable<T> All<T>(Control c) where T : Control => c.Controls.Cast<Control>().SelectMany(All<T>).Concat(c is T t ? [t] : []);

    static async Task CheckChats(List<Item> items)
    {
        var who = new AskStandIn();
        using var s = await TestStrip.Start(p => p with { Ears = () => who, Assistant = () => who });
        if (!await Until(() => s.Restored, 30000)) { items.Add(new("chats: the strip starts", "it did not", false)); return; }
        void Is(string name, string value, bool ok) => items.Add(new("chats: " + name, value, ok));
        using var w = new SettingsWindow(s.App) { Quiet = true, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
        w.Show();
        w.ShowPage(SettingsWindow.ChatsPage);
        var own = All<TextBox>(w).First(t => !t.ReadOnly);
        own.Text = "Be kind.\r\nAnd short.";
        await Pump(700);
        All<ComboBox>(w).First(c => c.Items.Contains("Interview")).SelectedIndex = 3;
        Is("the mode and my instructions are kept", $"{s.App.Settings.AskMode}, {s.App.Settings.AskInstructions.Length} characters", s.App.Settings is { AskMode: AskMode.Interview, AskInstructions: "Be kind.\nAnd short." });
        ComboBox With(string text) => All<ComboBox>(w).First(c => c.Items.Cast<object>().Any(i => i.ToString() == text));
        var assistant = With("Codex (ChatGPT)");
        var place = With("The chat itself");
        var chat = With("New chat each call");
        var line = All<TextBox>(w).First(t => t.ReadOnly);

        assistant.SelectedIndex = 1;
        await Until(() => chat.Items.Count > 0 && ((ChatPicker.Item)chat.Items[^1]!).Text != "Looking for chats...", 10000);
        var note = All<Label>(w).Any(l => l.Text.Contains("Codex, through your own ChatGPT login"));
        Is("choosing Codex is kept, lists its chats and says where words go", $"{s.App.Settings.AskAssistant}, {chat.Items.Count - 1} listed, note={YesNo(note)}", s.App.Settings.AskAssistant == Assistant.Codex && note);
        Is("with no chat picked there is no place to choose", YesNo(!place.Enabled), !place.Enabled && place.SelectedIndex == 0);
        if (chat.Items[1] is ChatPicker.Item { Id: { } id })
        {
            chat.SelectedIndex = 1;
            var kept = s.App.Settings.PickedChat?.Id == id && place.Enabled;
            place.SelectedIndex = 1;
            Is("a picked chat is kept, and may be continued itself", YesNo(kept && s.App.Settings.AskChatInPlace), kept && s.App.Settings.AskChatInPlace);
            chat.SelectedIndex = 0;
            Is("New chat each call lets it go", YesNo(s.App.Settings.PickedChat is null), s.App.Settings.PickedChat is null && !place.Enabled);
        }
        place.SelectedIndex = 0;
        assistant.SelectedIndex = 2;
        Is("Antigravity always adds to the chat itself", place.Text, place.SelectedIndex == 1 && !place.Enabled);
        assistant.SelectedIndex = 0;

        if (AssistantCli.Instead is not null)   // --with claude.exe: a real question, so only when asked for
        {
            var check = All<Button>(w).First(b => b.Text == "Check connection");
            string Said() => string.Join(" | ", All<Label>(w).Select(l => l.Text).Where(t => t.StartsWith("Connected") || t.StartsWith("Checking") || t.Contains("found. Press")));
            check.PerformClick();
            await Until(() => check.Enabled, 40000);
            Is("Check connection", Said(), Said().StartsWith("Connected (Claude Code"));
            check.PerformClick();
            var began = Said();
            await Pump(700);
            assistant.SelectedIndex = 1;
            await Pump(1500);
            Is("choosing another assistant stops a check", $"{began}, then {Said()}", began == "Checking..." && check.Enabled && !Said().Contains("Connected") && !Said().Contains("Checking"));
            assistant.SelectedIndex = 0;
        }

        All<CheckBox>(w).First(c => c.Text == "Save calls as chats").Checked = true;
        async Task Ask()
        {
            s.App.Ask.Press();
            who.Hear("when is the launch");
            who.Answer = null;
            s.App.Ask.Press();
            await Until(() => who.Answer is not null, 3000);
        }
        await Ask();
        who.Answer!(new ClaudeEvent.Session("s-1"));
        who.Answer(new ClaudeEvent.Text("1. Open the page.\n2. Press the button.\n3. Wait."));
        var early = line.Visible;
        who.Answer(new ClaudeEvent.Done());
        await Pump(100);
        Is("a saved call shows how to open it later, once it has answered", line.Text, !early && line.Visible && line.Text == $"cd '{AssistantCli.Folder}'; claude --resume s-1");

        const string Lit = "(e=>e?e.innerText:'none')(document.querySelector('.askcard .ap.cur'))";
        async Task<string> Key(KeyAction a) { s.App.Perform(a); await Pump(150); return System.Text.Json.JsonSerializer.Deserialize<string>(await Page(s, Lit)) ?? ""; }
        var at = s.App.Session.Line;
        var seen = new[] { await Key(KeyAction.Forward), await Key(KeyAction.Forward), await Key(KeyAction.Back) };
        Is("the line keys step through an answer's steps, and the script stays", string.Join(" / ", seen),
            seen.SequenceEqual(["Open the page.", "Press the button.", "Open the page."]) && s.App.Session.Line == at);
        var list = await Page(s, "document.querySelectorAll('.askcard ol.steps li').length");
        Is("steps are drawn as a list", list, list == "3");
        s.App.Perform(KeyAction.Toggle);
        await Pump(150);
        Is("the pause key closes the card", s.App.Ask.State.GetType().Name, s.App.Ask.State is AskState.Idle);

        s.App.Load("next.md", "Another script.\n\nIts second line.");
        await Until(() => !line.Visible, 3000);
        Is("another script is a new call", line.Visible ? "the old chat still shows" : "the old chat is gone", !line.Visible && s.App.Ask.CallChat is null);
    }

    /// <summary>Adds the helper to Codex and Antigravity, for real, in the scratch homes that CODEX_HOME and USERPROFILE name.</summary>
    static async Task CheckPluginAdd(List<Item> items)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var scratch = Environment.GetEnvironmentVariable("USERPROFILE");
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CODEX_HOME")) || string.IsNullOrEmpty(scratch) || scratch.TrimEnd('\\').Equals(home, StringComparison.OrdinalIgnoreCase))
        {
            items.Add(new("plugin add", "set CODEX_HOME and USERPROFILE to scratch folders first", false));
            return;
        }
        foreach (var a in new[] { Assistant.Codex, Assistant.Antigravity })
        {
            var before = await Task.Run(() => PluginInstaller.IsAdded(a));
            items.Add(new($"plugin add: {a.ShortName()} does not have it at first", YesNo(!before), !before));
            for (var i = 1; i <= 2; i++)
            {
                var failure = await Task.Run(() => PluginInstaller.Add(a));
                items.Add(new($"plugin add: {a.ShortName()}, time {i}", failure ?? "added", failure is null));
            }
        }
    }
}
