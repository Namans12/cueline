using Cueline.Core;
using Vosk;

namespace Cueline.Speech;

/// <summary>The model beside Cueline.exe, loaded once off the UI thread and kept while the app runs.</summary>
static class SpeechFiles
{
    static Task<Model>? loading;

    public static string ModelFolder => SpeechModel.PathIn(AppContext.BaseDirectory);

    public static bool Loaded => loading is { IsCompletedSuccessfully: true };

    /// <summary>The model. A load that failed is tried again on the next call. Call from one thread.</summary>
    public static Task<Model> Model()
    {
        if (loading is null || loading.IsFaulted || loading.IsCanceled) loading = Task.Run(Load);
        return loading;
    }

    static Model Load()
    {
        var missing = SpeechModel.Missing(ModelFolder);
        if (missing.Count > 0) throw new FileNotFoundException($"speech model incomplete at {ModelFolder}: {string.Join(", ", missing)}");
        var model = VoskSession.LoadModel(ModelFolder);
        try { using var works = new VoskSession(model); }   // a damaged graph only shows here
        catch
        {
            model.Dispose();
            throw;
        }
        return model;
    }
}

/// <summary>
/// One listening run on its own background thread, which owns the audio (the default microphone, or for Ask the call:
/// CallAudio) and the recogniser: it makes a new recogniser (before any audio, as its first chunks are slow), opens
/// the audio, feeds it 100 ms at a time and posts what it hears to the UI thread. Stop closes the audio and drops the
/// recogniser.
/// Every post carries this run, so the UI thread can ignore a run it has already replaced.
/// </summary>
sealed class SpeechPump
{
    public interface IListener
    {
        /// <summary>Audio is coming in.</summary>
        void Started(SpeechPump run);
        /// <summary>The audio did not open or start: winmm's result for the microphone.</summary>
        void OpenFailed(SpeechPump run, int mmResult);
        /// <summary>The audio stopped coming (a microphone unplugged, or the driver stopped).</summary>
        void Stalled(SpeechPump run);
        /// <summary>The recogniser failed.</summary>
        void Broke(SpeechPump run, Exception e);
        /// <summary>Something heard, in the transcript numbered `epoch` (see Clear).</summary>
        void Heard(SpeechPump run, int epoch, Heard heard);
    }

    const int StallMs = 3000;

    readonly Model model;
    readonly IListener listener;
    readonly SynchronizationContext ui;
    readonly Func<IAudioSource> source;
    readonly ManualResetEvent stop = new(false);
    readonly Thread thread;
    volatile int epoch;

    public SpeechPump(Model model, int epoch, IListener listener, SynchronizationContext ui, Func<IAudioSource>? source = null)
    {
        this.source = source ?? (() => new WaveIn());
        this.model = model;
        this.epoch = epoch;
        this.listener = listener;
        this.ui = ui;
        thread = new Thread(Run) { IsBackground = true, Name = "Cueline speech" };
    }

    public void Start() => thread.Start();

    /// <summary>A new transcript numbered `epoch`: the recogniser forgets what it heard before its next chunk.</summary>
    public void Clear(int epoch) => this.epoch = epoch;

    /// <summary>Closes the microphone soon (within one chunk) and ends the run. Results still on their way to the
    /// UI thread carry this run, so they are ignored there.</summary>
    public void Stop() => stop.Set();

    /// <summary>Waits for the microphone to be closed (at quit).</summary>
    public bool Join(int ms) => thread.Join(ms);

    /// <summary>Never throws: once the UI loop has ended (Cueline is quitting) a post is refused, and the run stops
    /// instead of throwing out of its catch and ending the process.</summary>
    void Post(Action<IListener> a)
    {
        try { ui.Post(_ => a(listener), null); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.InvalidAsynchronousStateException)
        {
            stop.Set();
        }
    }

    void Run()
    {
        VoskSession? session = null;
        IAudioSource? audio = null;
        try
        {
            session = new VoskSession(model);
            if (stop.WaitOne(0)) return;
            audio = source();
            var r = audio.Open();
            if (r == 0 && !stop.WaitOne(0)) r = audio.Start();
            if (r != 0)
            {
                Post(l => l.OpenFailed(this, r));
                return;
            }
            if (stop.WaitOne(0)) return;
            Post(l => l.Started(this));

            var chunk = new byte[WaveIn.ChunkBytes];
            var heardIn = epoch;
            while (true)
            {
                var n = audio.Read(chunk, StallMs, stop);
                if (n < 0) break;
                if (n == 0)
                {
                    Post(l => l.Stalled(this));
                    break;
                }
                var e = epoch;
                if (e != heardIn) { session.Reset(); heardIn = e; }
                var at = heardIn;   // the lambda runs later, on the UI thread
                if (session.Feed(chunk, n) is { } h) Post(l => l.Heard(this, at, h));
            }
            audio.Dispose();   // the microphone goes off before the last words are settled
            audio = null;
            var final = heardIn;
            if (session.Finish() is { } last) Post(l => l.Heard(this, final, last));
        }
        catch (Exception e)
        {
            Post(l => l.Broke(this, e));
        }
        finally
        {
            audio?.Dispose();
            session?.Dispose();
        }
    }
}
