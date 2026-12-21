using System.Globalization;

namespace Cueline.Core;

public enum VoiceStatusKind { GettingReady, Listening, NeedsMicrophone, NoOfflineSpeech, CannotListen, Interrupted, NoMicrophone, SpeechMissing }

/// <summary>
/// The voice mode's state, as the strip's pill shows it. Every failure switches the strip back to steady pace.
/// Port of VoiceStatus.swift with Windows wording. The Mac's speech-permission and model-download states have no
/// Windows counterpart: offline speech (Vosk with the model shipped beside Cueline.exe) needs no permission beyond
/// the microphone and no download. Windows adds two: no microphone at all, and the speech files missing.
/// </summary>
public sealed record VoiceStatus(VoiceStatusKind Kind, string? Language = null)
{
    public static VoiceStatus GettingReady { get; } = new(VoiceStatusKind.GettingReady);
    public static VoiceStatus Listening { get; } = new(VoiceStatusKind.Listening);
    public static VoiceStatus NeedsMicrophone { get; } = new(VoiceStatusKind.NeedsMicrophone);
    public static VoiceStatus CannotListen { get; } = new(VoiceStatusKind.CannotListen);
    public static VoiceStatus Interrupted { get; } = new(VoiceStatusKind.Interrupted);
    public static VoiceStatus NoMicrophone { get; } = new(VoiceStatusKind.NoMicrophone);
    /// <summary>The model or the recogniser's DLLs are missing or will not load.</summary>
    public static VoiceStatus SpeechMissing { get; } = new(VoiceStatusKind.SpeechMissing);
    /// <summary>`language`: its display name, e.g. "English (United States)".</summary>
    public static VoiceStatus NoOfflineSpeech(string language) => new(VoiceStatusKind.NoOfflineSpeech, language);

    /// <summary>One of each, for checks and for showing every message.</summary>
    public static IReadOnlyList<VoiceStatus> All(string language) =>
        [GettingReady, Listening, NeedsMicrophone, NoOfflineSpeech(language), CannotListen, Interrupted, NoMicrophone, SpeechMissing];

    public string Message => Kind switch
    {
        VoiceStatusKind.GettingReady => "Getting speech ready\u2026",
        VoiceStatusKind.Listening => "Listening",
        VoiceStatusKind.NeedsMicrophone => "Microphone access is off. Turn it on in Windows Settings, Privacy & security, Microphone.",
        VoiceStatusKind.NoOfflineSpeech => $"No offline speech for {Language} on this PC.",
        VoiceStatusKind.CannotListen => "Could not start the microphone. Check Sound in Windows Settings.",
        VoiceStatusKind.NoMicrophone => "No microphone found. Plug one in, then choose Follow my voice again.",
        VoiceStatusKind.SpeechMissing => "Speech files are missing from the Cueline folder. Download Cueline again.",
        _ => "Listening stopped. Choose Follow my voice to start again.",
    };

    /// <summary>True when the voice mode cannot go on.</summary>
    public bool IsFailure => Kind is not (VoiceStatusKind.GettingReady or VoiceStatusKind.Listening);
}

/// <summary>
/// Picks the speech language from culture names ("en-US"; "en_US" is read too). Port of chooseLocale and
/// resolveLocale in VoiceStatus.swift. The names returned are the supported list's own entries.
/// </summary>
public static class SpeechLanguage
{
    /// <summary>The default: the system language when offline speech supports it (the same language in another
    /// region, its main region first, also counts), otherwise English (US).</summary>
    public static string Choose(string system, IReadOnlyList<string> supported)
    {
        var s = Parts(system);
        if (s.Region is not null && supported.FirstOrDefault(l => Parts(l) == s) is { } exact) return exact;
        var sameLanguage = supported.Where(l => Parts(l).Lang == s.Lang).ToList();
        if (sameLanguage.Count > 0)
        {
            var main = MainRegion(s.Lang);
            return sameLanguage.FirstOrDefault(l => Parts(l).Region == main) ?? sameLanguage[0];
        }
        return supported.FirstOrDefault(l => Parts(l) == ("en", "US")) ?? "en-US";
    }

    /// <summary>The language to use: the one chosen in Settings while it is still supported, else the default.</summary>
    public static string Resolve(string? stored, string system, IReadOnlyList<string> supported)
    {
        if (!string.IsNullOrWhiteSpace(stored))
        {
            var want = Parts(stored);
            if (supported.FirstOrDefault(l => Parts(l) == want) is { } hit) return hit;
        }
        return Choose(system, supported);
    }

    /// <summary>The Settings list: each culture name with its name for people ("English (United States)", in the
    /// system's language), sorted by that name. A name the system does not know is shown as is.</summary>
    public static IReadOnlyList<(string Id, string Name)> Named(IEnumerable<string> ids) =>
        ids.Select(id => (id, DisplayName(id))).OrderBy(n => n.Item2, StringComparer.CurrentCultureIgnoreCase).ToList();

    public static string DisplayName(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return id;
        try
        {
            var name = CultureInfo.GetCultureInfo(id.Replace('_', '-')).DisplayName;
            return string.IsNullOrWhiteSpace(name) ? id : name;
        }
        catch (CultureNotFoundException) { return id; }
        catch (ArgumentException) { return id; }
    }

    /// <summary>Language and region subtags, normalised ("fr", "FR"); a script subtag (zh-Hans-CN) is skipped.</summary>
    static (string Lang, string? Region) Parts(string name)
    {
        var tags = name.Split('-', '_');
        var region = tags.Skip(1).FirstOrDefault(t => t.Length == 2 && t.All(char.IsLetter) || t.Length == 3 && t.All(char.IsDigit));
        return (tags[0].ToLowerInvariant(), region?.ToUpperInvariant());
    }

    /// <summary>The region a language is mostly spoken in (fr: FR), from the system's culture data.</summary>
    static string? MainRegion(string lang)
    {
        try
        {
            var specific = CultureInfo.CreateSpecificCulture(lang).Name;
            return specific.Length > lang.Length ? Parts(specific).Region : null;
        }
        catch (CultureNotFoundException) { return null; }
    }
}
