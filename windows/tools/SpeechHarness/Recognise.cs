using System.Globalization;
using System.Speech.Recognition;

namespace SpeechHarness;

/// One recogniser result. T: the audio time (seconds) by which it was available. EnginePos: the recogniser's
/// audio position when the event was handled (Vosk: the audio fed so far). ResultStart/ResultEnd: the result's own
/// audio span, when given. Words: each word's audio span, when the engine gives them (Vosk; SAPI partials do not).
public record Ev(string Kind, double T, string Text, double EnginePos, double? ResultStart, double? ResultEnd,
    List<WordSpan>? Words = null);

public record WordSpan(string W, double S, double E);

/// SAPI dictation on this PC only: System.Speech's in-process SpeechRecognitionEngine, never the shared recogniser
/// and never Windows.Media.SpeechRecognition (which uses an online service).
public static class Recognise
{
    public const string RecogniserId = "MS-1033-80-DESK";

    /// SAPI settings read back after setup, for the report.
    static readonly string[] SettingNames = { "ResponseSpeed", "ComplexResponseSpeed", "AdaptationOn",
        "PersistedBackgroundAdaptation", "HighConfidenceThreshold", "NormalConfidenceThreshold", "LowConfidenceThreshold" };

    public static (List<Ev> Events, Dictionary<string, object> Info) Run(string wav, Options o)
    {
        var ri = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Id == RecogniserId)
                 ?? SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.Name == "en-US")
                 ?? throw new InvalidOperationException("No offline en-US SAPI recogniser on this PC.");
        using var eng = new SpeechRecognitionEngine(ri);
        eng.LoadGrammar(new DictationGrammar());
        // Never adapt the user's speech profile to synthetic speech.
        Try(() => eng.UpdateRecognizerSetting("AdaptationOn", 0));
        Try(() => eng.UpdateRecognizerSetting("PersistedBackgroundAdaptation", 0));
        if (o.EndSilenceMs is int es) eng.EndSilenceTimeout = TimeSpan.FromMilliseconds(es);
        if (o.EndSilenceAmbiguousMs is int ea) eng.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(ea);
        if (o.BabbleMs is int bb) eng.BabbleTimeout = TimeSpan.FromMilliseconds(bb);

        PacedWave? paced = null;
        if (o.FileInput) eng.SetInputToWaveFile(wav);
        else { paced = new PacedWave(wav); eng.SetInputToAudioStream(paced, paced.Format); }

        var events = new List<Ev>();
        var done = new ManualResetEventSlim();
        var cpu = new CpuMeter();
        void Add(string kind, RecognitionResult? r)
        {
            double enginePos = eng.RecognizerAudioPosition.TotalSeconds;
            double? s = null, e = null;
            if (r?.Audio != null)
            {
                s = r.Audio.AudioPosition.TotalSeconds;
                e = (r.Audio.AudioPosition + r.Audio.Duration).TotalSeconds;
            }
            // Real time: the wall clock is the audio time. A wave file runs ahead of real time, so the best
            // available stand-in is where the recogniser had got to (it can only be later, never earlier).
            double t = paced != null ? paced.Elapsed : enginePos;
            lock (events) events.Add(new Ev(kind, R(t), r?.Text ?? "", R(enginePos), N(s), N(e)));
        }
        eng.SpeechHypothesized += (_, e) => Add("hyp", e.Result);
        eng.SpeechRecognized += (_, e) => Add("final", e.Result);
        eng.SpeechRecognitionRejected += (_, e) => Add("rejected", e.Result);
        string? ended = null;
        eng.RecognizeCompleted += (_, e) => { ended = e.Error?.ToString() ?? (e.Cancelled ? "cancelled" : "ok"); done.Set(); };
        eng.RecognizeAsync(RecognizeMode.Multiple);
        done.Wait(TimeSpan.FromMinutes(10));

        var info = new Dictionary<string, object>
        {
            ["engine"] = "sapi",
            ["recogniser"] = ri.Id,
            ["ended"] = ended ?? "timed out",
            ["culture"] = ri.Culture.Name,
            ["input"] = o.FileInput ? "SetInputToWaveFile" : "SetInputToAudioStream, paced to real time",
            ["audioFormat"] = eng.AudioFormat is { } f ? $"{f.SamplesPerSecond} Hz, {f.BitsPerSample}-bit, {f.ChannelCount} ch" : "?",
            ["endSilenceTimeoutMs"] = eng.EndSilenceTimeout.TotalMilliseconds,
            ["endSilenceTimeoutAmbiguousMs"] = eng.EndSilenceTimeoutAmbiguous.TotalMilliseconds,
            ["babbleTimeoutMs"] = eng.BabbleTimeout.TotalMilliseconds,
            ["initialSilenceTimeoutMs"] = eng.InitialSilenceTimeout.TotalMilliseconds,
        };
        cpu.Report(info);
        foreach (var n in SettingNames)
        {
            try { info[n] = eng.QueryRecognizerSetting(n); } catch (Exception ex) { info[n] = "n/a: " + ex.GetType().Name; }
        }
        if (paced != null)
        {
            lock (paced.Reads)
                info["readBytes"] = paced.Reads.GroupBy(x => x).OrderByDescending(g => g.Count())
                    .Select(g => $"{g.Key} x{g.Count()}").Take(4).ToList();
            lock (paced.Seeks) info["seeks"] = paced.Seeks.Take(10).ToList();
        }
        lock (events) return (events.OrderBy(x => x.T).ToList(), info);
    }

    static void Try(Action a) { try { a(); } catch { /* setting not supported by this engine */ } }
    static double R(double v) => Math.Round(v, 3);
    static double? N(double? v) => v is double d ? R(d) : null;
}
