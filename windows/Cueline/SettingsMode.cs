using Cueline.Core;

namespace Cueline;

/// <summary>Mode and My instructions on the Ask page (SettingsMode.swift): a kind of call, and the presenter's own words,
/// both sent with each Ask in the rules. Saved as they change.</summary>
sealed partial class SettingsWindow
{
    readonly ComboBox mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    readonly TextBox instructions = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, MaxLength = AskPrompt.CustomLimit, Size = new Size(330, 76), Margin = new Padding(3, 4, 3, 3) };
    readonly Label used = Status();
    /// <summary>Saving applies the settings to the page, so it waits for a pause in the typing.</summary>
    readonly System.Windows.Forms.Timer saveSoon = new() { Interval = 400 };

    void BuildMode()
    {
        Section("Answers for this kind of call");
        mode.Items.AddRange([.. AskModes.All.Select(m => m.DisplayName())]);
        mode.SelectedIndexChanged += (_, _) => Change(s => s.AskMode = AskModes.All[Math.Max(0, mode.SelectedIndex)]);
        Row("Mode", mode);
        instructions.TextChanged += (_, _) =>
        {
            used.Text = $"{instructions.TextLength} of {AskPrompt.CustomLimit:N0} characters";
            if (syncing) return;
            saveSoon.Stop();
            saveSoon.Start();
        };
        instructions.Leave += (_, _) => SaveInstructions();
        saveSoon.Tick += (_, _) => SaveInstructions();
        Row("My instructions", instructions);
        used.Text = $"0 of {AskPrompt.CustomLimit:N0} characters";
        Row("", used);
        Note("The mode and your instructions are sent with every Ask, to the assistant you chose, along with the words heard. Cueline saves only these two settings. If your assistant keeps the call as a chat (Antigravity always does), they are in that chat too.");
    }

    void SyncMode()
    {
        mode.SelectedIndex = AskModes.All.ToList().IndexOf(app.Settings.AskMode);
        // While a save waits the box holds newer text than the settings. Only a difference is written, so the caret stays.
        if (!saveSoon.Enabled && Typed(instructions) != app.Settings.AskInstructions) instructions.Text = app.Settings.AskInstructions.Replace("\n", "\r\n");
    }

    static string Typed(TextBox box) => box.Text.Replace("\r\n", "\n");

    void SaveInstructions()
    {
        if (!saveSoon.Enabled) return;
        saveSoon.Stop();
        var text = Typed(instructions);
        if (text != app.Settings.AskInstructions) Change(s => s.AskInstructions = text);
    }
}
