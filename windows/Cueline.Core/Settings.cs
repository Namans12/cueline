namespace Cueline.Core;

/// <summary>A script the strip showed, with the line it was on.</summary>
public sealed record LastScript(string Name, string Text, int Line);

/// <summary>
/// Everything Cueline remembers. Port of PresenterSettings in Settings.swift: the same JSON fields, defaults and
/// clamps (see SettingsJson for the file format). A class, so the app holds one and edits it; Clone gives the
/// copy Swift's value type gave for free.
/// </summary>
public sealed class PresenterSettings : IEquatable<PresenterSettings>
{
    /// <summary>No longer used (the strip's height is set by dragging); kept so old settings still decode.</summary>
    public int Visible { get; set; } = 3;
    /// <summary>The strip's look: "paper" (Paper, the default) or "glass".</summary>
    public string Theme { get; set; } = "paper";
    public static IReadOnlyList<string> Themes { get; } = ["paper", "glass"];
    public double TextSize { get; set; } = 28;
    /// <summary>Each look's background opacity, 10% to 100%: Glass uses Opacity, Paper PaperOpacity.</summary>
    public double Opacity { get; set; } = 0.85;
    public double PaperOpacity { get; set; } = 0.97;
    public int DefaultWpm { get; set; } = 150;
    public double Factor { get; set; } = 1.0;
    /// <summary>Stored key strings by action. A string that does not parse stays stored; Combo falls back.</summary>
    public Dictionary<KeyAction, string> Keys { get; set; } = new(DefaultKeys);
    public string? SpeechLocale { get; set; }
    /// <summary>Who Ask listens to, and which model answers: "haiku" (Faster) or "sonnet" (Smarter), whichever assistant it is.</summary>
    public Hearing AskHearing { get; set; } = Hearing.CallerAndMe;
    public string AskModel { get; set; } = ClaudeLaunch.Faster;
    /// <summary>The kind of call, and the presenter's own words, sent with every Ask.</summary>
    public AskMode AskMode { get; set; }
    public string AskInstructions { get; set; } = "";
    /// <summary>Whose command line answers Ask.</summary>
    public Assistant AskAssistant { get; set; } = Assistant.Claude;
    /// <summary>Keep each call as a chat of the assistant's, and continue a picked chat itself, not in a copy.</summary>
    public bool AskSaveChats { get; set; }
    public bool AskChatInPlace { get; set; }
    /// <summary>The chat picked to continue, for each assistant that has one.</summary>
    public Dictionary<Assistant, ChatRef> AskChats { get; set; } = [];
    public ChatRef? PickedChat => AskChats.GetValueOrDefault(AskAssistant);
    /// <summary>From the call's first Ask on, Ask goes on listening. Off until the user turns it on.</summary>
    public bool AskKeepListening { get; set; }
    /// <summary>Ask can send one picture of the screen, with the screen key only. Off until the user turns it on.</summary>
    public bool AskIncludeScreen { get; set; }
    /// <summary>The screen key is in use: the switch is on and the assistant can take a picture.</summary>
    public bool ScreenKeyOn => AskIncludeScreen && AskAssistant.AcceptsImage();
    /// <summary>Where recaps are saved as files; null (no file) until the user picks a folder.</summary>
    public string? AskRecapFolder { get; set; }
    /// <summary>The strip's frame: x, y, width, height in Windows screen coordinates (y down).</summary>
    public double[]? Frame { get; set; }
    /// <summary>The display scale (1.5 for 150%) of the monitor when Frame was saved; null in files from before 0.2.3.
    /// Windows only: the Mac's frame is in points.</summary>
    public double? FrameScale { get; set; }
    public LastScript? LastScript { get; set; }
    public List<LastScript> Recents { get; set; } = [];

    public const int MaxRecents = 5;
    public const double OpacityMin = 0.1, OpacityMax = 1.0;
    public const double TextSizeMin = 18, TextSizeMax = 48;
    public const int WpmMin = 100, WpmMax = 200;
    public const double FactorMin = 0.8, FactorMax = 1.5;
    public const int VisibleMin = 2, VisibleMax = 5;

    public static IReadOnlyDictionary<KeyAction, string> DefaultKeys { get; } = new Dictionary<KeyAction, string>
    {
        [KeyAction.Toggle] = "ctrl+alt+space", [KeyAction.Back] = "ctrl+alt+up", [KeyAction.Forward] = "ctrl+alt+down",
        [KeyAction.Slower] = "ctrl+alt+left", [KeyAction.Faster] = "ctrl+alt+right", [KeyAction.ShowHide] = "ctrl+alt+h",
        [KeyAction.Ask] = "ctrl+alt+a", [KeyAction.History] = "ctrl+alt+r", [KeyAction.Type] = "ctrl+alt+t",
        [KeyAction.AskScreen] = "ctrl+alt+s",
    };

    /// <summary>Settings from the file's text, field by field, with the clamps applied. Never throws: a broken
    /// file or field gives the defaults for what it broke.</summary>
    public static PresenterSettings Load(string json) => SettingsJson.Decode(json).Clamped();

    public string ToJson() => SettingsJson.Encode(this);

