using System.Text.Json;

namespace Cueline.Core;

/// <summary>One recogniser result the strip can use: a final (the recogniser found the end of a phrase) or the
/// latest partial, with how much audio had been fed when it came.</summary>
public readonly record struct Heard(bool Final, string Text, double AudioSeconds);

/// <summary>
/// Vosk's JSON results as the speech harness measured them (windows/tools/README.md): after AcceptWaveform true,
/// Result() is a final (skipped when empty: silence); otherwise PartialResult() is the partial, used only when its
/// text changed and is not empty. One per recogniser.
/// </summary>
public sealed class VoskResults
{
    string lastPartial = "";

    /// <summary>Result() or FinalResult(): `{"text": "..."}`.</summary>
    public Heard? Endpoint(string json, double audioSeconds)
    {
        lastPartial = "";
        var text = Text(json, "text");
        return text.Length == 0 ? null : new Heard(true, text, audioSeconds);
    }

    /// <summary>PartialResult(): `{"partial": "..."}`.</summary>
    public Heard? Partial(string json, double audioSeconds)
    {
        var text = Text(json, "partial");
        if (text == lastPartial) return null;   // unchanged: nothing new for the page
        lastPartial = text;
        return text.Length == 0 ? null : new Heard(false, text, audioSeconds);   // cleared after a final
    }

    /// <summary>The recogniser was reset: the next partial counts even if it repeats the last one.</summary>
    public void Reset() => lastPartial = "";

    /// <summary>The string under `key`, trimmed; "" when it is missing or the JSON is not readable.</summary>
    public static string Text(string? json, string key)
    {
        if (string.IsNullOrWhiteSpace(json)) return "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
                ? (v.GetString() ?? "").Trim() : "";
        }
        catch (JsonException) { return ""; }
    }

    /// <summary>The small model turns a cough, a click or hum into one of these on their own. Alone they are never a
    /// question, so Ask takes them as nothing heard (Follow my voice only looks for the script's words).</summary>
    public static Heard WithoutNoise(Heard h) =>
        h.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => w is "the" or "huh") ? h with { Text = "" } : h;

    /// <summary>Into the running transcript. A Vosk final covers all the audio fed so far, so it ends where the audio
    /// does and replaces the whole partial; a partial (no word times) is one piece ending there too.</summary>
    public static void Apply(Heard h, RunningTranscript t)
    {
        if (h.Final) t.Final(h.Text, h.AudioSeconds);
        else t.Partial([new RunningTranscript.Piece(h.Text, null)], h.AudioSeconds);
    }
}

/// <summary>The speech model shipped beside Cueline.exe, and the languages it gives (offline only).</summary>
public static class SpeechModel
{
    public const string Folder = "vosk-model-small-en-us-0.15";

    /// <summary>Languages Follow my voice can use on this PC: the bundled model's.</summary>
    public static IReadOnlyList<string> Languages { get; } = ["en-US"];

    /// <summary>Every file of the model, relative to its folder (the README is not needed).</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        @"am\final.mdl", @"conf\mfcc.conf", @"conf\model.conf", @"graph\disambig_tid.int", @"graph\Gr.fst",
        @"graph\HCLr.fst", @"graph\phones\word_boundary.int", @"ivector\final.dubm", @"ivector\final.ie",
        @"ivector\final.mat", @"ivector\global_cmvn.stats", @"ivector\online_cmvn.conf", @"ivector\splice.conf",
    ];

    /// <summary>The model folder for an app in `appFolder`: models\vosk-model-small-en-us-0.15 next to the exe.</summary>
    public static string PathIn(string appFolder) => Path.Combine(appFolder, "models", Folder);

    /// <summary>The model's files that are missing or empty in `folder`.</summary>
    public static IReadOnlyList<string> Missing(string folder) =>
        Files.Where(f =>
        {
            var p = Path.Combine(folder, f.Replace('\\', Path.DirectorySeparatorChar));
            return !File.Exists(p) || new FileInfo(p).Length == 0;
        }).ToList();
}

public enum MicrophoneAccess { Allowed, OffForDevice, OffForApps, OffForDesktopApps }

/// <summary>Why the microphone cannot be used, from Windows' privacy switches and the result of waveInOpen.</summary>
public static class MicrophoneProblem
{
    public const int NoError = 0, BadDeviceId = 2, NotEnabled = 3, Allocated = 4, NoDriver = 6;

    /// <summary>
    /// Windows Settings, Privacy &amp; security, Microphone, as stored under CapabilityAccessManager\ConsentStore\
    /// microphone ("Value" is "Allow" or "Deny"): `device` from HKLM (Microphone access for this device), `apps`
    /// from HKCU (Let apps access your microphone), `desktopApps` from HKCU\...\NonPackaged (Let desktop apps access
    /// your microphone). A missing value means the switch was never turned off.
    /// </summary>
    public static MicrophoneAccess Access(string? device, string? apps, string? desktopApps)
    {
        static bool Off(string? v) => string.Equals(v?.Trim(), "Deny", StringComparison.OrdinalIgnoreCase);
        if (Off(device)) return MicrophoneAccess.OffForDevice;
        if (Off(apps)) return MicrophoneAccess.OffForApps;
        if (Off(desktopApps)) return MicrophoneAccess.OffForDesktopApps;
        return MicrophoneAccess.Allowed;
    }

    /// <summary>The status for a microphone that would not open (`mmResult` from waveInOpen; 0 when it opened but
    /// access is off, as Windows then records silence). Null when there is no problem.</summary>
    public static VoiceStatus? Status(int mmResult, MicrophoneAccess access, int devices)
    {
        if (access != MicrophoneAccess.Allowed) return VoiceStatus.NeedsMicrophone;
        if (mmResult == NoError) return null;
        if (devices == 0 || mmResult is BadDeviceId or NoDriver) return VoiceStatus.NoMicrophone;
        return VoiceStatus.CannotListen;
    }
}
