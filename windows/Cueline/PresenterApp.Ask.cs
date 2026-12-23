using System.Diagnostics;
using Cueline.Core;

namespace Cueline;

/// <summary>Ask in the app (AskController.swift): what AskController needs from the strip, the voice mode and the
/// settings, and where its clicks and key come in.</summary>
public sealed partial class PresenterApp : IAskHost
{
    readonly AskController ask;
    readonly IAskEars ears;
    int askPage;   // the page start (PageSession.Generation) Ask last knew

    internal AskController Ask => ask;

    Plugin.PluginActions? plugin;

    /// <summary>The Claude Code plugin's pipe. Not in the checks unless they ask, with a name of their own, so they
    /// never get a call meant for the Cueline that is open.</summary>
    internal void StartPlugin(string? pipeName = null) => plugin ??= new(this, pipeName ?? Plugin.PluginPipe.DefaultName);

    double IAskHost.Now => Stopwatch.GetElapsedTime(0).TotalSeconds;
    void IAskHost.Pause() => Send("pause");
    void IAskHost.Resume() => Send("play");
    void IAskHost.EndedByRestart(AskRunningMode was) => voice.AskEndedByRestart(was);

    bool IAskHost.BeginTyping() => window.IsShown && typing.Begin(front.CurrentVisible());
    void IAskHost.EndTyping(bool hiding) => typing.End();

    void IAskHost.ChatChanged() => Changed?.Invoke();

    async void IAskHost.TakePicture(Action<ScreenShot?> then) => then(await Cueline.Ask.ScreenCapture.Take());

    /// <summary>The file can be up to 4 MB of text, so it is read off the UI thread.</summary>
    async void IAskHost.ReadChat(string id, Action<string?> then) => then(await Task.Run(() => Cueline.Ask.ChatFiles.Excerpt(id).Text));

    async void IAskHost.SaveRecap(string folder, string title, DateTime at, string markdown, Action<string?> then) =>
        then(await Task.Run(() => Cueline.Ask.RecapWriter.Write(markdown, title, at, folder).Failure));

    IDisposable IAskHost.After(double seconds, Action action)
    {
        var t = new System.Windows.Forms.Timer { Interval = Math.Max(1, (int)(seconds * 1000)) };
        t.Tick += (_, _) => { t.Dispose(); action(); };   // disposed first, so it runs once
        t.Start();
        return t;
    }

    /// <summary>Settings and the tray: who Ask hears. The strip's hear pill goes the same way.</summary>
    public void SetHearing(Hearing h) => ask.SetHearing(h);

    void AskClicked(AskClick c)
    {
        switch (c)
        {
            case AskClick.Press: ask.Press(); break;
            case AskClick.HearSwitch: ask.HearSwitch(); break;
            case AskClick.Cancel: ask.Cancel(); break;
            case AskClick.Close: ask.Close(); break;
            case AskClick.Older: ask.PageHistory(-1); break;
            case AskClick.Newer: ask.PageHistory(1); break;
            case AskClick.Type: ask.OpenTyping(); break;
            case AskClick.TypeClose: ask.CloseTyping(); break;
            case AskClick.TypeActivity: ask.TypingActivity(); break;
        }
    }

    /// <summary>The page's web process died, or the page started again: Ask stops before the new page is set up.</summary>
    void AskFollowsPage()
    {
        if (askPage == session.Generation) return;
        askPage = session.Generation;
        ask.PageRestarted();
    }
}
