using System.Globalization;

namespace Cueline.Core;

public enum Speaker { Them, Me }

/// <summary>Who Ask listens to: the call only, or the call and the presenter's microphone.</summary>
public enum Hearing { Caller, CallerAndMe }

public static class Hearings
{
    /// <summary>The Mac's names, in the settings file and to the page.</summary>
    public static string Name(this Hearing h) => h == Hearing.Caller ? "caller" : "callerAndMe";
    public static Hearing? Parse(string? s) => s switch { "caller" => Hearing.Caller, "callerAndMe" => Hearing.CallerAndMe, _ => null };
}

/// <summary>One speaker's turn: `Start` when its first words came, `End` when its text last changed.</summary>
public readonly record struct HeardLine(string Label, string Words, double Start, double End);

/// <summary>
/// The two on-device transcripts of a call, woven into labelled lines in time order (AskTranscript.swift).
/// Each speaker's recogniser reports its whole running transcript so far (settled words plus a tail that may be
/// revised). A speaker's words are cut into turns: a new turn starts only when the other speaker added words (not an
/// echo of the caller) since this speaker last added words, and this speaker's previous new words came at least 0.8 s
/// earlier. A turn starts at a word, never inside one. Times are in seconds.
/// </summary>
public sealed class AskTranscript
{
    const double TurnGap = 0.8;

    /// <summary>`Last`: when this speaker's running text was last updated while this was its current turn.</summary>
    sealed class Turn(int offset, double at)
    {
        public readonly int Offset = offset;
        public readonly double Start = at;
        public double Last = at;
    }

    sealed class Stream
    {
        public string Running = "";
        public readonly List<Turn> Turns = [];
        /// <summary>The other speaker added words since this speaker last added words.</summary>
        public bool OtherSpoke;
        public double? LastNewAt;
        /// <summary>The next words start a turn, whoever spoke last.</summary>
        public bool Break;
    }

    readonly Stream them = new();
    Stream me = new();
    bool meDropped;

    /// <summary>Goes up when a speaker's text changes.</summary>
    public int Changes { get; private set; }
    /// <summary>The characters of both speakers' texts.</summary>
    public int Length => them.Running.Length + me.Running.Length;

    /// <summary>`running` is that speaker's whole transcript so far, at time `at`.</summary>
    public void Update(Speaker who, string running, double at)
    {
        if (who == Speaker.Them) { Apply(them, me, running, at, _ => true); return; }
        if (meDropped) return;
        // New microphone words mostly heard from the caller around the same time are an echo, not the presenter.
        var heard = Lines(them, "Them").Where(l => Overlaps(l, at, at)).SelectMany(l => Tokens(l.Words)).ToHashSet();
        Apply(me, them, running, at, added => !MostlyIn(added, heard));
    }

    void Apply(Stream mine, Stream other, string running, double at, Func<List<string>, bool> counts)
    {
        var before = mine.Running;
        if (before != running) Changes++;
        mine.Running = running;
        var added = NewWords(before, running);
        var current = mine.Turns.LastOrDefault();
        if (added.Count > 0 && (current is null || mine.Break || (mine.OtherSpoke && at - mine.LastNewAt >= TurnGap)))
        {
            var offset = current is null ? 0 : WordStart(running, before.Length);
            if (current is null || offset > current.Offset) mine.Turns.Add(current = new Turn(offset, at));
        }
        if (current is not null) current.Last = at;
        if (added.Count == 0) return;
        mine.OtherSpoke = mine.Break = false;
        mine.LastNewAt = at;
        if (counts(added)) other.OtherSpoke = true;
    }

    /// <summary>The words `now` adds after the words it shares with `old`; none unless the text grew.</summary>
    static List<string> NewWords(string old, string now)
    {
        if (now.Length <= old.Length) return [];
        List<string> a = Tokens(old), b = Tokens(now);
        var shared = 0;
        while (shared < a.Count && shared < b.Count && a[shared] == b[shared]) shared++;
        return b[shared..];
    }

    /// <summary>The offset moved back to the whitespace before the word it falls in (it stays if it is on whitespace).</summary>
    static int WordStart(string s, int offset)
    {
        var i = Math.Min(offset, s.Length);
        while (i > 0 && i < s.Length && !char.IsWhiteSpace(s[i])) i--;
        return i;
    }

