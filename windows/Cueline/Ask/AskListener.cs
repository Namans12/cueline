using System.Diagnostics;
using Cueline.Core;
using Cueline.Speech;
using Vosk;

namespace Cueline.Ask;

/// <summary>
/// What Ask hears while it listens (AskListener.swift): the call (CallAudio, "Them") and, with the mic icon only, the
/// microphone ("Me"), each with its own recogniser. Every word stays on this PC and in memory. A microphone or output
/// device that changes is opened again and the words so far stay. Call everything on the UI thread.
/// </summary>
sealed class AskListener : IAskEars, SpeechPump.IListener, IDisposable
{
    const string NoCall = "Can't hear the call", NoCallUsingMic = "Can't hear the call, using your microphone";

    /// <summary>One speaker: the run that hears them now, and their words since Start.</summary>
    sealed class Side(Func<IAudioSource> source)
    {
        public readonly Func<IAudioSource> Source = source;
        public SpeechPump? Pump;
        public RunningTranscript Run = new(int.MaxValue);
        public AskRunning Words = new();
        public RestartBudget Reopens = new(limit: 3, window: 5);

        public void Forget()
        {
            Run = new(int.MaxValue);
            Words = new();
            Reopens = new(limit: 3, window: 5);
        }
    }

    public event Action<AskTranscript>? Updated;
    public event Action<string>? Noted;
    public event Action<bool>? CallHeard;

    readonly SynchronizationContext ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer micLater = new() { Interval = 700 };   // Windows sends a few messages for one plug
    readonly System.Windows.Forms.Timer callLater = new() { Interval = 700 };
    readonly Side them, me;
    AskTranscript transcript = new();
    Model? model;
    IDisposable? micWatch, callWatch;
    Hearing hearing;
    double startedAt;
    int generation;
    int epoch;         // the transcript the recognisers write: words of an earlier one are not taken (Fresh)
    bool running;
    bool micDropped;   // switched to the caller icon while listening: no microphone until the next start

    /// <summary>The call's audio now (for --hear-check).</summary>
    internal CallAudio? Call { get; private set; }
    internal bool MicOpen => me.Pump is not null;
    public bool HearsCall => running && (them.Pump is not null || model is null);

    public AskListener()
    {
        them = new Side(() => Call = new CallAudio());
        me = new Side(() => new WaveIn());
        micLater.Tick += (_, _) =>
        {
            micLater.Stop();
            if (!running || micDropped || hearing != Hearing.CallerAndMe) return;
            if (me.Pump is null) Open(me);   // it was gone, and another is there now
            else if (!Reopen(me, "the default microphone changed")) Lost(me, 0);
        };
        callLater.Tick += (_, _) =>
        {
            callLater.Stop();
            if (them.Pump is not null && !Reopen(them, "the default output device changed")) Lost(them, 0);
        };
    }

    public async void Start(Hearing hearing)
    {
        Stop();
        var gen = ++generation;
        this.hearing = hearing;
        transcript = new AskTranscript();
        them.Forget();
        me.Forget();
        micDropped = false;
        running = true;
        startedAt = clock.Elapsed.TotalSeconds;
        var loaded = SpeechFiles.Loaded;
        if (!loaded) Noted?.Invoke(VoiceStatus.GettingReady.Message);
        try { model = await SpeechFiles.Model(); }
        catch (Exception e)
        {
            Log.Write("ask: speech files: " + e.GetType().Name + ": " + e.Message);
            if (gen != generation) return;
            Noted?.Invoke(VoiceStatus.SpeechMissing.Message);
            CallHeard?.Invoke(false);
            return;
        }
        if (gen != generation) return;   // stopped, or started again, while it loaded
        if (!loaded) Noted?.Invoke("");
        Open(them);
        if (this.hearing == Hearing.CallerAndMe) OpenMic();
    }

    public void SetHearing(Hearing h)
    {
        if (h == hearing) return;
        hearing = h;
        if (!running) return;
        if (h == Hearing.CallerAndMe)
        {
            if (!micDropped && model is not null) OpenMic();   // still loading: Start opens it
            return;
        }
        micDropped = true;
        CloseMic();
        me.Forget();
        transcript.DropMe();
        Updated?.Invoke(transcript);
    }

    public void Fresh()
    {
        if (!running) return;
        epoch++;
        transcript = new AskTranscript();
        them.Forget();
        me.Forget();
        them.Pump?.Clear(epoch);
        me.Pump?.Clear(epoch);
        micDropped = false;
        startedAt = clock.Elapsed.TotalSeconds;
    }

