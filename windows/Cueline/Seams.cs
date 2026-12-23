using Cueline.Core;

namespace Cueline;

/// <summary>The strip's page, as the voice mode and the Settings window talk to it.</summary>
public interface IStripPage
{
    /// <summary>Calls `presenter.fn(args)` in the page (Bridge.Call), in order with every other call.</summary>
    void Send(string fn, params object?[] args);
    /// <summary>The one way to set the pill's status. Every call cancels a pending timed clear; `clearAfter`
    /// (seconds) clears this message later.</summary>
    void SetStatus(string text, double? clearAfter = null);
}

/// <summary>
/// Follow my voice (VoiceMode.swift). The app calls these at the same points the Mac's AppDelegate does; the
/// implementation drives the page through IStripPage (`setMode`, `speech`, `speechReset`, `setStatus`) and raises
/// Changed when On changes. Made by PresenterParts.Voice.
/// </summary>
public interface IVoiceMode : IDisposable
{
    /// <summary>The user chose Follow my voice and it has not failed since (the tray's Mode).</summary>
    bool On { get; }
    event Action? Changed;
    /// <summary>The Mode menu: true for Follow my voice, false for Steady pace.</summary>
    void Choose(bool voice);
    /// <summary>Settings changed the speech language.</summary>
    void LanguageChanged();
    /// <summary>The languages this PC can recognise offline, as culture names ("en-US"), for the Settings Speech
    /// list. Empty when there are none. Called on the UI thread when Settings opens, so keep it quick.</summary>
    IReadOnlyList<string> OfflineLanguages();
    /// <summary>The page started (at launch or after a restart) and is in steady pace.</summary>
    void PageStarted();
    /// <summary>A new script is in the strip.</summary>
    void ScriptLoaded();
    /// <summary>Every position message: the page's mode ("steady" or "voice") and whether it plays.</summary>
    void PagePosition(string? mode, bool? playing);
    /// <summary>The page started again while Ask held the strip paused: it comes back as it was before the Ask, voice
    /// mode listening, steady pace playing once the script is back at its line (ScriptRestored).</summary>
    void AskEndedByRestart(AskRunningMode was);
    /// <summary>The page's script is back at its line after a start (or the page shows the sample).</summary>
    void ScriptRestored();
}

/// <summary>
/// The Settings window (SettingsWindow.swift): a control panel in step with the strip. It reads and changes
/// everything through PresenterApp (Settings, Apply, State, the actions, Changed) and calls
/// PresenterApp.SettingsClosed when it closes so focus goes back to the app that was in front. Made by
/// PresenterParts.Settings.
/// </summary>
public interface ISettingsWindow : IDisposable
{
    bool IsOpen { get; }
    /// <summary>Show it above the strip, or bring it to the front if it is open.</summary>
    void Show();
    /// <summary>Close it without handing focus back (Open Script from Settings does that itself).</summary>
    void Close();
    /// <summary>Show which keys the system refused.</summary>
    void ShowRefused(IReadOnlyList<KeyAction> refused);
}

/// <summary>Global keys (HotKeys.swift) through RegisterHotKey. Made by PresenterParts.HotKeys with the action
/// to run when a key goes down (true) or, for Ask only, comes up (false).</summary>
public interface IHotKeys : IDisposable
{
    /// <summary>Replaces all registered keys. Returns the actions whose combo was refused.</summary>
    IReadOnlyList<KeyAction> Register(IReadOnlyDictionary<KeyAction, KeyCombo> keys);
    void UnregisterAll();
}

/// <summary>
/// Where the parts other agents build plug in. Program.cs uses Default; replace a factory there (or in Default)
/// when the real Settings window, hot keys or voice mode exists.
/// </summary>
public sealed record PresenterParts(
    Func<IStripPage, Func<string?>, IVoiceMode> Voice,
    Func<PresenterApp, ISettingsWindow> Settings,
    Func<Action<KeyAction, bool>, IHotKeys> HotKeys,
    Func<IAskEars> Ears,
    Func<IAskRunner> Assistant)
{
    public static PresenterParts Default { get; } = new(
        (page, locale) => new Speech.VoskVoice(page, locale),
        app => new SettingsWindow(app),
        fire => new HotKeys(fire),
        () => new Ask.AskListener(),
        () => new Ask.AssistantRunner(SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext()));
}

/// <summary>Until speech is built: Follow my voice says so in the pill and the strip stays in steady pace.</summary>
sealed class SteadyOnlyVoice(IStripPage page) : IVoiceMode
{
    public const string NotReady = "Follow my voice is not ready yet.";
    public bool On => false;
    public event Action? Changed { add { } remove { } }
    public void Choose(bool voice)
    {
        if (voice) page.SetStatus(NotReady, 8);
        else page.SetStatus("");
        page.Send("setMode", "steady");
    }
    public void LanguageChanged() { }
    /// <summary>A stand-in until the voice mode lists its own: English (US), the language the speech starts with.</summary>
    public IReadOnlyList<string> OfflineLanguages() => ["en-US"];
    public void PageStarted() { }
    public void ScriptLoaded() { }
    public void PagePosition(string? mode, bool? playing) { }
    public void AskEndedByRestart(AskRunningMode was) { }
    public void ScriptRestored() { }
    public void Dispose() { }
}

/// <summary>Until the Settings window is built: opening it says so in the pill.</summary>
sealed class NoSettingsWindow(PresenterApp app) : ISettingsWindow
{
    public const string NotReady = "Settings is not ready yet. Use the tray menu.";
    public bool IsOpen => false;
    public void Show() => app.SetStatus(NotReady, 4);
    public void Close() { }
    public void ShowRefused(IReadOnlyList<KeyAction> refused) { }
    public void Dispose() { }
}

/// <summary>Until global keys are built: nothing is registered, so nothing is refused.</summary>
sealed class NoHotKeys : IHotKeys
{
    public IReadOnlyList<KeyAction> Register(IReadOnlyDictionary<KeyAction, KeyCombo> keys) => [];
    public void UnregisterAll() { }
    public void Dispose() { }
}