    /// <summary>The echo window: a Them line counts for Me words heard from `from` to `to` when it started at most 2 s
    /// after them and was last updated at most 2 s before them, so a long caller turn still going counts.</summary>
    static bool Overlaps(HeardLine them, double from, double to) => them.Start <= to + 2 && them.End >= from - 2;

    /// <summary>At least 60% of `words` are in `heard`.</summary>
    static bool MostlyIn(List<string> words, HashSet<string> heard) => words.Count > 0 && words.Count(heard.Contains) >= 0.6 * words.Count;

    /// <summary>Forget what the microphone heard and ignore it from now on (the user switched to the caller icon).</summary>
    public void DropMe()
    {
        meDropped = true;
        me = new Stream();
        them.OtherSpoke = false;
    }

    /// <summary>The labelled lines, `Them: ...` and `Me: ...`, oldest first; a speaker's adjacent lines are joined.</summary>
    public string Text => Joined(TimedLines);

    /// <summary>The same lines before a speaker's adjacent ones are joined, each with when it was heard.</summary>
    public IReadOnlyList<HeardLine> TimedLines
    {
        get
        {
            var theirs = Lines(them, "Them");
            return [.. theirs.Concat(Lines(me, "Me").Where(l => !IsEcho(l, theirs))).OrderBy(l => l.Start)];
        }
    }

    public static string Joined(IEnumerable<HeardLine> lines)
    {
        List<(string Label, string Words)> merged = [];
        foreach (var l in lines)
        {
            if (merged.Count > 0 && merged[^1].Label == l.Label) merged[^1] = (l.Label, merged[^1].Words + " " + l.Words);
            else merged.Add((l.Label, l.Words));
        }
        return string.Join("\n", merged.Select(l => $"{l.Label}: {l.Words}"));
    }

    /// <summary>An Ask was sent while Keep listening is on: what each speaker says next is a line of its own, so the next
    /// Ask can leave out a question already answered without losing what was said after it.</summary>
    public void BreakTurns() => them.Break = me.Break = true;

    /// <summary>Any words survived (an echo of the caller does not count as the presenter speaking).</summary>
    public bool HasWords => Text.Length > 0;

    /// <summary>The caller said something.</summary>
    public bool HeardCall => !string.IsNullOrWhiteSpace(them.Running);

    static List<HeardLine> Lines(Stream s, string label)
    {
        var lines = new List<HeardLine>();
        for (var i = 0; i < s.Turns.Count; i++)
        {
            var from = Math.Min(s.Turns[i].Offset, s.Running.Length);
            var to = i + 1 < s.Turns.Count ? Math.Min(s.Turns[i + 1].Offset, s.Running.Length) : s.Running.Length;
            var words = s.Running[from..Math.Max(from, to)].Trim();
            if (words.Length > 0) lines.Add(new HeardLine(label, words, s.Turns[i].Start, s.Turns[i].Last));
        }
        return lines;
    }

    /// <summary>Lower-cased words, split on everything that is not a letter, a digit or a mark joined to one.</summary>
    static List<string> Tokens(string s)
    {
        static bool Part(char c) => char.IsLetterOrDigit(c) || char.IsSurrogate(c) || char.GetUnicodeCategory(c)
            is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
        var chars = s.Select(c => Part(c) ? char.ToLowerInvariant(c) : ' ').ToArray();
        return [.. new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>At least 60% of the microphone line's words appear in Them lines inside its echo window.</summary>
    static bool IsEcho(HeardLine me, List<HeardLine> them) =>
        MostlyIn(Tokens(me.Words), them.Where(l => Overlaps(l, me.Start, me.End)).SelectMany(l => Tokens(l.Words)).ToHashSet());
}

/// <summary>One speaker's words for the whole time Ask listens. When the recogniser starts a new transcript (a restart),
/// what it had said stays in front, so the text only ever changes after the words already kept and AskTranscript's turn
/// offsets stay valid.</summary>
public sealed class AskRunning
{
    string kept = "", current = "";

    public string Text => kept.Length == 0 ? current : current.Length == 0 ? kept : kept + " " + current;

    /// <summary>The current recogniser run's whole running text.</summary>
    public void Update(string running) => current = running.Trim();

    /// <summary>The recogniser starts a new transcript: keep everything it said so far.</summary>
    public void Restart() => (kept, current) = (Text, "");
}
