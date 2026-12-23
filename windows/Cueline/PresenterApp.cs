using Cueline.Core;
using Cueline.Native;
using Cueline.Strip;
using Cueline.Windows;

namespace Cueline;

/// <summary>
/// The app (AppDelegate.swift): owns the settings, the strip (window, input, page), the page session, the tray,
/// the voice mode, the hot keys and the Settings window, and is the one place their actions go through. The
/// Settings window and the tray follow it through State and Changed.
/// </summary>
public sealed partial class PresenterApp : IStripPage, IDisposable
{
    readonly PresenterParts parts;
    readonly PageSession session;
    readonly StripWindow window = new();
    readonly StripInput input;
    readonly StripWeb web;
    readonly StripTyping typing;
    readonly TopmostKeeper keeper;
    readonly ForegroundTracker front = new();
    readonly IVoiceMode voice;
    readonly IHotKeys hotKeys;
    readonly TrayMenu tray;
    readonly System.Windows.Forms.Timer statusClear = new();
    PresenterSettings settings = SettingsFile.Load();
    ISettingsWindow? settingsWindow;

    /// <summary>Why the strip cannot be hidden from screen capture (and so is never shown); null when it can.</summary>
    public string? CaptureProblem { get; private set; }
    /// <summary>False once the strip can never be shown in this run.</summary>
    public bool StripUsable { get; private set; } = true;
    /// <summary>The keys the system refused at the last registration.</summary>
    public IReadOnlyList<KeyAction> RefusedKeys { get; private set; } = [];

    /// <summary>Something the Settings window or the tray shows has changed.</summary>
    public event Action? Changed;

    public PresenterApp(PresenterParts parts)
    {
        this.parts = parts;
        session = new PageSession(() => settings);
        input = new StripInput(window, () => settings.TextSize);
        web = new StripWeb(window);
        typing = new StripTyping(window, web, input);
        typing.Lost += () => ask?.CloseTyping();
        keeper = new TopmostKeeper(() => window.IsHandleCreated ? window.Handle : IntPtr.Zero);
        voice = parts.Voice(this, () => settings.SpeechLocale);
        voice.Changed += RaiseChanged;
        ears = parts.Ears();
        ask = new AskController(this, ears, parts.Assistant(), parts.Assistant());
        hotKeys = parts.HotKeys(KeyPressed);
        tray = new TrayMenu(this);
        tray.MenuOpen += open => keeper.Held = open;
        statusClear.Tick += (_, _) => { statusClear.Stop(); Send("setStatus", ""); };
        WatchDisplays();
        WatchSystem();
    }

    // ---- state ----

    /// <summary>The settings in use. Change them with Apply, never in place.</summary>
    public PresenterSettings Settings => settings;

    public PanelState State => new(settings.LastScript?.Name, voice.On, session.PagePlaying, session.PageFactor,
        window.IsShown, StripUsable);

    public bool SettingsOpen => settingsWindow?.IsOpen ?? false;

    internal StripWindow Window => window;
    internal StripWeb Web => web;
    internal PageSession Session => session;
    internal TrayMenu Tray => tray;

    void RaiseChanged() => Changed?.Invoke();

    // ---- start ----

