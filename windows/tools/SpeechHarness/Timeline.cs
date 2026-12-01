namespace SpeechHarness;

/// What the strip page receives, at an audio time: a running transcript, or a reset (a new transcript).
public record Send(double T, string? Text, bool? Reset);

/// Port of the Mac's Transcript, RunningTranscript and Throttle (mac/Sources/PresenterCore/Transcript.swift), so
/// the page gets what the Windows app would send.
public static class Timeline
{
    public const int Limit = 200;
    public const double Interval = 0.1;

    public static string Running(string final, string volatileText, int limit = Limit)
    {
        string a = final.Trim(), b = volatileText.Trim();
        return Tail(a.Length == 0 ? b : b.Length == 0 ? a : a + " " + b, limit);
    }

    /// The last `limit` characters, from a whole word when the cut falls inside one.
    public static string Tail(string text, int limit = Limit)
    {
        if (text.Length <= limit) return text;
        int cut = text.Length - limit;
        string kept = text[cut..];
        if (!char.IsWhiteSpace(text[cut - 1]))
        {
            int sp = kept.IndexOfAny(new[] { ' ', '\t', '\n', '\r' });
            if (sp >= 0) kept = kept[sp..];
        }
        string trimmed = kept.TrimStart();
        return trimmed.Length == 0 ? text[cut..] : trimmed;
    }

    /// Final text plus the latest partial. SAPI partials carry no word times, so (as on the Mac without word
    /// times) a partial that runs past a final stays whole until the next partial replaces it.
    public sealed class RunningTranscript
    {
        string finalText = "", partial = "";
        double partialEnd;
        public string Text => Running(finalText, partial);
        public void Volatile(string text, double end) { partial = text; partialEnd = end; }
        public void Final(string text, double end)
        {
            finalText = Running(finalText, text, 1000);
            if (partialEnd <= end) partial = "";
        }
    }

    /// Recogniser events -> what the page receives: a reset at the start, then the running transcript after each
    /// result, at most one every 0.1 s of audio time (the latest wins), never the same text twice in a row.
    public static List<Send> Build(List<Ev> events)
    {
        var sends = new List<Send> { new(0, null, true) };
        var tr = new RunningTranscript();
        string? pending = null, lastSent = "";
        double? lastSentAt = null, flushAt = null;

        void Flush(double at)
        {
            flushAt = null;
            if (pending == null) return;
            string text = pending;
            pending = null;
            if (text == lastSent) return;
            lastSent = text;
            lastSentAt = at;
            sends.Add(new Send(Math.Round(at, 3), text, null));
        }

        foreach (var e in events)
        {
            if (flushAt is double f && f <= e.T) Flush(f);
            if (e.Kind == "hyp") tr.Volatile(e.Text, e.EnginePos);
            else if (e.Kind == "final") tr.Final(e.Text, e.ResultEnd ?? e.EnginePos);
            else continue;   // a rejected phrase changes nothing (the next partial replaces it)
            pending = tr.Text;
            if (flushAt != null) continue;
            double wait = lastSentAt is double ls ? Math.Max(0, ls + Interval - e.T) : 0;
            if (wait <= 1e-9) Flush(e.T); else flushAt = lastSentAt + Interval;
        }
        if (flushAt is double last) Flush(last);
        return sends;
    }
}
