using Cueline.Core;

namespace Cueline;

/// <summary>The Script, Playback, Look and Speech sections of the Settings window (SettingsSections.swift). Every
/// control does what its tray menu item does, through the same PresenterApp calls.</summary>
sealed partial class SettingsWindow
{
    // Script and Playback controls, kept in step with the strip by SyncState.
    readonly Label scriptName = new()
    {
        AutoSize = false, AutoEllipsis = true, Size = new Size(330, 22), TextAlign = ContentAlignment.MiddleLeft,
        UseMnemonic = false, Margin = new Padding(3, 6, 3, 6),
    };
    readonly Button recentButton = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(200, 0), UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
    readonly ContextMenuStrip recentMenu = new() { ShowImageMargin = false };
    List<LastScript> recentScripts = [];
    readonly RadioButton steady = new() { AutoSize = true, Text = PanelState.Modes[0], Margin = new Padding(3, 4, 14, 4) };
    readonly RadioButton followVoice = new() { AutoSize = true, Text = PanelState.Modes[1], Margin = new Padding(3, 4, 3, 4) };
    readonly Label paceValue = new() { AutoSize = false, Size = new Size(130, 22), TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(3, 5, 3, 3) };
    readonly List<Button> paceButtons = [];
    readonly Button pauseButton = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(110, 0) };
    readonly Button stripButton = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(110, 0) };
    readonly Dictionary<string, (TrackBar Bar, Label Value, Func<double, string> Format)> sliders = [];
    readonly ComboBox look = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    readonly ComboBox language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    List<string> languageIds = [];

    // ---- Script ----

    void BuildScript()
    {
        Section("Script");
        scriptName.Font = new Font(Font, FontStyle.Bold);
        Row("Showing", scriptName);
        Row("", Line(MakeButton("Open Script...", () => BeginInvoke(app.OpenScriptFromSettings)), MakeButton("Paste Script", app.PasteScript)));
        Row("", Line(MakeButton("Copy AI Prompt", app.CopyPrompt)));
        recentButton.Click += (_, _) => recentMenu.Show(recentButton, new Point(0, recentButton.Height));
        Row("Recent", recentButton);
    }

    void SyncScript(PanelState st)
    {
        scriptName.Text = st.ScriptTitle;
        tips.SetToolTip(scriptName, st.ScriptTitle);
        FillRecents(app.Settings.Recents);
    }

    /// <summary>Up to 5, newest first, as the tray lists them.</summary>
    void FillRecents(List<LastScript> list)
    {
        if (list.SequenceEqual(recentScripts) && recentMenu.Items.Count == list.Count && list.Count > 0) return;
        recentScripts = [.. list];
        TrayMenu.Clear(recentMenu.Items);
        foreach (var r in recentScripts)
        {
            var script = r;
            recentMenu.Items.Add(new ToolStripMenuItem(r.Name.Replace("&", "&&"), null, (_, _) => app.OpenRecent(script)));
        }
        recentButton.Text = list.Count == 0 ? "No recent scripts" : "Recent Scripts...";
        recentButton.Enabled = list.Count > 0;
    }

    // ---- Playback ----

    void BuildPlayback()
    {
        var s = app.Settings;
        Section("Playback");
        steady.CheckedChanged += ModeChosen;
        followVoice.CheckedChanged += ModeChosen;
        Row("Mode", Line(steady, followVoice));

        var slower = MakeButton("−", app.Slower);
        var faster = MakeButton("+", app.Faster);
        foreach (var b in new[] { slower, faster })
        {
            b.AutoSize = false;
            b.Padding = Padding.Empty;
            b.Size = new Size(34, 26);
        }
        slower.AccessibleName = "Slower";
        faster.AccessibleName = "Faster";
        paceButtons.AddRange([slower, faster]);
        Row("Pace", Line(slower, paceValue, faster));
        SetPaceTips(s);

        pauseButton.Click += (_, _) => app.Toggle();
        stripButton.Click += (_, _) => app.ShowHide();
        Row("", Line(pauseButton, stripButton));
        Row("Default pace", Slider("wpm", PresenterSettings.WpmMin, PresenterSettings.WpmMax, s.DefaultWpm,
            v => $"{v} wpm", (v, st) => st.DefaultWpm = v));
    }

    void SetPaceTips(PresenterSettings s)
    {
        tips.SetToolTip(paceButtons[0], $"Slower   {s.Combo(KeyAction.Slower).Display}");
        tips.SetToolTip(paceButtons[1], $"Faster   {s.Combo(KeyAction.Faster).Display}");
    }

    void SyncPlayback(PanelState st)
    {
        steady.Checked = st.ModeIndex == 0;
        followVoice.Checked = st.ModeIndex == 1;
        paceValue.Text = st.PaceText;
        foreach (var b in paceButtons) b.Enabled = st.PaceEnabled;
        pauseButton.Text = st.PauseTitle;
        pauseButton.Enabled = st.StripUsable;
        stripButton.Text = st.StripTitle;
        stripButton.Enabled = st.StripUsable;
    }

    void ModeChosen(object? sender, EventArgs e)
    {
        if (syncing || sender is not RadioButton { Checked: true } r) return;
        app.SetMode(r == followVoice);
        SyncState();   // the mode may not change (voice not available); show what is in use
    }

    // ---- Look ----

    void BuildLook()
    {
        var s = app.Settings;
        Section("Look");
        look.Items.AddRange(["Paper", "Glass"]);
        look.SelectedIndex = s.Theme == "glass" ? 1 : 0;
        look.SelectedIndexChanged += (_, _) =>
        {
            if (syncing) return;
            var cur = app.Settings.Clone();
            cur.Theme = look.SelectedIndex == 1 ? "glass" : "paper";
            app.Apply(cur);
            SetSlider("opacity", (int)Math.Round(app.Settings.LookOpacity * 100));   // each look keeps its own value
        };
        Row("Look", look);
        // The background of the look in use; the words always stay solid.
        Row("Opacity", Slider("opacity", (int)(PresenterSettings.OpacityMin * 100), (int)(PresenterSettings.OpacityMax * 100),
            (int)Math.Round(s.LookOpacity * 100), v => $"{v}%", (v, st) => st.LookOpacity = v / 100.0));
        Row("Text size", Slider("size", (int)PresenterSettings.TextSizeMin, (int)PresenterSettings.TextSizeMax,
            (int)Math.Round(s.TextSize), v => $"{v} pt", (v, st) => st.TextSize = v));
    }

    /// <summary>The strip's look pill switches the look too: show the one in use and its opacity.</summary>
    void SyncLook()
    {
        look.SelectedIndex = app.Settings.Theme == "glass" ? 1 : 0;
        SetSlider("opacity", (int)Math.Round(app.Settings.LookOpacity * 100));
    }

    /// <summary>The look and opacity on show (for the windows check).</summary>
    internal string LookShown => $"{look.SelectedItem} {sliders["opacity"].Value.Text}";

    /// <summary>A slider with its value beside it. Moving it applies the change at once, through PresenterApp.Apply
    /// (which clamps and saves).</summary>
    Control Slider(string id, int lo, int hi, int value, Func<int, string> format, Action<int, PresenterSettings> apply)
    {
        var bar = new TrackBar
        {
            Minimum = lo, Maximum = hi, Value = Math.Clamp(value, lo, hi), TickStyle = TickStyle.None,
            AutoSize = false, Size = new Size(220, 30), SmallChange = 1, LargeChange = 5, Margin = new Padding(0, 3, 0, 0),
        };
        var label = new Label { AutoSize = false, Size = new Size(70, 22), Text = format(bar.Value), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3, 5, 3, 3) };
        sliders[id] = (bar, label, v => format((int)v));
        bar.ValueChanged += (_, _) =>
        {
            label.Text = format(bar.Value);
            if (syncing) return;
            var cur = app.Settings.Clone();
            apply(bar.Value, cur);
            app.Apply(cur);
        };
        return Line(bar, label);
    }

    /// <summary>Moves a slider to show a value, without applying it.</summary>
    void SetSlider(string id, int value)
    {
        var (bar, label, format) = sliders[id];
        var was = syncing;   // SyncState may be under way
        syncing = true;
        try { bar.Value = Math.Clamp(value, bar.Minimum, bar.Maximum); }
        finally { syncing = was; }
        label.Text = format(bar.Value);
    }

    // ---- Speech ----

    /// <summary>Only languages this PC recognises offline, by name, with the one in use selected.</summary>
    void BuildSpeech()
    {
        Section("Speech");
        var offline = app.SpeechLanguages();
        var named = SpeechLanguage.Named(offline);
        if (named.Count == 0)
        {
            language.Items.Add("No offline speech on this PC");
            language.SelectedIndex = 0;
            language.Enabled = false;
        }
        else
        {
            languageIds = named.Select(n => n.Id).ToList();
            foreach (var n in named) language.Items.Add(n.Name);
            language.SelectedIndex = Math.Max(0, languageIds.IndexOf(app.SpeechLanguageInUse(offline)));
        }
        language.SelectedIndexChanged += (_, _) =>
        {
            if (language.SelectedIndex < 0 || language.SelectedIndex >= languageIds.Count) return;
            var cur = app.Settings.Clone();
            cur.SpeechLocale = languageIds[language.SelectedIndex];
            if (cur.SpeechLocale != app.Settings.SpeechLocale) app.Apply(cur);
        };
        Row("Speech language", language);
        Note("Speech is recognised on this PC only.");
    }
}
