using System.Text.RegularExpressions;

namespace Cueline.Core;

public enum AskRunningMode { Voice, Steady }

/// <summary>
/// What Ask paused for one Ask session: voice listening or steady playing, remembered at the first pause
/// (AskSession.swift). Pausing is never a toggle: only what runs is paused, and resuming gives back exactly that, so a
/// strip that was paused stays paused. The strip's state comes from the page's position messages (Observe).
/// </summary>
public sealed class AskPlayback
{
    bool voice, playing, active;
    AskRunningMode? paused;

    /// <summary>The page's latest mode and whether it is moving (voice listening, or steady playing).</summary>
    public void Observe(bool voice, bool playing) => (this.voice, this.playing) = (voice, playing);

    /// <summary>Ask paused something that ran (so a close should resume it).</summary>
    public bool WasRunning => paused is not null;

    /// <summary>The first pause of a session remembers what runs and gives it, to be paused now. Later pauses change
    /// nothing.</summary>
    public AskRunningMode? Pause()
    {
        if (active) return null;
        active = true;
        paused = !playing ? null : voice ? AskRunningMode.Voice : AskRunningMode.Steady;
        return paused;
    }

    /// <summary>What to play again (null: nothing), and the session ends. Only in the mode that was paused: voice is
    /// never played back into steady pace, or steady into voice, if the user changed mode meanwhile.</summary>
    public AskRunningMode? Resume() => Restart() is { } p && (p == AskRunningMode.Voice) == voice ? p : null;

    /// <summary>The page started again: what Ask had paused (it must come back as it was), and the session ends.</summary>
    public AskRunningMode? Restart()
    {
        var p = paused;
        End();
        return p;
    }

    /// <summary>The session ended with nothing to resume.</summary>
    public void End()
    {
        active = false;
        paused = null;
    }
}

public enum AskOutcomeKind { Ignore, Text, Done, CutOff, Failed }

/// <summary>What an event did to the answer. `Text`: the whole answer so far, or the failure's message.</summary>
public readonly record struct AskOutcome(AskOutcomeKind Kind, string Text = "")
{
    public static AskOutcome None { get; } = new(AskOutcomeKind.Ignore);
}

/// <summary>
/// The answer to the current question. Each question has an id; events from an older or closed question are ignored,
/// and nothing counts after the first done or failure. A failure after some text (the 30 s limit stopped a slow
/// answer) keeps the text, marked as cut off.
/// </summary>
public sealed class AskAnswer
{
    public const string CutOffMarker = " (cut off)";
    /// <summary>Shown when an answer was only a tool call written out as text.</summary>
    public const string ToolCallMessage = "The assistant tried to use a tool, such as web search, which Ask turns off. Ask again.";
    /// <summary>Added only when the chat Ask resumed is the presenter's own, which replays its tool lists.</summary>
    public const string ToolCallAdvice = " If this chat keeps doing it, set Continue in to A copy of the chat in Settings.";

    int id;
    bool ended = true;
    string text = "";

    /// <summary>What the card shows: a trailing half-written tag stays off it until the next piece settles it.</summary>
    public string Shown => text[..^ToolCallText.HeldBack(text)];

    /// <summary>This question ended because the assistant wrote a tool call out as text: the caller must stop the
    /// assistant, which would otherwise keep going and burn tokens.</summary>
    public bool StoppedToolCall { get; private set; }

    /// <summary>A new question: its id, for tagging its events.</summary>
    public int Begin()
    {
        ended = false;
        text = "";
        StoppedToolCall = false;
        return ++id;
    }

    /// <summary>The question was closed, cancelled or replaced: any events still coming are ignored.</summary>
    public void Drop()
    {
        id++;
        ended = true;
    }

    public bool IsCurrent(int question) => question == id && !ended;

    /// <summary>`assistant` names whose empty answer it was. The chat's id is for the app, not the card.</summary>
    public AskOutcome Take(ClaudeEvent e, int question, Assistant assistant = Assistant.Claude)
    {
        if (!IsCurrent(question)) return AskOutcome.None;
        switch (e)
        {
            case ClaudeEvent.Text t:
                text += t.Value;
                if (ToolCallText.CleanPrefix(text) is { } clean)
                {
                    // The answer is what came before the markup; anything after it never counts.
                    ended = StoppedToolCall = true;
                    text = clean;
                    return clean.Length == 0 ? new(AskOutcomeKind.Failed, ToolCallMessage) : new(AskOutcomeKind.Done, clean);
                }
                // Nothing to see yet is not an answer: the card stays on "thinking", where a failure can still be shown.
                return string.IsNullOrWhiteSpace(Shown) ? AskOutcome.None : new(AskOutcomeKind.Text, Shown);
            case ClaudeEvent.Done:
                End();
                return text.Length == 0 ? new(AskOutcomeKind.Failed, AskFailure.NoAnswer(assistant)) : new(AskOutcomeKind.Done, text);
            case ClaudeEvent.Failed f:
                End();
                if (text.Length == 0) return new(AskOutcomeKind.Failed, f.Message);
                text += CutOffMarker;
                return new(AskOutcomeKind.CutOff, text);
            default:
                return AskOutcome.None;
        }
    }

