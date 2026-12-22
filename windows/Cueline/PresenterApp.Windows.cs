using Cueline.Core;
using Cueline.Native;
using Cueline.Windows;

namespace Cueline;

/// <summary>
/// The app's own windows (AppDelegate+Windows.swift): Open, Paste, Settings and the alerts open above the strip,
/// hidden from screen capture (CaptureGuard watches every window of this process), and when they close focus goes
/// back to the app that was in front.
/// </summary>
public sealed partial class PresenterApp
{
    IntPtr previous;
    /// <summary>Set while Settings closes for Open Script: closing it must not hand focus back yet.</summary>
    bool holdReturn;
    bool failureShown;
    /// <summary>The give-up message shown to the user, if any (for the windows check).</summary>
    internal string? FailureMessage { get; private set; }

    /// <summary>Call before one of Cueline's windows takes focus.</summary>
    public void RememberFrontmost()
    {
        var f = front.Current();
        if (f != IntPtr.Zero) previous = f;
    }

    public void ReturnToPrevious()
    {
        if (previous != IntPtr.Zero && Win32.IsWindow(previous)) Win32.SetForegroundWindow(previous);
        previous = IntPtr.Zero;
    }

    IntPtr menuFront;

    /// <summary>The tray menu is opening: remember the window that was in front before the tray was clicked.</summary>
    public void MenuOpening() => menuFront = front.CurrentVisible();

    /// <summary>The tray menu has closed and its item (if any) has run: give focus back from the hidden tray window
    /// (MenuFocus), unless the item opened a window.</summary>
    public void MenuClosed(bool itemOpensWindow)
    {
        var fg = Win32.GetForegroundWindow();
        var inTray = Win32.IsOurs(fg) && !Win32.IsWindowVisible(fg);
        if (MenuFocus.ShouldReturn(itemOpensWindow, inTray, menuFront != IntPtr.Zero && Win32.IsWindow(menuFront)))
            Win32.SetForegroundWindow(menuFront);
        menuFront = IntPtr.Zero;
    }

    /// <summary>The Settings window calls this when it closes: back to the app that was in front.</summary>
    public void SettingsClosed()
    {
        if (!holdReturn) ReturnToPrevious();
    }

    public void OpenScript() => OpenScript(rememberFront: true);

    void OpenScript(bool rememberFront)
    {
        if (rememberFront) RememberFrontmost();
        using (var owner = new TopOwner())
        using (var d = new OpenFileDialog
        {
            Title = "Open Script",
            Filter = "Scripts|" + string.Join(";", ScriptFile.Allowed.Select(e => "*." + e)),
            Multiselect = false,
            CheckFileExists = true,
            RestoreDirectory = true,
        })
        {
            if (d.ShowDialog(owner) == DialogResult.OK) LoadFile(d.FileName);
        }
        ReturnToPrevious();
    }

    /// <summary>Open Script in Settings: Settings closes without handing focus back, the Open dialog shows above
    /// the strip, and afterwards focus returns once, to the app that was in front before Settings opened.</summary>
    public void OpenScriptFromSettings()
    {
        var back = previous;
        holdReturn = true;
        settingsWindow?.Close();
        holdReturn = false;
        previous = back;
        OpenScript(rememberFront: false);
    }

    public void PasteScript()
    {
        string? text = null;
        try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
        catch (System.Runtime.InteropServices.ExternalException) { }
        if (string.IsNullOrWhiteSpace(text)) SetStatus("The clipboard has no text to use as a script.");
        else if (text.Length > ScriptFile.MaxTextChars) SetStatus(ScriptFile.PasteTooBigMessage);
        else Load("Pasted script.md", text);
    }

    /// <summary>Copies the AI prompt and says so on the strip for about 3 seconds.</summary>
    public void CopyPrompt()
    {
        try
        {
            Clipboard.SetText(ScriptPrompt.Build());
            SetStatus("AI prompt copied. Paste it into your AI agent.", 3);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            SetStatus("Could not copy the prompt. Try again.", 3);
        }
    }

    public void OpenSettings()
    {
        RememberFrontmost();
        settingsWindow ??= parts.Settings(this);
        settingsWindow.ShowRefused(RefusedKeys);
        settingsWindow.Show();
    }

    internal IHotKeys Keys => hotKeys;

    /// <summary>The Settings Speech list: the languages this PC recognises offline (VoiceMode.languages).</summary>
    public IReadOnlyList<string> SpeechLanguages() => voice.OfflineLanguages();

    /// <summary>The speech language in use: the stored choice while it is in `offline`, else the default.</summary>
    public string SpeechLanguageInUse(IReadOnlyList<string> offline) =>
        SpeechLanguage.Resolve(settings.SpeechLocale, System.Globalization.CultureInfo.CurrentUICulture.Name, offline);

    /// <summary>Tells the user, once, that the strip is gone for this run and how to get it back.</summary>
    void ShowStripFailure(StripProblem problem)
    {
        if (failureShown) return;
        failureShown = true;
        var (title, message) = StripFailure.For(problem);
        FailureMessage = message;
        RememberFrontmost();
        var quit = new TaskDialogButton("Quit Cueline");
        var page = new TaskDialogPage
        {
            Caption = "Cueline",
            Heading = title,
            Text = message,
            Icon = TaskDialogIcon.Warning,
            Buttons = { TaskDialogButton.OK, quit },
            DefaultButton = TaskDialogButton.OK,
        };
        using var owner = new TopOwner();
        if (TaskDialog.ShowDialog(owner, page) == quit) { Quit(); return; }
        if (!SettingsOpen) ReturnToPrevious();
    }

    /// <summary>A one-off message above everything (why the strip is not shown).</summary>
    void Tell(string text)
    {
        RememberFrontmost();
        using var owner = new TopOwner();
        TaskDialog.ShowDialog(owner, new TaskDialogPage
        {
            Caption = "Cueline",
            Heading = "The strip can't be shown",
            Text = text,
            Icon = TaskDialogIcon.Warning,
            Buttons = { TaskDialogButton.OK },
        });
        ReturnToPrevious();
    }
}
