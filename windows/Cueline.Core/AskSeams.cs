namespace Cueline.Core;

/// <summary>What Ask needs from the app: the strip's page, the voice mode, the settings and a clock.</summary>
public interface IAskHost
{
    void Send(string fn, params object?[] args);
    void SetStatus(string text, double? clearAfter);
    /// <summary>Pause and resume the strip through the page's pause and play, never its toggle.</summary>
    void Pause();
    void Resume();
    /// <summary>The page started again while Ask held the strip paused: it must come back as it was before.</summary>
    void EndedByRestart(AskRunningMode was);
    /// <summary>The strip takes the keyboard, for the follow-up field only; false when it is hidden.</summary>
    bool BeginTyping();
    /// <summary>The keyboard goes back to the window that had it. `hiding`: the strip is hidden next.</summary>
    void EndTyping(bool hiding);
    PresenterSettings Settings { get; }
    void Apply(PresenterSettings s);
    /// <summary>Seconds on a steady clock.</summary>
    double Now { get; }
    /// <summary>Reads a picked Claude chat's recent conversation, off the UI thread, and gives it to `then` on it; null when
    /// there is none.</summary>
    void ReadChat(string id, Action<string?> then);
    /// <summary>The call's chat (AskController.CallChat) is another one, or none.</summary>
    void ChatChanged();
    /// <summary>Keep listening went on or off, or stopped or started hearing (AskController.LiveOn, LiveHearing).</summary>
    void LiveChanged();
    /// <summary>One picture of the screen under the pointer, without Cueline's windows, given to `then` on the UI thread; null
    /// when none could be taken.</summary>
    void TakePicture(Action<ScreenShot?> then);
    /// <summary>Writes a recap file, off the UI thread, and says on it why it could not (null: it is saved).</summary>
    void SaveRecap(string folder, string title, DateTime at, string markdown, Action<string?> then);
    /// <summary>Runs `action` once after `seconds`, on the same thread; disposing it first stops that.</summary>
    IDisposable After(double seconds, Action action);
}

/// <summary>What hears the call. Everything is called and raised on the UI thread.</summary>
public interface IAskEars
{
    event Action<AskTranscript>? Updated;
    event Action<string>? Noted;
    /// <summary>The call's audio is coming in (true), or could not be opened or kept (false).</summary>
    event Action<bool>? CallHeard;
    /// <summary>The call is heard, or is still being opened.</summary>
    bool HearsCall { get; }
    void Start(Hearing hearing);
    /// <summary>The caller icon closes the microphone at once and forgets what it heard.</summary>
    void SetHearing(Hearing hearing);
    /// <summary>Goes on listening with a new, empty transcript, in which the microphone counts again.</summary>
    void Fresh();
    /// <summary>Stops listening and gives what was heard, which never changes afterwards.</summary>
    AskTranscript Stop();
}

/// <summary>Runs the user's own assistant. `events` is called on the UI thread, and never after Cancel.</summary>
public interface IAskRunner
{
    void Ask(AssistantAsk ask, Action<ClaudeEvent> events);
    void Cancel();
}
