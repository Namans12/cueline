using Cueline.Ask;
using Cueline.Core;

namespace Cueline;

/// <summary>The Ask section of the Settings window (SettingsAsk.swift): which assistant answers, whether it is there and
/// signed in, what Ask hears, how smart the answers are, and what is sent. Hearing goes the same way as the strip's hear
/// pill and the tray, so all three stay in step.</summary>
sealed partial class SettingsWindow
{
    readonly ComboBox assistant = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    readonly Label askStatus = Status(), sentNote = Status();
    readonly RadioButton hearCaller = new() { AutoSize = true, Text = "Caller only", Margin = new Padding(3, 4, 14, 4) };
    readonly RadioButton hearBoth = new() { AutoSize = true, Text = "Caller and me", Margin = new Padding(3, 4, 3, 4) };
    readonly RadioButton answerFaster = new() { AutoSize = true, Text = "Faster", Margin = new Padding(3, 4, 14, 4) };
    readonly RadioButton answerSmarter = new() { AutoSize = true, Text = "Smarter", Margin = new Padding(3, 4, 3, 4) };
    readonly CheckBox keepListening = new() { AutoSize = true, Text = "Keep listening during a call", Margin = new Padding(3, 4, 3, 4) };

    /// <summary>What is heard and where the words go (SettingsListen.swift).</summary>
    const string ListenNote = "From your first Ask until End Call, a new script or quitting, the call and your microphone (with Caller only, just the call) are heard the whole time. "
        + "The words are kept only in memory on this PC until the call ends, and leave it only when you Ask or End Call: one press then sends the last 90 seconds at once. "
        + "If your assistant keeps the call as a chat, what is sent is in that chat. It uses more battery, and Windows shows its microphone sign while your microphone is heard.";
    Button? connect;
    /// <summary>Which look-up or connection check the status line waits for: an older one's answer is not shown.</summary>
    int asking;
    ChildProcess? checking;
    /// <summary>The assistant the page shows, and the ones already found.</summary>
    Assistant shownAssistant;
    readonly HashSet<Assistant> foundAssistants = [];

    /// <summary>A line of grey text that changes.</summary>
    static Label Status() => new() { AutoSize = true, MaximumSize = new Size(340, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 4, 3, 6), UseMnemonic = false };

    /// <summary>What is sent, in the chosen assistant's name.</summary>
    static string SentNote(Assistant a) => "When you press Ask, the words heard and the nearby lines of your script are sent to " + a switch
    {
        Assistant.Codex => "Codex, through your own ChatGPT login",
        Assistant.Antigravity => "Antigravity, through your own Google login",
        _ => "Claude, through your own Claude Code",
    } + ". Audio never leaves this PC. If you choose End Call and Write Recap, the call's questions, answers and heard words are sent the same way, each time you choose it. A picture of your screen goes only with the screen key, while that is on.";

    void BuildAsk()
    {
        Section("Ask");
        assistant.Items.AddRange([.. Assistants.All.Select(a => a.DisplayName())]);
        assistant.SelectedIndexChanged += AssistantChosen;
        Row("Assistant", assistant);
        connect = MakeButton("Check connection", CheckConnection);
        Row("", connect);
        Row("", askStatus);
        foreach (var b in new[] { hearCaller, hearBoth }) b.CheckedChanged += HearingChosen;
        foreach (var b in new[] { answerFaster, answerSmarter }) b.CheckedChanged += AnswersChosen;
        Row("Hears", Line(hearCaller, hearBoth));
        Note("With the mic icon, Bluetooth earbuds switch to call quality while Ask listens.");
        keepListening.CheckedChanged += (_, _) => Change(s => s.AskKeepListening = keepListening.Checked);
        Row("Listening", keepListening);
        Note(ListenNote);
        Row("Answers", Line(answerFaster, answerSmarter));
        Row("", sentNote);
        ShowAssistant();
    }

    void SyncAsk()
    {
        var s = app.Settings;
        (s.AskHearing == Hearing.Caller ? hearCaller : hearBoth).Checked = true;
        (s.AskModel == ClaudeLaunch.Smarter ? answerSmarter : answerFaster).Checked = true;
        keepListening.Checked = s.AskKeepListening;
        SyncMode();
        SyncChats();
        SyncRecap();
        SyncScreen();
    }

    void ShowAssistant()
    {
        shownAssistant = app.Settings.AskAssistant;
        assistant.SelectedIndex = Assistants.All.ToList().IndexOf(shownAssistant);
        askStatus.Text = $"Looking for {shownAssistant.ShortName()}...";
        sentNote.Text = SentNote(shownAssistant);
    }

    void AssistantChosen(object? sender, EventArgs e)
    {
        if (syncing || assistant.SelectedIndex < 0 || Assistants.All[assistant.SelectedIndex] is var a && a == app.Settings.AskAssistant) return;
        StopCheck();
        foundAssistants.Clear();
        var s = app.Settings.Clone();
        s.AskAssistant = Assistants.All[assistant.SelectedIndex];
        app.Apply(s);
        ShowAssistant();
        Quietly(SyncScreen);
        LookForAssistant();
        LoadChats();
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

    /// <summary>Says whether the assistant is installed, without sending anything. Each time Settings opens, until it is.</summary>
    async void LookForAssistant()
    {
        var a = app.Settings.AskAssistant;
        if (foundAssistants.Contains(a) || connect is not { Enabled: true }) return;
        var mine = ++asking;
        var (found, version) = await Task.Run(() => AssistantCli.Find(a, again: true) is { } f ? (true, AssistantCli.Version(f)) : (false, null));
        if (IsDisposed || mine != asking) return;   // another assistant, or a connection check, has started meanwhile
        if (found) foundAssistants.Add(a);
        askStatus.Text = found ? $"{Named(a, version)} found. Press Check connection to check it." : AskFailure.NotInstalled(a);
    }

    static string Named(Assistant a, string? version) => version is null ? a.ShortName() : a.ShortName() + " " + version;

    /// <summary>One tiny question with the Faster model, in a run of its own, so a live Ask is never stopped by it.</summary>
    async void CheckConnection()
    {
        var a = app.Settings.AskAssistant;
        var mine = ++asking;
        connect!.Enabled = false;
        askStatus.Text = "Checking...";
        var text = await Task.Run(() =>
        {
            string? failure = null;
            AssistantCli.Find(a, again: true);
            AssistantCli.Run(AssistantCli.Test(a), c => { checking = c; if (mine != asking) c.Kill(); },
                e => { if (e is ClaudeEvent.Failed f) failure = f.Message; });
            if (failure is not null || mine != asking) return failure ?? "";
            return $"Connected ({Named(a, AssistantCli.Find(a) is { } f ? AssistantCli.Version(f) : null)})"
                + (a == Assistant.Antigravity ? ". The check made a short chat in Antigravity." : "");   // it keeps every chat
        });
        if (IsDisposed || mine != asking) return;
        checking = null;
        askStatus.Text = text;
        connect.Enabled = true;
    }

    /// <summary>Settings closes, or another assistant is chosen: a check still running is ended, not left to finish unseen.</summary>
    void StopCheck()
    {
        asking++;
        if (connect is not { Enabled: false }) return;
        checking?.Kill();
        checking = null;
        connect.Enabled = true;
        askStatus.Text = "The check was stopped.";
    }
}