    void End()
    {
        ended = true;
        text = text.TrimEnd();
    }
}

/// <summary>Tool-call markup an assistant wrote out as plain text (ToolCallText.swift). Ask turns every tool off, but a
/// model may still write a call out as text, sometimes in a loop. The card must never show that.</summary>
public static partial class ToolCallText
{
    const string Names = "invoke|parameter|function_calls|tool_use|tool_result|tool_schema|tool_call";

    /// <summary>`&lt;`, an optional `/`, an optional namespace such as `antml:`, then a tool-call tag name. Ordinary
    /// angle brackets (`a &lt; b`, `&lt;3`, `&lt;b&gt;`) do not match.</summary>
    [GeneratedRegex("</?(?:[a-z0-9_-]+:)?(?:" + Names + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Markup();

    [GeneratedRegex("^</?(?:(?<space>[a-z0-9_-]+):)?(?<name>[a-z0-9_-]*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Half();

    /// <summary>Null when `text` has no tool-call markup. Otherwise the text before the first marker, trimmed.</summary>
    public static string? CleanPrefix(string text) => Markup().Match(text) is { Success: true } m ? text[..m.Index].Trim() : null;

    /// <summary>How many characters at the end of `text` are a half-written tag that could still grow into a marker:
    /// a trailing `&lt;`, `&lt;/`, `&lt;ant` or `&lt;inv`. Zero for anything else.</summary>
    public static int HeldBack(string text)
    {
        var lt = text.LastIndexOf('<');
        if (lt < 0 || Half().Match(text[lt..]) is not { Success: true } m) return 0;
        var could = !m.Groups["space"].Success || Names.Split('|').Any(n => n.StartsWith(m.Groups["name"].Value, StringComparison.OrdinalIgnoreCase));
        return could ? text.Length - lt : 0;
    }
}

/// <summary>One earlier question of this call and its answer, as the answer card showed them. `Heard`: what was heard for
/// that Ask; empty when it reused earlier words, or when AskMemory dropped it to stay under its cap.</summary>
public sealed record AskExchange(string Question, string Answer, string Heard = "");

/// <summary>The questions and answers of this call, so a follow-up Ask can be understood. Kept only in memory: the last
/// 5 answered exchanges, with the words heard for them. A failed, cancelled or nothing-heard Ask adds nothing. The heard
/// words are kept up to 8,000 characters in all, so a long call cannot grow a prompt without end.</summary>
public sealed class AskMemory
{
    public const int Limit = 5, HeardLimit = 8_000;
    readonly List<AskExchange> exchanges = [];
    public IReadOnlyList<AskExchange> Exchanges => exchanges;

    /// <summary>`heard`: nothing when the Ask reused words an earlier exchange already holds.</summary>
    public void Record(string question, AskOutcome outcome, string heard = "")
    {
        if (outcome.Kind is not (AskOutcomeKind.Done or AskOutcomeKind.CutOff)) return;
        exchanges.Add(new AskExchange(question, outcome.Text, heard));
        if (exchanges.Count > Limit) exchanges.RemoveAt(0);
        TrimHeard();
    }

    /// <summary>Another script was loaded: a new call.</summary>
    public void Clear() => exchanges.Clear();

    /// <summary>The oldest words go first, cut from their start; questions and answers stay.</summary>
    void TrimHeard()
    {
        var excess = exchanges.Sum(e => e.Heard.Length) - HeardLimit;
        for (var i = 0; excess > 0 && i < exchanges.Count; i++)
        {
            var h = exchanges[i].Heard;
            exchanges[i] = exchanges[i] with { Heard = Cut.Tail(h, h.Length - excess) };
            excess -= Math.Min(h.Length, excess);
        }
    }
}

/// <summary>Cuts text to a length without leaving half of a two-part character (an emoji) at the cut.</summary>
public static class Cut
{
    /// <summary>The last `length` characters at most.</summary>
    public static string Tail(string text, int length)
    {
        var from = text.Length - Math.Clamp(length, 0, text.Length);
        if (from > 0 && from < text.Length && char.IsLowSurrogate(text[from])) from++;
        return text[from..];
    }

    /// <summary>The first `length` characters at most.</summary>
    public static string Head(string text, int length)
    {
        var to = Math.Clamp(length, 0, text.Length);
        if (to > 0 && to < text.Length && char.IsHighSurrogate(text[to - 1])) to--;
        return text[..to];
    }
}

/// <summary>The question shown on the answer card: the caller's last line of what was sent, else its last line.</summary>
public static class AskQuestion
{
    public static string Pick(string transcript)
    {
        var lines = transcript.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var line = lines.LastOrDefault(l => l.StartsWith("Them: ")) ?? lines.LastOrDefault() ?? "";
        foreach (var label in new[] { "Them: ", "Me: " }) if (line.StartsWith(label)) return line[label.Length..];
        return line;
    }
}
