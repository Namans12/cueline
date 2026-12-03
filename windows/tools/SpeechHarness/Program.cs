using System.Text.Encodings.Web;
using System.Text.Json;

namespace SpeechHarness;

public sealed class Options
{
    public string? Out;   // default %TEMP%\cueline-speech-harness (SAPI) or ...-vosk
    public string Engine = "sapi";
    public string Model = "";   // default <repo>\windows\modelsosk-model-small-en-us-0.15
    public int ChunkMs = 100;
    public bool ScriptGrammar, PartialWords;
    public bool FileInput;
    public int Hz = 16000, Rate = -3, GapMs = 450;   // rate -3: David reads at about 155 wpm, a presenter's pace
    public string? Voice;
    public int? EndSilenceMs, EndSilenceAmbiguousMs, BabbleMs;
    public List<string> Says = new();

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException("Missing value after " + a);
            switch (a)
            {
                case "--out": o.Out = Path.GetFullPath(Next()); break;
                case "--file": o.FileInput = true; break;
                case "--engine": o.Engine = Next().ToLowerInvariant(); break;
                case "--model": o.Model = Path.GetFullPath(Next()); break;
                case "--chunk-ms": o.ChunkMs = int.Parse(Next()); break;
                case "--script-grammar": o.ScriptGrammar = true; break;
                case "--partial-words": o.PartialWords = true; break;
                case "--hz": o.Hz = int.Parse(Next()); break;
                case "--rate": o.Rate = int.Parse(Next()); break;
                case "--gap": o.GapMs = int.Parse(Next()); break;
                case "--voice": o.Voice = Next(); break;
                case "--end-silence": o.EndSilenceMs = int.Parse(Next()); break;
                case "--end-silence-ambiguous": o.EndSilenceAmbiguousMs = int.Parse(Next()); break;
                case "--babble": o.BabbleMs = int.Parse(Next()); break;
                default:
                    if (a.StartsWith("--")) throw new ArgumentException("Unknown option " + a);
                    o.Says.Add(Path.GetFullPath(a)); break;
            }
        }
        if (o.Engine is not ("sapi" or "vosk" or "app")) throw new ArgumentException("--engine is sapi, vosk or app");
        if (o.Engine == "sapi" && (o.ScriptGrammar || o.PartialWords || o.Model.Length > 0))
            throw new ArgumentException("--model, --script-grammar and --partial-words are for --engine vosk");
        if (o.Engine != "sapi" && o.FileInput) throw new ArgumentException("--file is for --engine sapi");
        if (o.Engine == "app" && (o.ScriptGrammar || o.PartialWords || o.ChunkMs != 100))
            throw new ArgumentException("--engine app runs the app's own session: no --script-grammar, --partial-words or --chunk-ms");
        o.Out ??= Path.Combine(Path.GetTempPath(), o.Engine == "sapi" ? "cueline-speech-harness" : "cueline-speech-harness-" + o.Engine);
        return o;
    }
}

/// Usage: SpeechHarness [options] [case.say.txt ...]  (default: every *.say.txt in windows/tools/speech-scripts)
/// --engine sapi (default), vosk, or app (the app's own VoskSession). Writes <name>.wav and <name>.json per case into --out (default
/// %TEMP%\cueline-speech-harness, or %TEMP%\cueline-speech-harness-vosk for Vosk).
public static class Program
{
    public static int Main(string[] args)
    {
        Options o;
        try { o = Options.Parse(args); }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 2; }
        string root = FindRepo() ?? throw new InvalidOperationException("Run from inside the cueline repo.");
        if (o.Says.Count == 0)
            o.Says.AddRange(Directory.GetFiles(Path.Combine(root, "windows", "tools", "speech-scripts"), "*.say.txt").OrderBy(x => x));
        if (o.Engine != "sapi" && o.Model.Length == 0)
            o.Model = Path.Combine(root, "windows", "models", "vosk-model-small-en-us-0.15");
        if (o.Engine != "sapi" && !Directory.Exists(o.Model))
        {
            Console.Error.WriteLine("No Vosk model at " + o.Model + " (see windows/tools/README.md).");
            return 2;
        }
        string full = Path.GetFullPath(o.Out!);
        if (full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Write the output outside the repo.");
            return 2;
        }
        Directory.CreateDirectory(o.Out!);

        foreach (var say in o.Says)
        {
            string name = Path.GetFileName(say).Replace(".say.txt", "");
            var (lines, script) = ReadSay(say, root);
            string wav = Path.Combine(o.Out!, name + ".wav");
            var (utts, seconds, voice, scale) = Synth.Make(lines, wav, o.Hz, o.Rate, o.Voice, o.GapMs);
            int nWords = utts.Sum(u => u.Words.Count);
            double wpm = Math.Round(nWords / utts.Sum(u => u.Words.Count > 0 ? u.Words[^1].End - u.Words[0].Start : 0) * 60);
            var started = DateTime.Now;
            var (events, info) = o.Engine == "app" ? RecogniseApp.Run(wav, o)
                : o.Engine == "vosk"
                ? RecogniseVosk.Run(wav, o, o.ScriptGrammar ? RecogniseVosk.ScriptGrammar(lines.Where(l => !l.Item2).Select(l => l.Item1)) : null)
                : Recognise.Run(wav, o);
            var timeline = Timeline.Build(events, finalTakesAll: o.Engine != "sapi");
            info["wallSeconds"] = Math.Round((DateTime.Now - started).TotalSeconds, 1);
            var doc = new
            {
                name, script, voice, rate = o.Rate, wpm, sampleRate = o.Hz, gapMs = o.GapMs, audioSeconds = seconds, synthPositionScale = scale,
                settings = info, utterances = utts, events,
                timeline = timeline.Select(s => s.Reset == true ? (object)new { t = s.T, reset = true } : new { t = s.T, text = s.Text }),
            };
            var json = JsonSerializer.Serialize(doc, new JsonSerializerOptions
            {
                WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            });
            File.WriteAllText(Path.Combine(o.Out!, name + ".json"), json);
            int hyps = events.Count(e => e.Kind == "hyp"), finals = events.Count(e => e.Kind == "final");
            Console.WriteLine($"{name}: {seconds:0.0} s of audio at {wpm} wpm, {hyps} partials, {finals} finals, {timeline.Count - 1} sends -> {Path.Combine(o.Out!, name + ".json")}"
                + $" (CPU {info["cpuPercentOfOneCore"]}% of one core, peak {info["peakWorkingSetMB"]} MB)");
        }
        return 0;
    }

    /// A .say.txt file: one utterance per line, "~ " marks an ad-lib (said, not in the script), "#" lines are
    /// comments, and "# script: <path from the repo root>" names the script (default: <name>.md beside it).
    static (List<(string, bool)> Lines, string Script) ReadSay(string path, string root)
    {
        var lines = new List<(string, bool)>();
        string script = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(path).Replace(".say.txt", ".md"));
        foreach (var raw in File.ReadAllLines(path))
        {
            string l = raw.Trim();
            if (l.StartsWith("# script:")) script = Path.GetFullPath(Path.Combine(root, l[9..].Trim()));
            else if (l.Length == 0 || l.StartsWith("#")) continue;
            else if (l.StartsWith("~")) lines.Add((l[1..].Trim(), true));
            else lines.Add((l, false));
        }
        return (lines, script);
    }

    static string? FindRepo()
    {
        foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "windows", "tools", "speech-scripts"))
                    && File.Exists(Path.Combine(d.FullName, "mac", "web", "follow.js"))) return d.FullName;
        return null;
    }
}