    /// <summary>The clamps Swift's load applies, on a copy.</summary>
    public PresenterSettings Clamped()
    {
        var s = Clone();
        s.Visible = Math.Clamp(s.Visible, VisibleMin, VisibleMax);
        s.Factor = ClampFactor(s.Factor);
        s.Opacity = ClampOpacity(s.Opacity);
        s.PaperOpacity = ClampOpacity(s.PaperOpacity);
        s.TextSize = double.IsFinite(s.TextSize) ? Math.Clamp(s.TextSize, TextSizeMin, TextSizeMax) : 28;
        s.DefaultWpm = Math.Clamp(s.DefaultWpm, WpmMin, WpmMax);
        if (!Themes.Contains(s.Theme)) s.Theme = "paper";
        if (s.AskModel != ClaudeLaunch.Smarter) s.AskModel = ClaudeLaunch.Faster;
        s.AskInstructions = Cut.Head(s.AskInstructions, AskPrompt.CustomLimit);
        return s;
    }

    public static double ClampOpacity(double v) => double.IsFinite(v) ? Math.Clamp(v, OpacityMin, OpacityMax) : 1;

    /// <summary>The steady pace factor the page reports, kept within 80% to 150%.</summary>
    public static double ClampFactor(double v) => double.IsFinite(v) ? Math.Clamp(v, FactorMin, FactorMax) : 1;

    /// <summary>The recent list with `script` first, any earlier entry of the same name removed, at most 5 kept.</summary>
    public List<LastScript> AddingRecent(LastScript script) =>
        new[] { script }.Concat(Recents.Where(r => r.Name != script.Name)).Take(MaxRecents).ToList();

    /// <summary>The strip's look pill: Paper becomes Glass and Glass becomes Paper (each keeps its own opacity).</summary>
    public void SwitchLook() => Theme = Theme == "glass" ? "paper" : "glass";

    /// <summary>The opacity of the look in use; setting it changes only that look's value.</summary>
    public double LookOpacity
    {
        get => Theme == "glass" ? Opacity : PaperOpacity;
        set { if (Theme == "glass") Opacity = value; else PaperOpacity = value; }
    }

    /// <summary>True when the look (which look, or either look's opacity) differs, so the strip's backdrop must be
    /// redrawn.</summary>
    public bool LookDiffers(PresenterSettings o) => Theme != o.Theme || Opacity != o.Opacity || PaperOpacity != o.PaperOpacity;

    /// <summary>Glass's real blur behind the page (the Mac's; Windows draws none, see PresenterApp.ApplyLook): full at
    /// the default opacity (0.85) and above. Below it the blur fades just enough that what shows through both it and
    /// the page's tint, (1 - blur) x (1 - opacity), grows evenly: 1.2 x (0.85 - opacity), 90% at 10%.</summary>
    public double GlassBlurAlpha => Opacity < 0.85 ? Math.Clamp(1 - 1.2 * (0.85 - Opacity) / (1 - Opacity), 0, 1) : 1;

    /// <summary>The combo for an action; an unparseable stored string falls back to the default.</summary>
    public KeyCombo Combo(KeyAction action) =>
        Keys.TryGetValue(action, out var s) && KeyCombo.Parse(s) is { } c ? c : KeyCombo.Parse(DefaultKeys[action])!;

    /// <summary>Every action's combo, for registering: the screen key only while it is in use.</summary>
    public Dictionary<KeyAction, KeyCombo> Combos() => KeyActions.All.Where(a => a != KeyAction.AskScreen || ScreenKeyOn).ToDictionary(a => a, Combo);

    /// <summary>What `presenter.configure` takes.</summary>
    public Dictionary<string, object> PageConfig() => new()
    {
        ["theme"] = Theme, ["textSize"] = TextSize, ["opacity"] = Opacity, ["paperOpacity"] = PaperOpacity, ["defaultWpm"] = DefaultWpm,
        ["ask"] = new Dictionary<string, object> { ["available"] = true, ["hearing"] = AskHearing.Name(), ["presets"] = true, ["history"] = true, ["typing"] = true },
    };

    public PresenterSettings Clone()
    {
        var s = (PresenterSettings)MemberwiseClone();
        s.Keys = new(Keys);
        s.AskChats = new(AskChats);
        s.Frame = Frame?.ToArray();
        s.Recents = [.. Recents];
        return s;
    }

    public bool Equals(PresenterSettings? o) =>
        o is not null && Visible == o.Visible && Theme == o.Theme && TextSize == o.TextSize && Opacity == o.Opacity &&
        PaperOpacity == o.PaperOpacity && DefaultWpm == o.DefaultWpm && Factor == o.Factor &&
        Keys.Count == o.Keys.Count && Keys.All(k => o.Keys.TryGetValue(k.Key, out var v) && v == k.Value) &&
        SpeechLocale == o.SpeechLocale && AskHearing == o.AskHearing && AskModel == o.AskModel && AskMode == o.AskMode && AskInstructions == o.AskInstructions && AskRecapFolder == o.AskRecapFolder && AskIncludeScreen == o.AskIncludeScreen && AskKeepListening == o.AskKeepListening &&
        AskAssistant == o.AskAssistant && AskSaveChats == o.AskSaveChats && AskChatInPlace == o.AskChatInPlace &&
        AskChats.Count == o.AskChats.Count && AskChats.All(c => o.AskChats.GetValueOrDefault(c.Key) == c.Value) &&
        (Frame ?? []).SequenceEqual(o.Frame ?? []) && (Frame is null) == (o.Frame is null) && FrameScale == o.FrameScale &&
        LastScript == o.LastScript && Recents.SequenceEqual(o.Recents);

    public override bool Equals(object? obj) => Equals(obj as PresenterSettings);
    public override int GetHashCode() => HashCode.Combine(Theme, TextSize, Opacity, PaperOpacity, DefaultWpm, Factor, LastScript);
    public override string ToString() => ToJson();
}
