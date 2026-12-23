using System.Runtime.InteropServices;
using Cueline.Core;
using Timer = System.Windows.Forms.Timer;

namespace Cueline;

/// <summary>
/// Global keys (HotKeys.swift) through RegisterHotKey on a message-only window, so they never take focus and the
/// pressed key is not passed on to the app in front. A held key fires once (MOD_NOREPEAT), as Carbon hot keys do.
/// Windows does not say when a hot key comes up, which only Ask and the screen key need (a hold cancels), so the
/// one that was pressed is looked at until it is up. No keyboard hook: Cueline never sees any other key.
/// A combo an action above already uses is refused first (KeyCombo.Duplicates), so the refusal does not depend on
/// the order of registration; a combo another app holds is refused by Windows. Both come back from Register for
/// Settings to show.
/// </summary>
sealed class HotKeys : NativeWindow, IHotKeys
{
    const int WM_HOTKEY = 0x0312;
    static readonly IntPtr HWND_MESSAGE = new(-3);

    readonly Action<KeyAction, bool> fire;
    readonly List<int> registered = [];
    readonly Timer askUp = new() { Interval = 30 };
    readonly Dictionary<KeyAction, uint> askKeys = [];
    KeyAction held;   // the one being looked at

    /// <summary>`fire` gets each key as it goes down (true), and Ask's and the screen key as they come up (false).</summary>
    public HotKeys(Action<KeyAction, bool> fire)
    {
        this.fire = fire;
        askUp.Tick += (_, _) =>
        {
            if (GetAsyncKeyState((int)askKeys.GetValueOrDefault(held)) < 0) return;
            askUp.Stop();
            fire(held, false);
        };
        CreateHandle(new CreateParams { Caption = "Cueline keys", Parent = HWND_MESSAGE });
    }

    /// <summary>The actions registered at the last Register, for the self-check.</summary>
    public int Registered => registered.Count;

    public IReadOnlyList<KeyAction> Register(IReadOnlyDictionary<KeyAction, KeyCombo> keys)
    {
        UnregisterAll();
        var duplicates = KeyCombo.Duplicates(keys);
        var refused = new List<KeyAction>();
        foreach (var a in KeyActions.All)
        {
            if (!keys.TryGetValue(a, out var combo)) continue;
            var id = (int)a + 1;   // ids from 1: 0 is a valid id but reads like "none"
            if (!duplicates.Contains(a) && RegisterHotKey(Handle, id, combo.Modifiers | KeyCombo.NoRepeat, combo.VirtualKey))
            {
                registered.Add(id);
                if (a is KeyAction.Ask or KeyAction.AskScreen) askKeys[a] = combo.VirtualKey;
            }
            else
                refused.Add(a);
        }
        if (refused.Count > 0) Log.Write("keys refused: " + string.Join(", ", refused.Select(KeyActions.Name)));
        return refused;
    }

    public void UnregisterAll()
    {
        if (Handle == IntPtr.Zero) { registered.Clear(); return; }
        foreach (var id in registered) UnregisterHotKey(Handle, id);
        registered.Clear();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            var id = m.WParam.ToInt32() - 1;
            if (id >= 0 && id < KeyActions.All.Count && registered.Contains(id + 1))
            {
                var a = KeyActions.All[id];
                if (a is KeyAction.Ask or KeyAction.AskScreen)
                {
                    if (askUp.Enabled) return;   // the other one is still down
                    held = a;
                    askUp.Start();
                }
                fire(a, true);
            }
            return;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        askUp.Dispose();
        UnregisterAll();
        DestroyHandle();
    }

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vk);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
