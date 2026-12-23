namespace Cueline.Core;

/// <summary>The four one-tap prompts on the Ask card (AskPresets.swift). Each is a ready-made instruction, so the
/// presenter taps a chip instead of waiting for a caller's question.</summary>
public enum AskPreset { Say, Followups, Check, Sumup }

public static class AskPresets
{
    public static IReadOnlyList<AskPreset> All { get; } = Enum.GetValues<AskPreset>();

    /// <summary>What the page posts, so it never changes.</summary>
    public static string Id(this AskPreset p) => p switch
    {
        AskPreset.Say => "say",
        AskPreset.Followups => "followups",
        AskPreset.Check => "check",
        _ => "sumup",
    };

    public static AskPreset? Parse(string? id) => All.Where(p => p.Id() == id).Select(p => (AskPreset?)p).FirstOrDefault();

    /// <summary>The chip's text, and the question line on the answer card.</summary>
    public static string Label(this AskPreset p) => p switch
    {
        AskPreset.Say => "What should I say?",
        AskPreset.Followups => "Follow-ups",
        AskPreset.Check => "Fact check",
        _ => "Sum up",
    };

    /// <summary>What the assistant is asked to do. Each fits the answer rules (short, or numbered steps). Fact check can
    /// only use what the model knows: the rules turn web search off, so it says so.</summary>
    public static string Instruction(this AskPreset p) => p switch
    {
        AskPreset.Say => "Tell me what to say next, in at most 3 short sentences that I can say aloud. Use my script lines when they cover it.",
        AskPreset.Followups => "Give me 3 short questions I could ask the caller next, as numbered steps, one short line each.",
        AskPreset.Check => "Check the last claim made on the call. Say in a sentence or two whether it is right. " +
            "You cannot look anything up, so say so when you cannot tell.",
        _ => "Sum up this call so far, from the earlier questions, answers and heard text, in at most 4 short numbered lines.",
    };
}

/// <summary>What the presenter asked Ask to do instead of answering the caller's last question.</summary>
/// <param name="Label">The question line of the answer card, and the question in the call's history.</param>
/// <param name="Remembered">The question in the call's memory, which later prompts read.</param>
/// <param name="Instruction">What goes into the prompt after "Asked for:".</param>
public sealed record AskRequest(string Label, string Remembered, string Instruction)
{
    /// <summary>The most characters of a typed follow-up that are sent, and about how many the card shows.</summary>
    public const int TypedLimit = 500, TypedShown = 80;

    public static AskRequest Preset(AskPreset p) => new(p.Label(), p.Label(), p.Instruction());

    /// <summary>What the presenter typed, as one line; null when nothing is left once it is trimmed.</summary>
    public static AskRequest? Typed(string raw)
    {
        var line = new string([.. raw.Select(c => c is '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029' ? ' ' : c)]);
        var text = Cut.Head(line.Trim(), TypedLimit).Trim();
        if (text.Length == 0) return null;
        return new(text.Length <= TypedShown ? text : Cut.Head(text, TypedShown - 1).TrimEnd() + "\u2026", text, text);
    }
}