    /// <summary>Makes the strip, hides it from capture (or refuses to show it), loads the page and shows it.</summary>
    public async Task StartAsync(bool show = true, Rectangle? frame = null)
    {
        var at = frame ?? InitialFrame();
        window.Bounds = at;   // made on its monitor, at its DPI
        _ = window.Handle;
        window.SetFrame(at);
        CaptureProblem = CaptureGuard.Exclude(window.Handle);
        CaptureGuard.WatchOurWindows();
        if (CaptureProblem is not null)
        {
            Log.Write("strip not shown: " + CaptureProblem);
            StripUsable = false;
        }

        input.Click += (x, y) => Send("clickAt", x, y);
        input.FrameChanged += SaveFrame;
        window.ScaleChanged += SaveFrame;
        window.DropStarted += DropHint;
        window.FileDropped += Dropped;
        web.Message += json => Run(session.Message(json));
        web.Died += () => Run(session.Died(Environment.TickCount64 / 1000.0));
        web.Unusable += (problem, why) => GiveUp(why, problem);

        if (SettingsFile.Unusable())
        {
            Log.Write("the settings file could not be read; it is kept as settings.json.bad at the next save");
            SetStatus(SettingsFile.NotReadMessage, 12);
        }
        RefusedKeys = hotKeys.Register(settings.Combos());
        ApplyLook();
        if (show) tray.Show();
        await web.StartAsync();
        if (StripUsable && show) window.ShowStrip();
        if (CaptureProblem is not null && show) window.BeginInvoke(() => Tell(CaptureProblem));
    }

    Rectangle InitialFrame()
    {
        var areas = Screen.AllScreens.Select(s => ToRect(s.WorkingArea)).ToList();
        var primary = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var valid = Geometry.ValidFrame(settings.Frame, areas);
        var scale = Win32.ScaleAt(valid is { } v ? FromRect(v) : primary.Bounds);
        return FromRect(Geometry.InitialFrame(settings.Frame, areas, ToRect(primary.WorkingArea), settings.TextSize, scale, settings.FrameScale));
    }

    // ---- actions ----

    /// <summary>A global key. Only Ask and the screen key care when it comes up: a press is decided then, and a hold cancels.</summary>
    void KeyPressed(KeyAction a, bool down)
    {
        if (a is not (KeyAction.Ask or KeyAction.AskScreen)) { if (down) Perform(a); }
        else if (down) ask.KeyDown();
        else if (a == KeyAction.Ask) ask.KeyUp();
        else ask.ScreenKeyUp();
    }

    /// <summary>A key, the tray or Settings: pause or resume, a line back or forward, slower, faster, show or hide, Ask.</summary>
    public void Perform(KeyAction a)
    {
        switch (a)
        {
            case KeyAction.ShowHide:
                ShowHide();
                break;
            case KeyAction.Ask:
                ask.Press();
                break;
            case KeyAction.History:
                ask.HistoryKey();
                break;
            case KeyAction.AskScreen:
                ask.ScreenPress();
                break;
            case KeyAction.Type:
                ask.OpenTyping();
                break;
            default:
                Send(KeyActions.Name(a));
                break;
        }
    }

    public void Toggle() => Perform(KeyAction.Toggle);
    public void Back() => Perform(KeyAction.Back);
    public void Forward() => Perform(KeyAction.Forward);
    public void Slower() => Perform(KeyAction.Slower);
    public void Faster() => Perform(KeyAction.Faster);

    public void ShowHide()
    {
        if (window.IsShown)
        {
            ask.CloseTyping(hiding: true);
            window.HideStrip();
        }
        else if (StripUsable) window.ShowStrip();
        RaiseChanged();
    }

    /// <summary>The Mode choice: true for Follow my voice, false for Steady pace.</summary>
    public void SetMode(bool followVoice) => voice.Choose(followVoice);

    /// <summary>Loads a script (Open, Paste, a drop, a recent); it is recorded once the page has it.</summary>
    public void Load(string name, string text) => Run(session.Load(name, text));

    public void OpenRecent(LastScript s) => Load(s.Name, s.Text);

    /// <summary>Reads a script file and loads it, or says in the pill why it cannot.</summary>
    public void LoadFile(string path)
    {
        try
        {
            var f = ScriptFile.Read(path, RtfText.ToText);
            Load(f.Name, f.Text);
        }
        catch (ScriptFileException e)
        {
            Log.Write("script read failed");
            SetStatus(e.Message);
        }
    }

