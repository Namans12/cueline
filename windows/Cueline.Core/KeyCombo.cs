namespace Cueline.Core;

/// <summary>What a global key does. The settings file stores these by the Mac's names (see KeyActions.Name).</summary>
public enum KeyAction { Toggle, Back, Forward, Slower, Faster, ShowHide, Ask, History, Type, AskScreen }

public static class KeyActions
{
    /// <summary>Every action, in the Mac's order. When two share a combo, the later one is refused.</summary>
    public static IReadOnlyList<KeyAction> All { get; } = Enum.GetValues<KeyAction>();

    static readonly string[] Names = ["toggle", "back", "forward", "slower", "faster", "showHide", "ask", "history", "type", "askScreen"];
    static readonly string[] Titles = ["Pause or resume", "Back a line", "Forward a line", "Slower", "Faster", "Show or hide the strip", "Ask", "Show last answer", "Type a follow-up", "Ask about my screen"];

    public static string Name(KeyAction a) => Names[(int)a];
    public static KeyAction? Parse(string name) => Array.IndexOf(Names, name) is var i and >= 0 ? (KeyAction)i : null;

    /// <summary>The Settings window's label for the action.</summary>
    public static string Title(KeyAction a) => Titles[(int)a];
}

/// <summary>
/// A global key combination for RegisterHotKey, stored as a lowercase string such as "ctrl+alt+space" and shown as
/// "Ctrl+Alt+Space". Port of KeyCombo.swift with Windows keys: Ctrl, Alt, Shift and Win stand for Control, Option,
/// Shift and Command, and key codes are Windows virtual-key codes.
/// </summary>
public sealed class KeyCombo : IEquatable<KeyCombo>
{
    // RegisterHotKey's fsModifiers bits.
    public const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModWin = 0x8;
    /// <summary>Add to Modifiers when registering: a held key fires once, as Carbon hot keys do on the Mac.</summary>
    public const uint NoRepeat = 0x4000;

    public const string TakenMessage = "This key is taken by another app";
    public const string UnusableMessage = "That key can't be used. Try a letter, number, arrow, Space or F key.";
    public const string NeedsCtrlMessage = "Use Ctrl or Win with this key";
    public const string RecordHint = "Click a key, then press the new combination. Escape cancels.";

    static readonly Dictionary<string, (uint Code, string Label)> Named = new()
    {
        ["space"] = (0x20, "Space"), ["left"] = (0x25, "Left"), ["up"] = (0x26, "Up"),
        ["right"] = (0x27, "Right"), ["down"] = (0x28, "Down"),
    };

    /// <summary>The canonical stored form, e.g. "ctrl+alt+space".</summary>
    public string Canonical { get; }
    /// <summary>The Windows virtual-key code (VK_SPACE, VK_UP, 'A'..'Z', '0'..'9', VK_F1..VK_F12).</summary>
    public uint VirtualKey { get; }
    /// <summary>MOD_CONTROL, MOD_ALT, MOD_SHIFT and MOD_WIN as RegisterHotKey takes them.</summary>
    public uint Modifiers { get; }
    public bool Ctrl => (Modifiers & ModControl) != 0;
    public bool Alt => (Modifiers & ModAlt) != 0;
    public bool Shift => (Modifiers & ModShift) != 0;
    public bool Win => (Modifiers & ModWin) != 0;
    /// <summary>Plain English for Settings and the tray menu, e.g. "Ctrl+Alt+Up". Parses back to the same combo.</summary>
    public string Display { get; }

    KeyCombo(string canonical, uint vk, uint modifiers, string display)
    {
        Canonical = canonical; VirtualKey = vk; Modifiers = modifiers; Display = display;
    }

