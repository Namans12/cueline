namespace Cueline.Core;

/// <summary>
/// The Settings key recorder's decisions (`captured` in SettingsKeys.swift), from a key press to a combo. On
/// Windows a modifier pressed on its own also arrives as a key press; the recorder waits for the real key then.
/// </summary>
public static class KeyRecorder
{
    public enum Kind { Wait, Cancel, Recorded, Refused }

    /// <summary>What a key press does while recording: Wait (a modifier alone), Cancel (Escape), Recorded with the
    /// combo, or Refused with the message to show next to the key.</summary>
    public sealed record Result(Kind Kind, KeyCombo? Combo = null, string? Message = null);

    public const uint VkEscape = 0x1B;

    /// <summary>A second action that uses a combo an action above it already uses (KeyCombo.Duplicates).</summary>
    public const string DuplicateMessage = "Already used by a key above";

    // Shift, Ctrl, Alt (either side), the Windows keys, Caps Lock, Num Lock and Scroll Lock.
    static readonly uint[] Modifiers = [0x10, 0x11, 0x12, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C, 0x14, 0x90, 0x91];

    public static Result Press(uint virtualKey, bool ctrl, bool alt, bool shift, bool win)
    {
        if (virtualKey == VkEscape) return new(Kind.Cancel);
        if (Modifiers.Contains(virtualKey)) return new(Kind.Wait);
        if (KeyCombo.FromKey(virtualKey, ctrl, alt, shift, win) is { } combo) return new(Kind.Recorded, combo);
        return new(Kind.Refused, Message: ctrl || win ? KeyCombo.UnusableMessage : KeyCombo.NeedsCtrlMessage);
    }

    /// <summary>The message next to an action's key after registering: empty when it works, DuplicateMessage when an
    /// action above uses the same combo, else KeyCombo.TakenMessage (another app has it).</summary>
    public static string Refusal(KeyAction action, IReadOnlyDictionary<KeyAction, KeyCombo> keys, IReadOnlyList<KeyAction> refused)
    {
        if (!refused.Contains(action)) return "";
        return KeyCombo.Duplicates(keys).Contains(action) ? DuplicateMessage : KeyCombo.TakenMessage;
    }
}