    /// <summary>Applies changed settings live: the minimum height (top edge fixed), the look, the page and the
    /// voice language. Saved at once.</summary>
    public void Apply(PresenterSettings changed)
    {
        var old = settings;
        settings = changed.Clamped();
        Save();
        if (old.TextSize != settings.TextSize)
            window.SetFrame(FromRect(Geometry.FitMinHeight(ToRect(window.Bounds), settings.TextSize, window.DpiScale)));
        var lookChanged = settings.LookDiffers(old);
        if (lookChanged) ApplyLook();
        if (old.SpeechLocale != settings.SpeechLocale) voice.LanguageChanged();
        if (old.AskKeepListening != settings.AskKeepListening) ask.KeepListeningSwitched();
        if (old.ScreenKeyOn != settings.ScreenKeyOn) settingsWindow?.ShowRefused(ApplyKeys());
        ConfigurePage();
        RaiseChanged();
    }

    /// <summary>Registers the keys in Settings again. Returns the refused ones.</summary>
    public IReadOnlyList<KeyAction> ApplyKeys()
    {
        RefusedKeys = hotKeys.Register(settings.Combos());
        return RefusedKeys;
    }

    /// <summary>While Settings records a new key, the current ones must not fire.</summary>
    public void PauseKeys() => hotKeys.UnregisterAll();

    public void Quit()
    {
        Save();
        Dispose();
        Cueline.Ask.ScreenFile.Sweep(Cueline.Ask.AssistantCli.Folder);
        Application.Exit();
    }

    // ---- the page ----

    public void Send(string fn, params object?[] args) => _ = web.Run(Bridge.Call(fn, args));

    /// <summary>A message from while the page was starting, shown once it is ready.</summary>
    (string Text, double? ClearAfter)? early;

    void ShowEarlyStatus()
    {
        if (early is not { } e) return;
        early = null;
        SetStatus(e.Text, e.ClearAfter);
    }

    public void SetStatus(string text, double? clearAfter = null)
    {
        statusClear.Stop();
        if (session.Phase == PagePhase.WaitingForSample) early = (text, clearAfter);   // the page cannot show it yet
        Send("setStatus", text);
        if (clearAfter is not { } t) return;
        statusClear.Interval = Math.Max(1, (int)(t * 1000));
        statusClear.Start();
    }

    void ConfigurePage() => Send("configure", settings.PageConfig());

    /// <summary>The Mac puts a real blur behind Glass (fading below 85%). Not on Windows: the system backdrop
    /// (DWMWA_SYSTEMBACKDROP_TYPE) cannot fade with the opacity, and neither it nor the blur-behind accent is clipped
    /// to the page's rounded card (both were tried and showed square corners), so Glass is see-through without
    /// blur. The page draws both looks; nothing to do here.</summary>
    void ApplyLook() { }

    // ---- memory ----

    /// <summary>The self-check runs the real app but must never write the user's settings.</summary>
    internal bool DryRun { get; init; }

    void Save()
    {
        if (DryRun) return;
        try { SettingsFile.Save(settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("settings not saved: " + e.Message); }
    }

    /// <summary>After a drag, a resize or a move to another monitor, once the page is past its start-up sample.</summary>
    void SaveFrame()
    {
        if (!session.SavesFrame) return;
        settings.Frame = Geometry.Store(ToRect(window.Bounds));
        settings.FrameScale = window.DpiScale;
        Save();
    }

    static RectD ToRect(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);
    static Rectangle FromRect(RectD r) =>
        new((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));

    public void Dispose()
    {
        StopWatchingDisplays();
        StopWatchingSystem();
        plugin?.Dispose();
        ask.Quit();   // stops listening and ends a running Claude Code
        (ears as IDisposable)?.Dispose();
        statusClear.Dispose();
        tray.Dispose();
        keeper.Dispose();
        front.Dispose();
        hotKeys.Dispose();
        voice.Dispose();
        settingsWindow?.Dispose();
        web.Dispose();
        window.Dispose();
    }
}
