namespace Cueline.Core;

/// <summary>
/// What the Settings control panel and the tray menu show for the script and playback, so they read like the
/// strip's pill. Port of PanelState.swift.
/// </summary>
/// <param name="ScriptName">The loaded script's file name; null while the built-in sample shows.</param>
/// <param name="Voice">Follow my voice is chosen (the menu's Mode).</param>
/// <param name="Playing">Steady pace is running, or voice mode is listening.</param>
/// <param name="Factor">The steady pace factor, 0.80 to 1.50.</param>
/// <param name="StripVisible">The strip is showing.</param>
/// <param name="StripUsable">False once the strip can never be shown again in this run (its page kept stopping,
/// or could not load).</param>
public sealed record PanelState(string? ScriptName, bool Voice, bool Playing, double Factor, bool StripVisible, bool StripUsable = true)
{
    /// <summary>The Mode choices, in the menu's order and words.</summary>
    public static IReadOnlyList<string> Modes { get; } = ["Steady pace", "Follow my voice"];

    public int ModeIndex => Voice ? 1 : 0;
    public string ScriptTitle => ScriptName ?? "Sample script";
    public string PauseTitle => Playing ? "Pause" : "Resume";
    /// <summary>The show or hide control's title; it is disabled while the strip is unusable.</summary>
    public string StripTitle => !StripUsable ? "Strip unavailable" : StripVisible ? "Hide Strip" : "Show Strip";
    /// <summary>Voice mode moves with the voice, so pace does not apply there.</summary>
    public bool PaceEnabled => !Voice;
    // Swift's rounded() rounds halves away from zero; .NET's default would round 112.5 to 112.
    public string PaceText => Voice ? "Follows your voice" : $"{(int)Math.Round(Factor * 100, MidpointRounding.AwayFromZero)}%";
    /// <summary>The tray menu's pace line.</summary>
    public string PaceTitle => Voice ? "Pace: follows your voice" : $"Pace: {PaceText}";
}
