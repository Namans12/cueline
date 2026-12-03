using System.Diagnostics;
using System.Text.Json;
using Vosk;

namespace SpeechHarness;

/// Vosk (Kaldi) on this PC only, with a local model. The WAV's samples go to a VoskRecognizer in real-time chunks
/// (--chunk-ms, default 100), each once the wall clock reaches its end, as a microphone would deliver them. After
/// each chunk: AcceptWaveform true means an endpoint, so Result() is a final; otherwise PartialResult() is the
/// partial, recorded only when its text changes. Each result is timed by the same wall clock as the SAPI path
/// (audio fed so far plus the time Vosk took), so the two are comparable.
public static class RecogniseVosk
{
    static Model? model;
    static string? modelPath;
    static double modelLoadSeconds;
    static long modelLoadMB, modelLoadWorkingSetMB;

    public static (List<Ev> Events, Dictionary<string, object> Info) Run(string wav, Options o, string? grammarJson)
    {
        if (model == null || modelPath != o.Model)
        {
            Vosk.Vosk.SetLogLevel(-1);   // Kaldi's own log lines off
            var p0 = Process.GetCurrentProcess();
            long before = p0.PrivateMemorySize64, wsBefore = p0.WorkingSet64;
            var sw = Stopwatch.StartNew();
            model = new Model(o.Model);
            modelLoadSeconds = sw.Elapsed.TotalSeconds;
            var p1 = Process.GetCurrentProcess();
            modelLoadMB = (p1.PrivateMemorySize64 - before) / 1048576;   // committed, mostly never touched
            modelLoadWorkingSetMB = (p1.WorkingSet64 - wsBefore) / 1048576;
            modelPath = o.Model;
        }
        var paced = new PacedWave(wav);
        int hz = paced.Format.SamplesPerSecond;
        using var rec = grammarJson == null ? new VoskRecognizer(model, hz) : new VoskRecognizer(model, hz, grammarJson);
        rec.SetWords(true);          // word times on finals: where the final ends, for RunningTranscript.Final
        rec.SetPartialWords(o.PartialWords);   // see README: word times on partials come from the lattice, ~1 s late
        rec.SetMaxAlternatives(0);   // one best text (alternatives change the JSON and do not help the follower)

        var events = new List<Ev>();
        var buf = new byte[hz * 2 * o.ChunkMs / 1000];
        long fed = 0;
        string lastPartial = "";
        var chunkMs = new List<double>();
        var slow = new List<string>();   // chunks over 100 ms: when, and whether a final was being made
        var cpu = new CpuMeter();
        void Add(string kind, string json, string wordsKey, string textKey)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string text = root.TryGetProperty(textKey, out var t) ? t.GetString() ?? "" : "";
            List<WordSpan>? ws = null;
            if (root.TryGetProperty(wordsKey, out var arr) && arr.ValueKind == JsonValueKind.Array)
                ws = arr.EnumerateArray().Select(w => new WordSpan(w.GetProperty("word").GetString() ?? "",
                    R(w.GetProperty("start").GetDouble()), R(w.GetProperty("end").GetDouble()))).ToList();
            if (kind == "hyp")
            {
                if (text == lastPartial) return;   // unchanged: nothing new for the page
                lastPartial = text;
                if (text.Length == 0) return;      // cleared after a final: the final already said it
            }
            else lastPartial = "";
            if (kind == "final" && text.Length == 0) return;   // silence only
            double audio = fed / (hz * 2.0);
            events.Add(new Ev(kind, R(paced.Elapsed), text, R(audio),
                ws is { Count: > 0 } ? ws[0].S : null, ws is { Count: > 0 } ? ws[^1].E : null, ws));
        }
        int n;
        while ((n = paced.Read(buf, 0, buf.Length)) > 0)
        {
            fed += n;
            var sw = Stopwatch.StartNew();
            bool endpoint = rec.AcceptWaveform(buf, n);
            string json = endpoint ? rec.Result() : rec.PartialResult();
            chunkMs.Add(sw.Elapsed.TotalMilliseconds);
            if (sw.Elapsed.TotalMilliseconds > 100)
                slow.Add($"{sw.Elapsed.TotalMilliseconds:0} ms at {fed / (hz * 2.0):0.0} s{(endpoint ? " (final)" : "")}");
            if (endpoint) Add("final", json, "result", "text");
            else Add("hyp", json, "partial_result", "partial");
        }
        Add("final", rec.FinalResult(), "result", "text");

        var info = new Dictionary<string, object>
        {
            ["engine"] = "vosk",
            ["recogniser"] = "Vosk 0.3.38, " + Path.GetFileName(o.Model.TrimEnd('\\', '/')),
            ["input"] = $"Vosk, {o.ChunkMs} ms chunks paced to real time" + (grammarJson != null ? ", script grammar" : ", free dictation") + (o.PartialWords ? ", partial words" : ""),
            ["audioFormat"] = $"{hz} Hz, 16-bit, 1 ch",
            ["modelLoadSeconds"] = Math.Round(modelLoadSeconds, 2),
            ["modelLoadPrivateMB"] = modelLoadMB,
            ["modelLoadWorkingSetMB"] = modelLoadWorkingSetMB,
            ["chunkProcessingMs"] = new { median = R(Pct(chunkMs, 0.5)), p90 = R(Pct(chunkMs, 0.9)), max = R(chunkMs.DefaultIfEmpty().Max()), slow },
        };
        if (grammarJson != null) info["grammar"] = grammarJson;
        cpu.Report(info);
        return (events.OrderBy(x => x.T).ToList(), info);
    }

    /// A script-biased vocabulary: every word of the script's spoken lines plus "[unk]" for anything else (Vosk
    /// joins the listed phrases in any order and number). Not free dictation (an ad-lib's words all become "[unk]"
    /// or a script word), so it is an experiment only.
    public static string ScriptGrammar(IEnumerable<string> scriptLines)
    {
        var words = scriptLines.SelectMany(l => l.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(w => new string(w.Where(c => char.IsLetterOrDigit(c) || c == '\'').ToArray()))
            .Where(w => w.Length > 0).Distinct().OrderBy(w => w).ToList();
        words.Add("[unk]");
        return JsonSerializer.Serialize(words);
    }

    static double Pct(List<double> a, double p)
    {
        if (a.Count == 0) return 0;
        var s = a.OrderBy(x => x).ToList();
        return s[Math.Min(s.Count - 1, (int)Math.Ceiling(p * s.Count) - 1)];
    }

    static double R(double v) => Math.Round(v, 3);
}
