using Cueline.Ask;
using Cueline.Core;

namespace Cueline;

/// <summary>The Ask section of the Settings window (SettingsAsk.swift): whether Claude Code is there and signed in, what
/// Ask hears, how smart the answers are, and what is sent. Hearing goes the same way as the strip's hear pill and the
/// tray, so all three stay in step.</summary>
sealed partial class SettingsWindow
{
    readonly Label askStatus = new() { AutoSize = true, MaximumSize = new Size(340, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 4, 3, 6), UseMnemonic = false };
    readonly RadioButton hearCaller = new() { AutoSize = true, Text = "Caller only", Margin = new Padding(3, 4, 14, 4) };
    readonly RadioButton hearBoth = new() { AutoSize = true, Text = "Caller and me", Margin = new Padding(3, 4, 3, 4) };
    readonly RadioButton answerFaster = new() { AutoSize = true, Text = "Faster", Margin = new Padding(3, 4, 14, 4) };
    readonly RadioButton answerSmarter = new() { AutoSize = true, Text = "Smarter", Margin = new Padding(3, 4, 3, 4) };
    Button? connect;
    bool lookedForClaude;

    void BuildAsk()
    {
        Section("Ask");
        connect = MakeButton("Check connection", CheckConnection);
        Row("Claude Code", connect);
        askStatus.Text = "Looking for Claude Code...";
        Row("", askStatus);
        foreach (var b in new[] { hearCaller, hearBoth }) b.CheckedChanged += HearingChosen;
        foreach (var b in new[] { answerFaster, answerSmarter }) b.CheckedChanged += AnswersChosen;
        Row("Hears", Line(hearCaller, hearBoth));
        Note("With the mic icon, Bluetooth earbuds switch to call quality while Ask listens.");
        Row("Answers", Line(answerFaster, answerSmarter));
        Note("When you press Ask, the words heard and the nearby lines of your script are sent to Claude, through your own Claude Code. Audio never leaves this PC.");
    }

    void SyncAsk()
    {
        var s = app.Settings;
        (s.AskHearing == Hearing.Caller ? hearCaller : hearBoth).Checked = true;
        (s.AskModel == ClaudeLaunch.Smarter ? answerSmarter : answerFaster).Checked = true;
    }

    void HearingChosen(object? sender, EventArgs e)
    {
        if (!syncing && sender is RadioButton { Checked: true } r) app.SetHearing(r == hearCaller ? Hearing.Caller : Hearing.CallerAndMe);
    }

    void AnswersChosen(object? sender, EventArgs e)
    {
        if (syncing || sender is not RadioButton { Checked: true } r) return;
        var s = app.Settings.Clone();
        s.AskModel = r == answerSmarter ? ClaudeLaunch.Smarter : ClaudeLaunch.Faster;
        app.Apply(s);
    }

    /// <summary>Says whether Claude Code is installed, without sending anything. Each time Settings opens, until it is.</summary>
    async void LookForClaude()
    {
        if (lookedForClaude || connect is not { Enabled: true }) return;
        lookedForClaude = true;
        var (found, version) = await Task.Run(() => ClaudeCode.Find(again: true) is { } c ? (true, ClaudeCode.Version(c)) : (false, null));
        if (!found) lookedForClaude = false;
        if (IsDisposed || !connect.Enabled) return;   // a connection check has started meanwhile
        askStatus.Text = found ? $"{Named(version)} found. Press Check connection to check it." : AskFailure.NotInstalled;
    }

    static string Named(string? version) => version is null ? "Claude Code" : "Claude Code " + version;

    /// <summary>One tiny question with the Faster model, in a run of its own, so a live Ask is never stopped by it.</summary>
    async void CheckConnection()
    {
        connect!.Enabled = false;
        askStatus.Text = "Checking...";
        var text = await Task.Run(() =>
        {
            string? failure = null;
            ClaudeCode.Find(again: true);
            ClaudeCode.Run("Reply with the single word OK", ClaudeLaunch.Faster, AskPrompt.Rules, _ => { },
                e => { if (e is ClaudeEvent.Failed f) failure = f.Message; }, ClaudeLaunch.TimeoutSeconds);
            return failure ?? $"Connected ({Named(ClaudeCode.Find() is { } c ? ClaudeCode.Version(c) : null)})";
        });
        if (IsDisposed) return;
        askStatus.Text = text;
        connect.Enabled = true;
    }
}
