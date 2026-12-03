using Cueline.Core;

namespace SpeechHarness;

/// What the strip page receives, at an audio time: a running transcript, or a reset (a new transcript).
public record Send(double T, string? Text, bool? Reset);

/// What the Windows app would send the page: the app's own RunningTranscript (Cueline.Core, a port of the Mac's
/// Transcript.swift) fed with the recogniser's results, then the Mac's 0.1 s throttle.
public static class Timeline
{
    public const double Interval = 0.1;

    /// A partial result as RunningTranscript pieces: one per word with its start when the engine gives word times
    /// (Vosk), else the whole text as one piece without a start (SAPI), which stays whole until replaced.
    public static List<RunningTranscript.Piece> Pieces(Ev e) =>
        e.Words is { Count: > 0 } ws
            ? ws.Select((w, i) => new RunningTranscript.Piece(i == 0 ? w.W : " " + w.W, w.S)).ToList()
            : new List<RunningTranscript.Piece> { new(e.Text, null) };

    /// Recogniser events -> what the page receives: a reset at the start, then the running transcript after each
    /// result, at most one every 0.1 s of audio time (the latest wins), never the same text twice in a row.
    /// finalTakesAll: a final covers all the audio fed so far (Vosk's Result() after AcceptWaveform), so it ends
    /// where the audio does and replaces the whole partial. Without it (SAPI) a final ends at its own audio end.
    public static List<Send> Build(List<Ev> events, bool finalTakesAll = false)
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
            // A partial ends at its last word (Vosk), or where the engine had got to (SAPI gives no word times).
            if (e.Kind == "hyp") tr.Partial(Pieces(e), e.Words is { Count: > 0 } ? e.ResultEnd!.Value : e.EnginePos);
            else if (e.Kind == "final") tr.Final(e.Text, finalTakesAll ? e.EnginePos : e.ResultEnd ?? e.EnginePos);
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
