namespace Cueline.Core;

/// <summary>
/// Keep listening's words: the whole call as heard, in memory only, so one press can answer from the last 90 s and the
/// recap can read the call (CallTranscript.swift, and what AskListener+Live.swift keeps). The transcript the listener is
/// writing now is one chunk; in a pause it is put away here and the next begins (ListenRotation), so no update ever reads
/// more than one chunk again. Times are in seconds on the host's steady clock.
/// </summary>
public sealed class CallTranscript
{
    /// <summary>The most it keeps: 3 hours or 200,000 characters, the oldest whole lines going first.</summary>
    public const double MaxAge = 3 * 3600;
    public const int MaxChars = 200_000;
    public const string CutNote = "(The start of the call is left out: it was too long to keep.)";

    readonly List<HeardLine> lines = [];
    bool trimmed;             // the start of the call is gone
    AskTranscript? chunk;     // being heard now
    double chunkAt, changedAt;
    int changes;
    double? askedAt, pendingAt;

    public IReadOnlyList<HeardLine> Archived => lines;
    public int Chars { get; private set; }

    // ---- the chunk being heard ----

    /// <summary>The listener starts a transcript, at `at`.</summary>
    public void Begin(double at)
    {
        chunk = null;
        chunkAt = changedAt = at;
        changes = 0;
    }

    public void Heard(AskTranscript t, double now)
    {
        chunk = t;
        if (t.Changes == changes) return;
        changes = t.Changes;
        changedAt = now;
    }

    public bool ShouldCut(double now) => chunk is not null && ListenRotation.ShouldCut(now - chunkAt, chunk.Length, now - changedAt);

    /// <summary>The chunk's lines are put away, and the next begins.</summary>
    public void EndChunk(double now)
    {
        Archive(Current());
        Trim(now);
        Begin(now);
    }

    IEnumerable<HeardLine> Current() => chunk is null ? [] : chunk.TimedLines.Select(l => l with { Start = l.Start + chunkAt, End = l.End + chunkAt });

    // ---- the call ----

    public void Archive(IEnumerable<HeardLine> more)
    {
        foreach (var l in more.Where(l => l.Words.Length > 0))
        {
            lines.Add(l);
            Chars += l.Words.Length;
        }
    }

    /// <summary>Drops the oldest lines that ended more than 3 hours ago, then while there is too much.</summary>
    public void Trim(double now)
    {
        var drop = 0;
        for (; drop < lines.Count && (now - lines[drop].End > MaxAge || Chars > MaxChars); drop++) Chars -= lines[drop].Words.Length;
        if (drop == 0) return;
        lines.RemoveRange(0, drop);
        trimmed = true;
    }

    /// <summary>What one press sends: the lines in the window AskWindow gives, whole, at most 4,000 characters.</summary>
    public string Recent(double now)
    {
        var (from, since) = AskWindow.Range(now, askedAt);
        return Capped([.. lines.Concat(Current()).Where(l => l.End >= from && !(l.Start < since))], AskWindow.Cap).Text;
    }

    /// <summary>The call for the recap: at most `budget` characters, the newest kept. It says so when the start is missing.</summary>
    public string Text(int budget)
    {
        List<HeardLine> all = [.. lines, .. Current()];
        var (text, whole) = Capped(all, budget);
        if (text.Length == 0 || (whole && !trimmed)) return text;
        var kept = Capped(all, Math.Max(0, budget - CutNote.Length - 1)).Text;
        return kept.Length == 0 ? "" : CutNote + "\n" + kept;
    }

    public bool HasWords => lines.Count > 0 || Current().Any();

    /// <summary>An Ask was sent from the window: what each speaker says next is a line of its own. The next window begins
    /// after this Ask only once it is answered, so a question whose Ask failed goes again with the next press.</summary>
    public void Asked(double now)
    {
        pendingAt = now;
        chunk?.BreakTurns();
    }

    public void Answered()
    {
        if (pendingAt is not null) askedAt = pendingAt;
        pendingAt = null;
    }

    /// <summary>The caller icon: what the microphone heard is forgotten (the listener does it for the chunk being heard).</summary>
    public void DropMe()
    {
        lines.RemoveAll(l => l.Label == "Me");
        Chars = lines.Sum(l => l.Words.Length);
    }

    /// <summary>The call is over: nothing is left, the chunk included.</summary>
    public void Clear(double now)
    {
        lines.Clear();
        Chars = 0;
        trimmed = false;
        askedAt = pendingAt = null;
        Begin(now);
    }

    /// <summary>Whole lines from the newest back, so the cut falls at a line's start. A newest line that alone is too long
    /// keeps its end, from the start of a word.</summary>
    static (string Text, bool Whole) Capped(List<HeardLine> all, int cap)
    {
        var size = 0;
        for (var i = all.Count - 1; i >= 0; i--)
        {
            var add = all[i].Label.Length + 2 + all[i].Words.Length + (size == 0 ? 0 : 1);
            if (size + add <= cap) { size += add; continue; }
            var kept = all[(i + 1)..];
            if (kept.Count == 0 && cap - all[i].Label.Length - 2 is > 0 and var room)
            {
                var tail = all[i].Words[^room..];
                if (!char.IsWhiteSpace(all[i].Words[^(room + 1)])) tail = tail.IndexOf(' ') is >= 0 and var space ? tail[space..] : tail;
                kept = [all[i] with { Words = tail.Trim() }];
            }
            return (AskTranscript.Joined(kept), false);
        }
        return (AskTranscript.Joined(all), true);
    }
}

/// <summary>What one press sends while Keep listening is on: the last 90 s, but nothing that began more than 3 s before the
/// Ask answered last (that question is in the call's memory), and never less than the last 15 s. A line that reaches into
/// the window comes whole.</summary>
public static class AskWindow
{
    public const double Seconds = 90, Floor = 15, BeforePrevious = 3;
    public const int Cap = 4_000;
    public const string NothingHeard = "Nothing heard in the last 90 s";

    /// <summary>`From`: lines that ended before it are out. `Since`: lines that began before it are out, when the last Ask
    /// decides.</summary>
    public static (double From, double? Since) Range(double now, double? askedAt)
    {
        var from = now - Seconds;
        if (askedAt - BeforePrevious is not { } since || since <= from) return (from, null);
        return now - since < Floor ? (now - Floor, null) : (from, since);
    }
}

/// <summary>When the listener begins a new transcript: in a pause, once this one is 3 minutes old or 2,500 characters long,
/// or at 8,000 characters even in the middle of a sentence.</summary>
public static class ListenRotation
{
    public const double Age = 180, Silence = 1.5;
    public const int Chars = 2_500, Forced = 8_000;

    public static bool ShouldCut(double age, int chars, double silentFor) =>
        chars > 0 && (chars >= Forced || ((age >= Age || chars >= Chars) && silentFor >= Silence));
}
