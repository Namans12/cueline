using Cueline.Core;
using Cueline.Strip;

namespace Cueline;

/// <summary>Runs what PageSession asks for, in order (the message handling of AppDelegate.swift), and the drop.</summary>
public sealed partial class PresenterApp
{
    string? dropPath;
    int revealed = -1;   // the page start (PageSession.Generation) that has been shown

    /// <summary>The page starts see-through (StripWeb.HiddenAtStart): show it once it is as the user left it.</summary>
    void RevealWhenSettled()
    {
        if (!session.Settled || revealed == session.Generation) return;
        revealed = session.Generation;
        _ = web.Run(StripWeb.Reveal);
        voice.ScriptRestored();
    }

    void Run(IReadOnlyList<PageCommand> commands)
    {
        AskFollowsPage();
        foreach (var c in commands)
        {
            switch (c)
            {
                case PageCommand.Configure:
                    ApplyLook();
                    ConfigurePage();
                    ask.PageReady();
                    ShowEarlyStatus();
                    break;
                case PageCommand.VoicePageStarted:
                    voice.PageStarted();
                    break;
                case PageCommand.LoadScript l:
                    _ = web.Run(l.Js);
                    break;
                case PageCommand.Restore r:
                    // Positions are trusted only once the restore has run, and only if the page has not started again.
                    _ = RestoreThen(r);
                    break;
                case PageCommand.VoiceScriptLoaded:
                    voice.ScriptLoaded();
                    ask.ScriptLoaded();
                    break;
                case PageCommand.VoicePosition p:
                    voice.PagePosition(p.Mode, p.Playing);
                    ask.Position(p.Mode, p.Playing);
                    break;
                case PageCommand.Save:
                    Save();
                    break;
                case PageCommand.SetStatus s:
                    SetStatus(s.Text);
                    break;
                case PageCommand.Refresh:
                    RaiseChanged();
                    break;
                case PageCommand.OpenSettings:
                    OpenSettings();   // a click on the strip's logo or wordmark
                    break;
                case PageCommand.SwitchLook:
                    var look = settings.Clone();   // a click on the strip's look pill; Settings follows through Changed
                    look.SwitchLook();
                    Apply(look);
                    break;
                case PageCommand.ReadDrop d:
                    ReadDrop(d.Name);
                    break;
                case PageCommand.Ask a:
                    AskClicked(a.Click);
                    break;
                case PageCommand.AskFor f:
                    ask.Request(f.Preset);
                    break;
                case PageCommand.AskTyped t:
                    ask.SendTyped(t.Text);
                    break;
                case PageCommand.AskTypeBox b:
                    typing.SetBox(b.Box);
                    break;
                case PageCommand.AskContext x:
                    ask.Context(x.Script);
                    break;
                case PageCommand.Log l:
                    Log.Write("page: " + l.Text);
                    break;
                case PageCommand.Reload:
                    Log.Write("the strip's web content stopped; loading it again");
                    web.Reload();
                    break;
                case PageCommand.GiveUp g:
                    GiveUp(g.Reason);
                    break;
            }
        }
        RevealWhenSettled();
    }

    async Task RestoreThen(PageCommand.Restore r)
    {
        await web.Run(r.Js);
        session.RestoreDone(r.Generation);
        RevealWhenSettled();
    }

    /// <summary>The page cannot be shown again in this run: hide the strip so no invisible window is left, and
    /// tell the user once.</summary>
    void GiveUp(string why, StripProblem problem = StripProblem.Stopped)
    {
        Log.Write("the strip cannot be shown: " + why);
        if (!StripUsable) return;
        StripUsable = false;
        window.HideStrip();
        RaiseChanged();
        window.BeginInvoke(() => ShowStripFailure(problem));   // not from inside WebView2's callback
    }

    // ---- drops ----
    // The strip window takes the drop (WebView2 has no window of its own here). The page shows "Drop to load"
    // while a file is over it, then checks the name (requestDrop): a refused type gets its message in the pill, a
    // script file comes back as dropRequest and is read here from the path the drop gave.

    void DropHint(bool on) =>
        _ = web.Run($"document.documentElement.classList.toggle('dragging', {(on ? "true" : "false")})");

    void Dropped(string? path)
    {
        DropHint(false);
        dropPath = path;
        Send("requestDrop", path is null ? "" : Path.GetFileName(path));
    }

    void ReadDrop(string? name)
    {
        var path = dropPath;
        dropPath = null;
        if (path is null || (!string.IsNullOrEmpty(name) && name != Path.GetFileName(path)))
        {
            Log.Write("dropRequest: no dropped file to read");
            SetStatus(ScriptFile.DropUnreadableMessage);
            return;
        }
        LoadFile(path);
    }
}
