namespace Cueline.Core;

/// <summary>What kind of call the presenter is on (AskMode.swift). A mode adds a sentence to the rules Ask sends, so the
/// answers lean the right way. General adds nothing.</summary>
public enum AskMode { General, Sales, Demo, Interview, Support }

public static class AskModes
{
    public static IReadOnlyList<AskMode> All { get; } = Enum.GetValues<AskMode>();

    /// <summary>What the settings file holds.</summary>
    public static string Name(this AskMode m) => m.ToString().ToLowerInvariant();
    public static AskMode? Parse(string? name) => All.Where(m => m.Name() == name).Select(m => (AskMode?)m).FirstOrDefault();

    /// <summary>The name in Settings.</summary>
    public static string DisplayName(this AskMode m) => m.ToString();

    /// <summary>What the assistant is told about this kind of call.</summary>
    public static string Instructions(this AskMode m) => m switch
    {
        AskMode.Sales => "Focus on value and the customer's needs, and handle objections calmly.",
        AskMode.Demo => "Explain features simply and suggest what to show next.",
        AskMode.Interview => "Answer as a candidate would, with clear examples.",
        AskMode.Support => "Be patient, give clear fix steps, and confirm understanding.",
        _ => "",
    };
}
