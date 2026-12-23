using Cueline.Core;

namespace Cueline;

/// <summary>"Ask can include my screen" on the Ask page (SettingsScreen.swift): off by default, and off with Antigravity,
/// which cannot be given a picture. The screen key is in use only while it is on.</summary>
sealed partial class SettingsWindow
{
    readonly CheckBox includeScreen = new() { AutoSize = true, Text = "Ask can include my screen", Margin = new Padding(3, 4, 3, 4) };
    readonly Label screenNote = Status();

    void BuildScreen()
    {
        includeScreen.CheckedChanged += (_, _) => Change(s => s.AskIncludeScreen = includeScreen.Checked);
        Row("Screen", includeScreen);
        Row("", screenNote);
    }

    void SyncScreen()
    {
        var s = app.Settings;
        includeScreen.Checked = s.AskIncludeScreen;
        includeScreen.Enabled = s.AskAssistant.AcceptsImage();
        screenNote.Text = !includeScreen.Enabled ? ScreenAsk.AntigravityNote
            : $"When you use the screen key ({s.Combo(KeyAction.AskScreen).Display}), one picture of the screen under your mouse is sent to "
            + (s.AskAssistant == Assistant.Codex ? "Codex, through your own ChatGPT login" : "Claude, through your own Claude Code")
            + ", with the words heard and the nearby lines of your script. Only then. Cueline's own windows are not in it, but other windows and notifications on that screen are. The picture is never saved.";
    }
}
