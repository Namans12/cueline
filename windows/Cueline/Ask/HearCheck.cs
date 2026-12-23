using System.Diagnostics;
using Cueline.Core;
using Cueline.Speech;

namespace Cueline.Ask;

/// <summary>
/// `Cueline.exe --hear-check [file] [--mic] [--plain]`: plays one spoken sentence from Cueline itself, which Ask must
/// not hear, and one from a program outside Cueline, as a call would be, which it must. You hear both. Without --mic
/// the microphone is never opened. `--plain` tests the fallback, which hears both. Only the words of the two sentences
/// are printed: whatever else was playing or said is only counted. `--quiet` plays nothing and listens for 15 s: in a
/// quiet room nothing must be heard. `--fresh`: a new transcript is begun after the sentence, as Keep listening does, and the
/// next sentence must be in it alone.
/// </summary>
static class HearCheck
{
    const string Ours = "yellow bananas grow in the garden", Theirs = "what is the launch date for the new kettle";

    public static async Task<int> RunAsync(string? outFile, string[] args)
    {
        var lines = new List<string> { "Cueline hear check (offline: audio never leaves this PC)" };
        var failed = 0;
        void Add(bool ok, string text) { lines.Add((ok ? "ok   " : "FAIL ") + text); if (!ok) failed++; }
        var mic = args.Contains("--mic");
        var plain = CallAudio.PlainOnly = args.Contains("--plain");

        using var ears = new AskListener();
        var notes = new List<string>();
        ears.Noted += n => { if (n.Length > 0) notes.Add(n); };
        var clock = Stopwatch.StartNew();
        double? first = null;
        AskTranscript? now = null;
        ears.Updated += t => { now = t; if (first is null && Common(Side(t.Text, "Them"), Theirs) > 0) first = clock.Elapsed.TotalSeconds; };

        ears.Start(mic ? Hearing.CallerAndMe : Hearing.Caller);
        await Until(() => ears.Call is { Mode: not "off" }, 10);
        await Task.Delay(500);
        Add(ears.Call is { Mode: not "off" }, $"the call's audio opened after {clock.Elapsed.TotalSeconds - 0.5:0.0} s: {ears.Call?.Mode}");
        Add(ears.MicOpen == mic, mic ? "the microphone is open" : "the microphone is not opened with the caller icon");

        if (args.Contains("--quiet"))
        {
            await Task.Delay(15000);
            var quiet = ears.Stop();
            Add(!quiet.HasWords, $"15 s with nothing playing: {quiet.Text.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Count(w => w is not ("Them:" or "Me:"))} words, sound that came {ears.Call?.SecondsHeard:0.0} s" +
                $"; noise words among them: {string.Join(" ", quiet.Text.Split([' ', '\n']).Where(w => w is "the" or "huh" or "a" or "oh" or "hm" or "uh"))}");
            SelfCheck.Report(lines, outFile);
            return failed == 0 ? 0 : 1;
        }

        // Cueline's own sound: Windows speech runs inside this process.
        dynamic voice = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice")!)!;
        voice.Speak(Ours, 1);   // asynchronously
        await Task.Delay(4500);
        var own = Common(Side(now?.Text ?? "", "Them"), Ours);
        Add(plain ? own >= 3 : own == 0, $"Cueline's own sentence: {own} of its {Words(Ours).Count} words heard on the call" + (plain ? " (the fallback hears it)" : ""));

        clock.Restart();
        Add(await SpeakOutside(Theirs), "another program speaks");
        await Until(() => Common(Side(now?.Text ?? "", "Them"), Theirs) >= Words(Theirs).Count, 12);
        await Task.Delay(700);

        if (args.Contains("--fresh"))
        {
            const string Next = "please send seven copies of the green contract";
            var before = now;
            ears.Fresh();
            Add(await SpeakOutside(Next), "a new transcript, and another sentence");
            await Until(() => now != before && Common(Side(now?.Text ?? "", "Them"), Next) >= 6, 12);
            await Task.Delay(700);
            var fresh = Side(now?.Text ?? "", "Them");
            Add(now != before && Common(fresh, Next) >= 5 && Common(fresh, "launch date kettle") == 0,
                $"the new transcript has {Common(fresh, Next)} of its {Words(Next).Count} words, and {Common(fresh, "launch date kettle")} of the sentence before it");
            Add(Common(Side(before?.Text ?? "", "Them"), Next) <= 1, "and the old one did not change");
            ears.Stop();
            SelfCheck.Report(lines, outFile);
            return failed == 0 ? 0 : 1;
        }

        var text = ears.Stop().Text;
        var them = Common(Side(text, "Them"), Theirs);
        Add(them >= 6, $"the other program's sentence: {them} of its {Words(Theirs).Count} words heard as Them" + (first is { } f ? $", the first after {f:0.0} s (with starting it)" : ""));
        var turns = text.Split('\n').Where(l => Common(l, Theirs) >= 3).ToList();
        lines.Add($"     turns with that sentence: {string.Join(", ", turns.Select(l => l.Split(':')[0]))}; as heard: " +
                  string.Join(" / ", turns.Select(l => string.Join(" ", l.Split(' ').Where(w => Words(Theirs).Contains(w.ToLowerInvariant()))))));
        if (mic) Add(Common(Side(text, "Me"), Theirs) < 3, $"its echo on the microphone is dropped ({Common(Side(text, "Me"), Theirs)} words left as Me)");
        lines.Add($"     other words heard (not shown): {text.Split(' ').Count(w => w is not ("Them:" or "Me:") && !Words(Ours + " " + Theirs).Contains(w.ToLowerInvariant()))}");
        lines.Add($"     sound that came: {ears.Call?.SecondsHeard:0.0} s; notes: {(notes.Count == 0 ? "none" : string.Join(" / ", notes))}");
        lines.Add(failed == 0 ? "hear-check: all ok" : $"hear-check: {failed} failed");
        SelfCheck.Report(lines, outFile);
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Windows speech says `sentence` out loud from a program that is not a child of Cueline (started through
    /// WMI), as a call would sound. True when it started.</summary>
    internal static async Task<bool> SpeakOutside(string sentence)
    {
        var speak = $"(New-Object -ComObject SAPI.SpVoice).Speak('{sentence}')";
        var command = "powershell.exe -NoProfile -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(speak));
        using var p = Process.Start(new ProcessStartInfo("powershell.exe")
        {
            ArgumentList = { "-NoProfile", "-Command", $"(Invoke-CimMethod Win32_Process -MethodName Create -Arguments @{{ CommandLine = '{command}' }}).ReturnValue" },
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
        })!;
        return (await p.StandardOutput.ReadToEndAsync()).Trim() == "0";
    }

    static async Task Until(Func<bool> done, double seconds)
    {
        for (var sw = Stopwatch.StartNew(); !done() && sw.Elapsed.TotalSeconds < seconds;) await Task.Delay(50);
    }

    static HashSet<string> Words(string s) => [.. s.ToLowerInvariant().Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries)];
    static int Common(string heard, string sentence) => Words(sentence).Intersect(Words(heard)).Count();
    static string Side(string text, string label) => string.Join(" ", text.Split('\n').Where(l => l.StartsWith(label + ": ")).Select(l => l[(label.Length + 2)..]));
}
