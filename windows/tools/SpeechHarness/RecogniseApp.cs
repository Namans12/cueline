using System.Diagnostics;
using Cueline.Core;
using Cueline.Speech;

namespace SpeechHarness;

/// <summary>
/// `--engine app`: the app's own recogniser session (windows/Cueline/Speech/VoskSession.cs, compiled in here) and
/// its result rules (Cueline.Core VoskResults), fed the WAV in the 100 ms chunks the app's microphone delivers,
/// paced to real time, instead of the microphone. Each result is stamped like the Vosk path: the wall-clock audio
/// time it arrived, and the audio fed so far.
/// </summary>
public static class RecogniseApp
{
    static Vosk.Model? model;
    static string? modelPath;
    static double modelLoadSeconds;

    public static (List<Ev> Events, Dictionary<string, object> Info) Run(string wav, Options o)
    {
        if (model == null || modelPath != o.Model)
        {
            var sw = Stopwatch.StartNew();
            model = VoskSession.LoadModel(o.Model);
            modelLoadSeconds = sw.Elapsed.TotalSeconds;
            modelPath = o.Model;
        }
        var paced = new PacedWave(wav);
        if (paced.Format.SamplesPerSecond != VoskSession.Rate) throw new InvalidDataException("--engine app needs --hz 16000");
        using var session = new VoskSession(model);
        var events = new List<Ev>();
        var chunk = new byte[VoskSession.Rate * 2 / 10];   // WaveIn.ChunkBytes: 100 ms
        var cpu = new CpuMeter();
        void Add(Heard? h)
        {
            if (h is not { } x) return;
            events.Add(new Ev(x.Final ? "final" : "hyp", Math.Round(paced.Elapsed, 3), x.Text, Math.Round(x.AudioSeconds, 3), null, null));
        }
        int n;
        while ((n = paced.Read(chunk, 0, chunk.Length)) > 0) Add(session.Feed(chunk, n));
        Add(session.Finish());

        var info = new Dictionary<string, object>
        {
            ["engine"] = "app",
            ["recogniser"] = "Cueline's VoskSession (Vosk 0.3.38, " + Path.GetFileName(o.Model.TrimEnd('\\', '/')) + ")",
            ["input"] = "the app's session code, 100 ms chunks paced to real time, free dictation",
            ["audioFormat"] = $"{VoskSession.Rate} Hz, 16-bit, 1 ch",
            ["modelLoadSeconds"] = Math.Round(modelLoadSeconds, 2),
        };
        cpu.Report(info);
        return (events, info);
    }
}
