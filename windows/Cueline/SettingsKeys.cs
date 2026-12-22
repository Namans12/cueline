using Cueline.Core;

namespace Cueline;

/// <summary>
/// The Keys section of the Settings window (SettingsKeys.swift): one recorder per action. Click a key, press the
/// new combination (Escape cancels). The global keys are off while recording, so the press reaches this window;
/// they are registered again when recording ends, and any refusal shows next to its key.
/// </summary>
sealed partial class SettingsWindow
{
    public const string IntelNote =
        "Some Intel graphics drivers turn the screen when Ctrl+Alt+arrow keys are pressed. If your screen turns, choose other keys here.";
    const string PressKeys = "Press keys...";

    readonly Dictionary<KeyAction, Button> keyButtons = [];
    readonly Dictionary<KeyAction, Label> keyNotes = [];
    KeyAction? recording;

    void BuildKeys()
    {
        var s = app.Settings;
        Section("Keys");
        foreach (var a in KeyActions.All)
        {
            var action = a;
            var b = new Button { Text = s.Combo(a).Display, AutoSize = false, Size = new Size(140, 26), Margin = new Padding(3, 1, 3, 1), UseMnemonic = false };
            b.Click += (_, _) => StartRecording(action);
            keyButtons[a] = b;
            var note = new Label { AutoSize = true, ForeColor = Color.Firebrick, MaximumSize = new Size(200, 0), Margin = new Padding(3, 6, 3, 3), UseMnemonic = false };
            keyNotes[a] = note;
            Row(KeyActions.Title(a), b, note);
        }
        Note(KeyCombo.RecordHint);
        Note(IntelNote);
        Row("", MakeButton("Reset to Defaults", ResetKeys));
    }

    /// <summary>Shows which keys were refused, each with why: another app has it, or a key above uses it.</summary>
    public void ShowRefused(IReadOnlyList<KeyAction> refused)
    {
        var combos = app.Settings.Combos();
        foreach (var a in KeyActions.All) keyNotes[a].Text = KeyRecorder.Refusal(a, combos, refused);
    }

    void StartRecording(KeyAction a)
    {
        StopRecording();
        recording = a;
        keyButtons[a].Text = PressKeys;
        keyNotes[a].Text = "";
        app.PauseKeys();
    }

    /// <summary>Every key press while recording comes here first (also Alt combinations, which Windows sends as
    /// system keys), and none reaches the buttons or the window.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (recording is not { } a) return base.ProcessCmdKey(ref msg, keyData);
        var win = Down(VK_LWIN) || Down(VK_RWIN);
        var r = KeyRecorder.Press((uint)(keyData & Keys.KeyCode), keyData.HasFlag(Keys.Control), keyData.HasFlag(Keys.Alt),
            keyData.HasFlag(Keys.Shift), win);
        switch (r.Kind)
        {
            case KeyRecorder.Kind.Cancel:
                StopRecording();
                break;
            case KeyRecorder.Kind.Refused:
                keyNotes[a].Text = r.Message;
                break;
            case KeyRecorder.Kind.Recorded:
                Record(a, r.Combo!);
                break;
        }
        return true;
    }

    /// <summary>The recorder's result, for a key press that did not come through the keyboard (the self-check).</summary>
    internal void Record(KeyAction a, KeyCombo combo)
    {
        var cur = app.Settings.Clone();
        cur.Keys[a] = combo.Canonical;
        app.Apply(cur);
        recording = null;
        ShowRefused(app.ApplyKeys());   // registers the keys again, with the new combo
        SyncKeyTitles();
    }

    void StopRecording()
    {
        if (recording is not null)
        {
            recording = null;
            ShowRefused(app.ApplyKeys());   // registers the keys again, with any new combo
        }
        SyncKeyTitles();
    }

    /// <summary>The note next to an action's key, for the self-check.</summary>
    internal string KeyNote(KeyAction a) => keyNotes[a].Text;

    internal void ResetKeys()
    {
        StopRecording();
        var cur = app.Settings.Clone();
        cur.Keys = new(PresenterSettings.DefaultKeys);
        app.Apply(cur);
        ShowRefused(app.ApplyKeys());
        SyncKeyTitles();
    }

    void SyncKeyTitles()
    {
        var s = app.Settings;
        foreach (var a in KeyActions.All) keyButtons[a].Text = s.Combo(a).Display;
        SetPaceTips(s);
    }

    const int VK_LWIN = 0x5B, VK_RWIN = 0x5C;

    static bool Down(int vk) => (GetKeyState(vk) & 0x8000) != 0;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetKeyState(int vk);
}
