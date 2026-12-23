namespace Cueline.Core;

/// <summary>One answered Ask of this call, as its card showed it. `Question`: the caller's line a chip's label or what was typed.
/// `Recap`: the call's recap, not an answer.</summary>
public sealed record AskHistoryEntry(string Question, string Answer, bool Recap = false);

/// <summary>
/// The answers of this call that the presenter can page back to (AskHistory.swift): the last 20, oldest first, kept only
/// in memory. AskMemory feeds the next prompt; this is only for reading, so showing an old entry sends and records
/// nothing. `Viewing`: the entry a card shows because of paging; null when the card is the live one, or there is none.
/// </summary>
public sealed class AskHistory
{
    public const int Limit = 20;
    readonly List<AskHistoryEntry> entries = [];

    public IReadOnlyList<AskHistoryEntry> Entries => entries;
    public int Count => entries.Count;
    public int? Viewing { get; private set; }
    /// <summary>The entry a paged card shows.</summary>
    public AskHistoryEntry? Shown => Viewing is { } v ? entries[v] : null;

    /// <summary>Adding stops any viewing.</summary>
    public void Add(AskHistoryEntry e)
    {
        entries.Add(e);
        if (entries.Count > Limit) entries.RemoveAt(0);
        Viewing = null;
    }

    /// <summary>Only a whole or cut-off answer is kept.</summary>
    public void Record(string question, AskOutcome outcome)
    {
        if (outcome.Kind is AskOutcomeKind.Done or AskOutcomeKind.CutOff) Add(new(question, outcome.Text));
    }

    /// <summary>A new call: nothing of the old one is kept.</summary>
    public void Clear()
    {
        entries.Clear();
        Viewing = null;
    }

    /// <summary>Shows the newest entry; false when there is none.</summary>
    public bool OpenNewest()
    {
        if (entries.Count == 0) return false;
        Viewing = entries.Count - 1;
        return true;
    }

    /// <summary>One entry older (`dir` below 0) or newer, never past either end. A card that is not paged is the newest
    /// answer. True when the card moved to another entry.</summary>
    public bool Page(int dir)
    {
        if (entries.Count == 0 || dir == 0) return false;
        var from = Viewing ?? entries.Count - 1;
        var to = Math.Clamp(from + Math.Sign(dir), 0, entries.Count - 1);
        if (to == from) return false;
        Viewing = to;
        return true;
    }

    /// <summary>The card is the live one again, or gone.</summary>
    public void StopViewing() => Viewing = null;
}
