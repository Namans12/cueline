using System.Globalization;
using Cueline.Core;

namespace Cueline.Speech;

/// <summary>
/// Follow my voice (VoiceMode.swift) with Vosk, offline: starts and stops speech and keeps the strip's mode in
/// step with it. Any failure puts the strip back in steady pace with the reason in its pill for about 8 s.
/// </summary>
sealed class VoskVoice : IVoiceMode
{
    readonly IStripPage page;
    readonly Func<string?> storedLocale;
    readonly SpeechRunner speech;
    bool on;
    bool pageVoice;           // the page's mode, from its position messages
    bool pagePlaying = true;  // in voice mode: listening, not paused
    bool playAfterRestore;    // the page restarted while Ask held steady pace paused

    public VoskVoice(IStripPage page, Func<string?> storedLocale)
    {
        this.page = page;
        this.storedLocale = storedLocale;
        speech = new SpeechRunner(page);
        speech.Status += Status;
    }

    public bool On
    {
        get => on;
        private set
        {
            if (on == value) return;
            on = value;
            Changed?.Invoke();
        }
    }

    public event Action? Changed;

    /// <summary>Offline languages only: the bundled model's.</summary>
    public IReadOnlyList<string> Languages => SpeechModel.Languages;
    public IReadOnlyList<string> OfflineLanguages() => Languages;

    /// <summary>The language in use: the one chosen in Settings while it is offline, else the default.</summary>
    public string Language => SpeechLanguage.Resolve(storedLocale(), CultureInfo.CurrentUICulture.Name, Languages);

    public void Choose(bool voice)
    {
        if (voice == On) return;
        On = voice;
        page.SetStatus("");
        if (voice) StartSpeech();
        else
        {
            speech.Stop();
            page.Send("setMode", "steady");
        }
    }

    /// <summary>Settings changed the speech language: listen again (in the one offline language there is).</summary>
    public void LanguageChanged() { if (On) StartSpeech(); }

    /// <summary>The page started again and is in steady pace: put voice mode back, paused if it was, so the
    /// microphone stays off until the user resumes.</summary>
    public void PageStarted()
    {
        if (!On) return;
        speech.ClearTranscript();
        page.Send("setMode", "voice", !pagePlaying);
        page.Send("speechReset");
    }

    /// <summary>A new script: the transcript starts again, so earlier words never count against it.</summary>
    public void ScriptLoaded() { if (On) speech.ClearTranscript(); }

    /// <summary>In voice mode, pausing closes the microphone and resuming opens it.</summary>
    public void PagePosition(string? mode, bool? playing)
    {
        if (mode is null) return;
        pageVoice = mode == "voice";
        if (!pageVoice || playing is not { } p) return;
        pagePlaying = p;
        if (On) speech.SetPaused(!p);
    }

    public void AskEndedByRestart(AskRunningMode was)
    {
        if (was == AskRunningMode.Voice) pagePlaying = true;   // PageStarted sends it
        else playAfterRestore = true;
    }

    public void ScriptRestored()
    {
        if (!playAfterRestore) return;
        playAfterRestore = false;
        if (!pageVoice) page.Send("play");
    }

    void StartSpeech()
    {
        Log.Write("speech: starting (" + Language + ", offline)");
        speech.Start(paused: pageVoice && !pagePlaying);
    }

    void Status(VoiceStatus st)
    {
        if (!On) return;
        if (st.IsFailure)
        {
            On = false;
            page.Send("setMode", "steady");
            page.SetStatus(st.Message, 8);   // also cleared by pausing or resuming
            return;
        }
        if (st == VoiceStatus.GettingReady) { page.SetStatus(st.Message); return; }
        // Listening. Entering voice mode (setMode starts it listening): old words never count.
        page.Send("setMode", "voice");
        page.Send("speechReset");
        page.SetStatus("");
    }

    public void Dispose()
    {
        speech.Status -= Status;
        speech.Dispose();
    }
}
