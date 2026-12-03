using System.Globalization;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;

namespace SpeechHarness;

/// One spoken word and where it is in the audio, in seconds.
public record Word(string Text, double Start, double End);

/// One thing said: a script line, or an ad-lib (not in the script). Start and End bound its words.
public record Utterance(string Text, bool AdLib, double Start, double End, List<Word> Words);

/// Writes a WAV of what a presenter says, with every word's audio time.
public static class Synth
{
    /// Speaks `lines` into `wav` (mono, 16-bit, `hz`), a pause of `gapMs` after each, and returns the word times.
    /// Word starts come from SpeakProgress; a word ends where its last non-silent viseme ends.
    public static (List<Utterance> Utterances, double Seconds, string Voice, double Scale) Make(
        List<(string Text, bool AdLib)> lines, string wav, int hz, int rate, string? voice, int gapMs)
    {
        using var s = new SpeechSynthesizer();
        if (voice != null) s.SelectVoice(voice);
        s.Rate = rate;
        var starts = new List<(double Pos, string Text)>();
        var marks = new Dictionary<string, double>();
        var visemes = new List<(double Pos, double Dur, int V)>();
        s.SpeakProgress += (_, e) => { lock (starts) starts.Add((e.AudioPosition.TotalSeconds, e.Text)); };
        s.BookmarkReached += (_, e) => { lock (marks) marks[e.Bookmark] = e.AudioPosition.TotalSeconds; };
        s.VisemeReached += (_, e) => { lock (visemes) visemes.Add((e.AudioPosition.TotalSeconds, e.Duration.TotalSeconds, e.Viseme)); };

        var p = new PromptBuilder(new CultureInfo("en-US"));
        p.AppendBreak(TimeSpan.FromMilliseconds(600));
        for (int i = 0; i < lines.Count; i++)
        {
            p.AppendBookmark($"s{i}");
            p.AppendText(lines[i].Text);
            p.AppendBookmark($"e{i}");
            p.AppendBreak(TimeSpan.FromMilliseconds(gapMs));
        }
        p.AppendBreak(TimeSpan.FromSeconds(2.5));   // trailing silence, so the recogniser finishes the last phrase

        s.SetOutputToWaveFile(wav, new SpeechAudioFormatInfo(hz, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
        s.Speak(p);
        s.SetOutputToNull();
        string usedVoice = s.Voice.Name;
        double seconds = (new FileInfo(wav).Length - 44) / (hz * 2.0);

        lock (starts) lock (marks) lock (visemes)
        {
            // The desktop voices report positions in their own 16 kHz audio, whatever the output rate (at 22.05 kHz
            // they ran 1.38x fast), so they are scaled to the file. Checked against the WAV's energy at 16 and 22.05 kHz.
            double scale = 16000.0 / hz;
            for (int k = 0; k < starts.Count; k++) starts[k] = (starts[k].Pos * scale, starts[k].Text);
            for (int k = 0; k < visemes.Count; k++) visemes[k] = (visemes[k].Pos * scale, visemes[k].Dur * scale, visemes[k].V);
            foreach (var key in marks.Keys.ToList()) marks[key] *= scale;
            starts.Sort((a, b) => a.Pos.CompareTo(b.Pos));
            visemes.Sort((a, b) => a.Pos.CompareTo(b.Pos));
            var outList = new List<Utterance>();
            for (int i = 0; i < lines.Count; i++)
            {
                double from = marks[$"s{i}"], to = marks[$"e{i}"];
                var ws = starts.Where(w => w.Pos >= from - 1e-4 && w.Pos < to - 1e-4).ToList();
                var words = new List<Word>();
                for (int k = 0; k < ws.Count; k++)
                {
                    double next = k + 1 < ws.Count ? ws[k + 1].Pos : to;
                    double end = visemes.Where(v => v.V != 0 && v.Pos >= ws[k].Pos - 1e-4 && v.Pos < next - 1e-4)
                        .Select(v => v.Pos + v.Dur).DefaultIfEmpty(next).Max();
                    words.Add(new Word(ws[k].Text, R(ws[k].Pos), R(Math.Min(end, next))));
                }
                double uEnd = words.Count > 0 ? words[^1].End : to;
                outList.Add(new Utterance(lines[i].Text, lines[i].AdLib, R(from), R(uEnd), words));
            }
            return (outList, R(seconds), usedVoice, Math.Round(scale, 4));
        }
    }

    static double R(double v) => Math.Round(v, 3);
}
