using System.Diagnostics;
using Cueline.Core;
using Microsoft.Win32;
using Vosk;

namespace Cueline.Speech;

/// <summary>
/// Offline speech for the voice mode (Speech.swift): loads the model once, runs the microphone and a recogniser on
/// a background thread (MicrophonePump), and sends the running transcript to the strip at most 10 times a second,
/// with `speechReset` whenever a new recogniser starts. Pausing closes the microphone; resuming opens it with a new
/// recogniser. A new default microphone, or the PC waking, starts it again the same way. Audio never leaves this
/// PC. Call everything on the UI thread.
/// </summary>
sealed class SpeechRunner : MicrophonePump.IListener, IDisposable
{
    /// <summary>GettingReady, Listening (once per Start) or a failure (after which it has stopped).</summary>
    public event Action<VoiceStatus>? Status;

    readonly SynchronizationContext ui;
    readonly RunningTranscript transcript = new();
    readonly SpeechSender sender;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer later = new();   // a restart after a device change or a wake
    readonly RestartBudget budget = new(limit: 5, window: 60);
    MicrophonePump? pump;
    Model? model;
    IDisposable? deviceWatch;
    int generation, epoch;
    bool running, paused, announced, restarting;
    string laterWhy = "";

    public SpeechRunner(IStripPage page)
    {
        ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        sender = new SpeechSender(() => clock.Elapsed.TotalSeconds, After, text => page.Send("speech", text), () => page.Send("speechReset"));
        later.Tick += (_, _) =>
        {
            later.Stop();
            Restart(laterWhy);
        };
    }

    /// <summary>Starts listening (from a stop): `paused` keeps the microphone off until SetPaused(false).</summary>
    public async void Start(bool paused)
    {
        Stop();
        var gen = ++generation;
        running = true;
        this.paused = paused;
        if (AudioDevices.Access() != MicrophoneAccess.Allowed) { Fail(VoiceStatus.NeedsMicrophone); return; }
        if (!SpeechFiles.Loaded) Status?.Invoke(VoiceStatus.GettingReady);
        try
        {
            model = await SpeechFiles.Model();
        }
        catch (Exception e)
        {
            Log.Write("speech files: " + e.GetType().Name + ": " + e.Message);
            if (gen == generation) Fail(VoiceStatus.SpeechMissing);
            return;
        }
        if (gen != generation) return;
        Watch();
        if (this.paused) Announce();
        else StartPump(fromRestart: false);
    }

    /// <summary>Closes the microphone and forgets the transcript. Nothing more is sent.</summary>
    public void Stop()
    {
        generation++;
        running = false;
        paused = false;
        announced = false;
        StopPump();
        sender.Running = false;
        transcript.Clear();
        later.Stop();
        deviceWatch?.Dispose();
        deviceWatch = null;
        SystemEvents.PowerModeChanged -= PowerChanged;
    }

    /// <summary>Pausing closes the microphone (Windows' microphone indicator goes off); resuming opens it again.</summary>
    public void SetPaused(bool p)
    {
        if (!running || p == paused) return;
        paused = p;
        if (model is null) return;   // still loading: Start reads `paused` when it is ready
        if (p) { later.Stop(); StopPump(); }
        else StartPump(fromRestart: false);
    }

    /// <summary>A new transcript from here on (a script was loaded, the page started again).</summary>
    public void ClearTranscript()
    {
        if (!running) return;
        transcript.Clear();
        pump?.Clear(++epoch);
        sender.NewTranscript();
    }

    void StartPump(bool fromRestart)
    {
        StopPump();
        if (AudioDevices.Access() != MicrophoneAccess.Allowed) { Fail(VoiceStatus.NeedsMicrophone); return; }
        restarting = fromRestart;
        transcript.Clear();
        sender.Running = true;
        sender.NewTranscript();   // a new recogniser: a new transcript
        pump = new MicrophonePump(model!, ++epoch, this, ui);
        pump.Start();
    }