    public AskTranscript Stop()
    {
        generation++;
        running = false;
        CloseMic();
        callLater.Stop();
        callWatch?.Dispose();
        callWatch = null;
        them.Pump?.Stop();
        them.Pump = null;
        return transcript;
    }

    // ---- the two runs ----

    void Open(Side side)
    {
        side.Pump = new SpeechPump(model!, epoch, this, ui, side.Source);
        side.Pump.Start();
    }

    /// <summary>Opens the microphone, only while the mic icon is chosen.</summary>
    void OpenMic()
    {
        if (me.Pump is not null) return;
        if (AudioDevices.Access() != MicrophoneAccess.Allowed) { Noted?.Invoke(VoiceStatus.NeedsMicrophone.Message); return; }
        micWatch ??= Watch(micLater, () => micWatch is not null, output: false);
        Open(me);
    }

    /// <summary>Starts `later` when the default device changes, while `wanted`.</summary>
    IDisposable? Watch(System.Windows.Forms.Timer later, Func<bool> wanted, bool output)
    {
        try { return AudioDevices.Watch(() => ui.Post(_ => { if (wanted()) { later.Stop(); later.Start(); } }, null), output); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidCastException)
        {
            Log.Write("ask: cannot watch the audio device: " + e.Message);
            return null;
        }
    }

    void CloseMic()
    {
        micLater.Stop();
        micWatch?.Dispose();
        micWatch = null;
        me.Pump?.Stop();
        me.Pump = null;
    }

    /// <summary>Listens on with a new recogniser, keeping the words so far; false when it keeps happening.</summary>
    bool Reopen(Side side, string why)
    {
        side.Pump?.Stop();
        side.Pump = null;
        if (!side.Reopens.Allow(clock.Elapsed.TotalSeconds)) return false;
        Log.Write("ask: listening again: " + why);
        side.Words.Restart();
        side.Run = new(int.MaxValue);
        Open(side);
        return true;
    }

    Side? Of(SpeechPump run) => run == them.Pump ? them : run == me.Pump ? me : null;

    void Lost(Side side, int mmResult)
    {
        if (side == me)
        {
            me.Pump?.Stop();   // its watch stays: another microphone may be plugged in
            me.Pump = null;
            // The voice mode's messages end with what to do about Follow my voice, which is not what is wrong here.
            Noted?.Invoke(MicrophoneProblem.Status(mmResult, AudioDevices.Access(), WaveIn.DeviceCount) == VoiceStatus.NeedsMicrophone
                ? VoiceStatus.NeedsMicrophone.Message : "Can't hear your microphone, only the call");
            return;
        }
        them.Pump = null;
        CallHeard?.Invoke(false);
        if (!running) return;   // Keep listening stopped it, to start it again
        Noted?.Invoke(me.Pump is null ? NoCall : NoCallUsingMic);
    }

    // ---- from the pumps (posted to the UI thread) ----

    public void Started(SpeechPump run)
    {
        if (run != them.Pump) return;
        if (Call is { FollowsDevice: true }) callWatch ??= Watch(callLater, () => callWatch is not null, output: true);
        CallHeard?.Invoke(true);
    }

    public void OpenFailed(SpeechPump run, int result)
    {
        if (Of(run) is not { } side) return;
        Log.Write($"ask: {(side == them ? "the call" : "the microphone")} did not open (0x{result:X8})");
        Lost(side, result);
    }

    public void Stalled(SpeechPump run)
    {
        if (Of(run) is { } side && !Reopen(side, side == them ? "the call's audio stopped" : "the microphone stopped sending audio")) Lost(side, 0);
    }

    public void Broke(SpeechPump run, Exception e)
    {
        if (Of(run) is not { } side) return;
        Log.Write("ask: recogniser failed: " + e.GetType().Name + ": " + e.Message);
        Lost(side, 0);
    }

    public void Heard(SpeechPump run, int epoch, Heard heard)
    {
        if (Of(run) is not { } side || epoch != this.epoch) return;
        VoskResults.Apply(VoskResults.WithoutNoise(heard), side.Run);
        side.Words.Update(side.Run.Text);
        transcript.Update(side == them ? Speaker.Them : Speaker.Me, side.Words.Text, clock.Elapsed.TotalSeconds - startedAt);
        Updated?.Invoke(transcript);
    }

    /// <summary>At quit: the call audio and the microphone are closed before the app goes.</summary>
    public void Dispose()
    {
        var last = new[] { them.Pump, me.Pump };
        Stop();
        foreach (var p in last) p?.Join(1000);
        micLater.Dispose();
        callLater.Dispose();
    }
}