    /// <summary>Parses "ctrl+alt+space", "Ctrl+Alt+Space" or " alt + CTRL + space "; null when it is not usable.</summary>
    public static KeyCombo? Parse(string? s)
    {
        if (s is null) return null;
        var parts = s.ToLowerInvariant().Split('+').Select(p => p.Trim()).ToArray();
        if (parts.Length < 2) return null;
        uint mods = 0;
        foreach (var m in parts[..^1])
        {
            mods |= m switch
            {
                "ctrl" or "control" => ModControl,
                "alt" => ModAlt,
                "shift" => ModShift,
                "win" or "windows" => ModWin,
                _ => uint.MaxValue,
            };
            if (mods == uint.MaxValue) return null;
        }
        // Ctrl or Win is required: Shift or Alt alone would take ordinary typing and menu keys from every app.
        if ((mods & (ModControl | ModWin)) == 0) return null;
        if (Key(parts[^1]) is not { } key) return null;

        var names = new List<string>();
        var labels = new List<string>();
        void Add(uint bit, string name, string label)
        {
            if ((mods & bit) == 0) return;
            names.Add(name); labels.Add(label);
        }
        Add(ModControl, "ctrl", "Ctrl");
        Add(ModAlt, "alt", "Alt");
        Add(ModShift, "shift", "Shift");
        Add(ModWin, "win", "Win");
        names.Add(parts[^1]); labels.Add(key.Label);
        return new KeyCombo(string.Join("+", names), key.Code, mods, string.Join("+", labels));
    }

    /// <summary>The key part: a named key, a letter, a digit or F1 to F12.</summary>
    static (uint Code, string Label)? Key(string k)
    {
        if (Named.TryGetValue(k, out var named)) return named;
        if (k.Length == 1 && k[0] is >= 'a' and <= 'z') return ((uint)char.ToUpperInvariant(k[0]), k.ToUpperInvariant());
        if (k.Length == 1 && k[0] is >= '0' and <= '9') return (k[0], k);
        if (k.Length is 2 or 3 && k[0] == 'f' && k[1] != '0' && int.TryParse(k[1..], out var n) && n is >= 1 and <= 12)
            return ((uint)(0x70 + n - 1), "F" + n);
        return null;
    }

    /// <summary>The name of the key part for a virtual-key code, as Parse reads it; null for keys that cannot be used.</summary>
    static string? KeyName(uint vk)
    {
        foreach (var (name, v) in Named) if (v.Code == vk) return name;
        if (vk is >= 'A' and <= 'Z') return ((char)(vk + 32)).ToString();
        if (vk is >= '0' and <= '9') return ((char)vk).ToString();
        if (vk is >= 0x70 and <= 0x7B) return "f" + (vk - 0x70 + 1);
        return null;
    }

    /// <summary>A combo from a key pressed in the Settings key recorder; null if the key or modifiers are not usable.</summary>
    public static KeyCombo? FromKey(uint virtualKey, bool ctrl, bool alt, bool shift, bool win)
    {
        if (KeyName(virtualKey) is not { } key) return null;
        var parts = new List<string>();
        if (ctrl) parts.Add("ctrl");
        if (alt) parts.Add("alt");
        if (shift) parts.Add("shift");
        if (win) parts.Add("win");
        parts.Add(key);
        return Parse(string.Join("+", parts));
    }

    /// <summary>The actions whose combo an earlier action (in KeyActions.All order) already uses. On the Mac the
    /// second registration of a combo is refused by the system; RegisterHotKey refuses it too, but the app checks
    /// here first so the refusal is the same whatever order the keys are registered in.</summary>
    public static IReadOnlyList<KeyAction> Duplicates(IReadOnlyDictionary<KeyAction, KeyCombo> keys)
    {
        var seen = new HashSet<KeyCombo>();
        var refused = new List<KeyAction>();
        foreach (var a in KeyActions.All)
            if (keys.TryGetValue(a, out var c) && !seen.Add(c)) refused.Add(a);
        return refused;
    }

    public bool Equals(KeyCombo? other) => other is not null && other.Canonical == Canonical;
    public override bool Equals(object? obj) => Equals(obj as KeyCombo);
    public override int GetHashCode() => Canonical.GetHashCode();
    public override string ToString() => Canonical;
}