    void StopPump()
    {
        pump?.Stop();
        pump = null;
    }

    /// <summary>Listen again with a new recogniser: words from before never count.</summary>
    void Restart(string why)
    {
        if (!running || paused || model is null) return;
        Log.Write("speech: listening again: " + why);
        StartPump(fromRestart: true);
    }

    void RestartLater(string why, int ms)
    {
        if (!running || paused) return;
        laterWhy = why;
        later.Stop();
        later.Interval = ms;
        later.Start();
    }

    void Announce()
    {
        if (announced) return;
        announced = true;
        Status?.Invoke(VoiceStatus.Listening);
    }

    void Fail(VoiceStatus st)
    {
        Log.Write("speech failed: " + st.Message);
        Stop();
        Status?.Invoke(st);
    }

    // ---- the default microphone and sleep ----

    void Watch()
    {
        if (deviceWatch is null)
        {
            try { deviceWatch = AudioDevices.Watch(() => ui.Post(_ => DeviceChanged(), null)); }
            catch (Exception e) { Log.Write("speech: cannot watch the microphone: " + e.Message); }
        }
        SystemEvents.PowerModeChanged -= PowerChanged;
        SystemEvents.PowerModeChanged += PowerChanged;
    }

    /// <summary>Windows sends a few of these for one plug or unplug: listen again once they settle.</summary>
    void DeviceChanged() => RestartLater("the default microphone changed", 700);

    void PowerChanged(object? sender, PowerModeChangedEventArgs e) => ui.Post(_ =>
    {
        if (!running) return;
        if (e.Mode == PowerModes.Suspend) { later.Stop(); StopPump(); }
        else if (e.Mode == PowerModes.Resume) RestartLater("the PC woke", 1500);
    }, null);

    // ---- from the pump (posted to the UI thread) ----

    public void Started(MicrophonePump run)
    {
        if (run != pump) return;
        Announce();
    }

    public void OpenFailed(MicrophonePump run, int mmResult)
    {
        if (run != pump) return;
        pump = null;
        var st = MicrophoneProblem.Status(mmResult, AudioDevices.Access(), WaveIn.DeviceCount) ?? VoiceStatus.CannotListen;
        Log.Write($"speech: the microphone did not open (winmm {mmResult})");
        // Just after a plug, an unplug or a wake the new device may not be ready yet: try again a few times.
        if (restarting && st != VoiceStatus.NeedsMicrophone && budget.Allow(clock.Elapsed.TotalSeconds)) RestartLater("the microphone was not ready", 1000);
        else Fail(st);
    }

    public void Stalled(MicrophonePump run)
    {
        if (run != pump) return;
        pump = null;
        if (budget.Allow(clock.Elapsed.TotalSeconds)) Restart("the microphone stopped sending audio");
        else Fail(VoiceStatus.CannotListen);
    }

    public void Broke(MicrophonePump run, Exception e)
    {
        if (run != pump) return;
        pump = null;
        Log.Write("speech: recogniser failed: " + e.GetType().Name + ": " + e.Message);
        Fail(VoiceStatus.Interrupted);
    }

    public void Heard(MicrophonePump run, int epoch, Heard heard)
    {
        if (run != pump || epoch != this.epoch) return;
        VoskResults.Apply(heard, transcript);
        sender.Queue(transcript.Text);
    }

    /// <summary>For SpeechSender: runs `action` once on this thread after `seconds`.</summary>
    static void After(double seconds, Action action)
    {
        var t = new System.Windows.Forms.Timer { Interval = Math.Max(1, (int)Math.Ceiling(seconds * 1000)) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            t.Dispose();
            action();
        };
        t.Start();
    }

    /// <summary>At quit: the microphone is closed before the app goes.</summary>
    public void Dispose()
    {
        var last = pump;
        Stop();
        last?.Join(1000);
        later.Dispose();
    }
}
