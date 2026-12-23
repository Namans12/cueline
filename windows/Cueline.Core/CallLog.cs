namespace Cueline.Core;

/// <summary>One answered Ask of the call, kept for the recap. `Question`: what memory keeps. `Heard`: all the words that Ask
/// heard, empty when it reused words an earlier Ask holds.</summary>
public sealed record CallEntry(string Question, string Heard, string Answer, DateTime At)
{
    internal int Size => Question.Length + Heard.Length + Answer.Length;
}

/// <summary>
/// What the whole call said so far, for the recap at its end (CallLog.swift): every answered Ask with the words it heard,
/// oldest first. AskMemory keeps less, because it feeds each next prompt. Only in memory, cleared when a new call starts,
/// and capped: the oldest entries go first, and one entry that alone is over the cap loses the start of its heard words.
/// </summary>
public sealed class CallLog
{
    public const int Limit = 60_000;
    readonly List<CallEntry> entries = [];

    public IReadOnlyList<CallEntry> Entries => entries;
    /// <summary>How many of the call's first Asks the cap pushed out, so the recap and its file can say they start later.</summary>
    public int Dropped { get; private set; }
    public bool IsEmpty => entries.Count == 0;
    public int Characters => entries.Sum(e => e.Size);

    /// <summary>Only a whole or cut-off answer is kept.</summary>
    public void Record(string question, string heard, AskOutcome outcome, DateTime at)
    {
        if (outcome.Kind is not (AskOutcomeKind.Done or AskOutcomeKind.CutOff)) return;
        entries.Add(new(question, heard, outcome.Text, at));
        Trim(Limit);
    }

    public void Clear()
    {
        entries.Clear();
        Dropped = 0;
    }

    /// <summary>A copy of at most `limit` characters, which later changes to this one do not touch.</summary>
    public CallLog Copy(int limit = Limit)
    {
        var c = new CallLog { Dropped = Dropped };
        c.entries.AddRange(entries);
        c.Trim(limit);
        return c;
    }

    void Trim(int limit)
    {
        while (entries.Count > 1 && Characters > limit)
        {
            entries.RemoveAt(0);
            Dropped++;
        }
        if (Characters <= limit) return;
        var only = entries[0];
        entries[0] = only with { Heard = Cut.Tail(only.Heard, limit - only.Question.Length - only.Answer.Length) };
    }
}
