using System.Diagnostics;
using Cueline.Core;

namespace Cueline.Speech;

/// <summary>
/// `Cueline.exe --speech-check [file]`: what Follow my voice would use on this PC. The model, whether libvosk loads
/// it, the microphone privacy switches, the default microphone and whether it opens (opened and closed at once:
/// nothing is recorded). Exits 0 when voice mode is ready.
/// </summary>
static class SpeechCheck
{
    public static int Run(string? outFile)
    {
        var lines = new List<string> { "Cueline speech check (offline: audio never leaves this PC)" };
        var ready = true;
        void Add(bool ok, string name, string value)
        {
            lines.Add($"{(ok ? "ok  " : "FAIL")} {name}: {value}");
            ready &= ok;
        }

        var (filesOk, loads) = Files(Add);
        Add(true, "speech languages", string.Join(", ", SpeechModel.Languages) + " (the bundled model's)");

        var access = AudioDevices.Access();
        Add(access == MicrophoneAccess.Allowed, "microphone access", access switch
        {
            MicrophoneAccess.Allowed => "allowed",
            MicrophoneAccess.OffForDevice => "off for this device (Windows Settings, Privacy & security, Microphone)",
            MicrophoneAccess.OffForApps => "off for apps (Windows Settings, Privacy & security, Microphone)",
            _ => "off for desktop apps (Windows Settings, Privacy & security, Microphone)",
        });
        var name = AudioDevices.DefaultMicrophoneName();
        var devices = WaveIn.DeviceCount;
        Add(name is not null, "default microphone", $"{name ?? "none"} ({devices} recording device(s))");

        int result;
        using (var mic = new WaveIn()) result = mic.Open();   // closed at once, never started
        var problem = MicrophoneProblem.Status(result, access, devices);
        Add(problem is null, "microphone opens", result == 0
            ? "yes (16 kHz mono 16-bit through the wave mapper; closed at once, nothing recorded)"
            : $"no (winmm {result}): {problem?.Message}");

        lines.Add(ready ? "speech-check: ready" : "speech-check: not ready"
            + (filesOk && loads ? "" : $" ({VoiceStatus.SpeechMissing.Message})")
            + (problem is { } p ? $" ({p.Message})" : ""));
        SelfCheck.Report(lines, outFile);
        return ready ? 0 : 1;
    }

    /// <summary>The model's files and whether libvosk loads it. Also used by --self-check.</summary>
    public static (bool FilesOk, bool Loads) Files(Action<bool, string, string> add)
    {
        var folder = SpeechFiles.ModelFolder;
        var missing = SpeechModel.Missing(folder);
        add(missing.Count == 0, "speech model", missing.Count == 0
            ? $"{folder} (found, {SpeechModel.Files.Count} files)"
            : $"{folder} (missing: {string.Join(", ", missing.Take(4))}{(missing.Count > 4 ? ", ..." : "")})");
        if (missing.Count > 0)
        {
            add(false, "libvosk", "not tried (no model)");
            return (false, false);
        }
        try
        {
            var sw = Stopwatch.StartNew();
            using var model = VoskSession.LoadModel(folder);
            var load = sw.Elapsed.TotalSeconds;
            using var s = new VoskSession(model);   // a recogniser too, as voice mode makes
            var silence = new byte[WaveIn.ChunkBytes];
            s.Feed(silence, silence.Length);
            var dll = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
                .FirstOrDefault(m => string.Equals(m.ModuleName, "libvosk.dll", StringComparison.OrdinalIgnoreCase))?.FileName;
            add(true, "libvosk", $"loaded ({dll ?? "path unknown"}), model loads in {load:0.00} s, a recogniser runs");
            return (true, true);
        }
        catch (Exception e)
        {
            add(false, "libvosk", $"not loaded ({e.GetType().Name}: {e.Message})");
            return (true, false);
        }
    }
}
