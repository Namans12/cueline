using Cueline.Core;
using static Cueline.Checks.Checks;
using C = Cueline.Core.PageCommand;

namespace Cueline.Checks;

/// <summary>What the app does with the page's messages, in the Mac's order, and starting the page again after its
/// web process dies.</summary>
static class PageChecks
{
    static PageSession Session(PresenterSettings s) => new(() => s);

    public static void Run()
    {
        Check("the page's first load is its sample, then the stored script comes back and is restored", () =>
        {
            Equal(LoadedStep.PageReady, PageLifecycle.Step(PagePhase.WaitingForSample, hasPending: false));
            Equal(LoadedStep.PageReady, PageLifecycle.Step(PagePhase.WaitingForSample, hasPending: true));
            Equal(LoadedStep.FinishRestore, PageLifecycle.Step(PagePhase.Restoring, hasPending: true));
            Equal(LoadedStep.FinishRestore, PageLifecycle.Step(PagePhase.Restoring, hasPending: false));
        });

        Check("a script we asked for is recorded; a load nobody asked for means the page started again", () =>
        {
            Equal(LoadedStep.Record, PageLifecycle.Step(PagePhase.Live, hasPending: true));
            Equal(LoadedStep.Restart, PageLifecycle.Step(PagePhase.Live, hasPending: false), "a reload's sample must not stay up");
        });

        Check("only a web process that ended counts toward the budget; a hung renderer does not (as on the Mac)", () =>
        {
            Equal(WebRecovery.NewEnvironment, WebFailures.For(WebFailure.BrowserExited));
            Equal(WebRecovery.Reload, WebFailures.For(WebFailure.RendererExited));
            Equal(WebRecovery.None, WebFailures.For(WebFailure.RendererUnresponsive));
            Equal(WebRecovery.None, WebFailures.For(WebFailure.Other));
        });

        Check("a restart that fails counts as one more death, so the budget still decides when to give up", () =>
        {
            var page = Session(new PresenterSettings());
            var at = 0.0;
            // The browser process ends, then making the new environment fails twice: three deaths, three tries.
            for (var i = 0; i < 3; i++) Expect(page.Died(at += 1).Single() is C.Reload, $"try {i + 1}");
            Expect(page.Died(at += 1).Single() is C.GiveUp, "a fourth within the minute gives up");
        });

        Check("the page is started again at most 3 times a minute, then the app gives up", () =>
        {
            var b = new RestartBudget();
            Expect(b.Allow(0) && b.Allow(10) && b.Allow(20));
            Expect(!b.Allow(30), "a fourth death within a minute");
            Expect(!b.Allow(59.9));
            Expect(b.Allow(60.5), "the first restart is more than a minute old");
            var slow = new RestartBudget();
            for (var i = 0; i < 10; i++) Expect(slow.Allow(i * 61), "one a minute is always allowed");
        });

        Check("start-up order: wait for the sample, configure, then load the stored script, then restore its line", () =>
        {
            var s = new PresenterSettings { Factor = 1.2, LastScript = new LastScript("talk.md", "hello", 7) };
            var page = Session(s);
            Equal(PagePhase.WaitingForSample, page.Phase);
            Expect(!page.SavesFrame, "nothing is saved before the page is up");
            Equal<C[]>([new C.Configure(RedrawLook: true), new C.VoicePageStarted(), new C.LoadScript("talk.md", "hello")],
                       page.Message("""{"type":"loaded","title":"Sample script","lines":6}""").ToArray());
            Equal(PagePhase.Restoring, page.Phase);
            Equal(0, page.Message("""{"type":"position","line":0,"factor":1,"playing":false,"mode":"steady"}""").OfType<C.Save>().Count(),
                  "positions before the restore belong to line 0 and are not saved");
            Equal<C[]>([new C.Restore(7, 1.2, page.Generation)], page.Message("""{"type":"loaded","title":"talk","lines":3}""").ToArray());
            Equal(PagePhase.Live, page.Phase);
            Expect(!page.TrustPositions, "not until the restore call has run");
            page.RestoreDone(page.Generation);
            Expect(page.TrustPositions);
            var cmds = page.Message("""{"type":"position","line":9,"factor":1.3,"playing":true,"mode":"steady"}""");
            Expect(cmds.Contains(new C.Save()) && cmds.Contains(new C.Refresh()));
            Expect(s.LastScript!.Line == 9 && s.Factor == 1.3 && page.PagePlaying && page.PageFactor == 1.3);
            Equal("presenter.restore({\"line\":7,\"factor\":1.2})", new C.Restore(7, 1.2, 0).Js);
            Equal("presenter.load(\"a.md\",\"b\")", new C.LoadScript("a.md", "b").Js);
        });

        Check("with no stored script the sample stays and positions count at once", () =>
        {
            var s = new PresenterSettings();
            var page = Session(s);
            Equal<C[]>([new C.Configure(true), new C.VoicePageStarted()], page.Message("""{"type":"loaded"}""").ToArray());
            Expect(page.Phase == PagePhase.Live && page.TrustPositions);
        });

        Check("a script the app loads is recorded with its recents when the page has it", () =>
        {
            var s = new PresenterSettings();
            var page = Session(s);
            page.Message("""{"type":"loaded"}""");
            Equal<C[]>([new C.LoadScript("new.md", "text")], page.Load("new.md", "text").ToArray());
            Equal<C[]>([new C.VoiceScriptLoaded(), new C.Save(), new C.SetStatus(""), new C.Refresh()],
                       page.Message("""{"type":"loaded","title":"new"}""").ToArray());
            Equal(new LastScript("new.md", "text", 0), s.LastScript);
            Equal("new.md", s.Recents[0].Name);
        });

        Check("a load nobody asked for while live is a restarted page: configure and restore again", () =>
        {
            var s = new PresenterSettings { LastScript = new LastScript("talk.md", "hello", 4) };
            var page = Session(s);
            page.Message("""{"type":"loaded"}""");
            page.Message("""{"type":"loaded"}""");
            page.RestoreDone(page.Generation);
            var gen = page.Generation;
            Equal<C[]>([new C.Configure(true), new C.VoicePageStarted(), new C.LoadScript("talk.md", "hello")],
                       page.Message("""{"type":"loaded"}""").ToArray());
            Expect(page.Generation > gen && !page.TrustPositions);
            page.RestoreDone(gen);
            Expect(!page.TrustPositions, "a restore from before the restart is not trusted");
        });

        Check("the page's web process dying reloads it, 3 times a minute, then gives up", () =>
        {
            var s = new PresenterSettings { LastScript = new LastScript("talk.md", "hello", 4) };
            var page = Session(s);
            page.Message("""{"type":"loaded"}""");
            page.Message("""{"type":"loaded"}""");
            page.RestoreDone(page.Generation);
            Equal<C[]>([new C.Reload()], page.Died(100).ToArray());
            Expect(page.Phase == PagePhase.WaitingForSample && !page.TrustPositions && !page.SavesFrame);
            Expect(page.Message("""{"type":"loaded"}""").Last() is C.LoadScript, "the script comes back after a reload");
            Equal<C[]>([new C.Reload()], page.Died(110).ToArray());
            Equal<C[]>([new C.Reload()], page.Died(120).ToArray());
            Equal<C[]>([new C.GiveUp("its web content stopped 3 times within a minute")], page.Died(130).ToArray());
        });

        Check("errors, drops, settings and logs from the page", () =>
        {
            var s = new PresenterSettings { LastScript = new LastScript("talk.md", "hello", 4) };
            var page = Session(s);
            page.Message("""{"type":"loaded"}""");
            Equal<C[]>([new C.SetStatus("Bad front matter.")], page.Message("""{"type":"error","message":"Bad front matter."}""").ToArray());
            Expect(page.Phase == PagePhase.Live && !page.TrustPositions, "a stored script that fails is not restored");
            Equal<C[]>([new C.SetStatus("Something went wrong with that script.")], page.Message("""{"type":"error"}""").ToArray());
            Equal<C[]>([new C.OpenSettings()], page.Message("""{"type":"openSettings"}""").ToArray());
            Equal<C[]>([new C.ReadDrop("talk.docx")], page.Message("""{"type":"dropRequest","name":"talk.docx"}""").ToArray());
            Equal<C[]>([new C.Log("hi")], page.Message("""{"type":"log","text":"hi"}""").ToArray());
            Equal(0, page.Message("""{"type":"mystery"}""").Count);
            Equal(0, page.Message("not json").Count);
            Equal(0, page.Message("\"a string\"").Count);
        });

        Check("position messages feed the voice mode and keep odd values out", () =>
        {
            var s = new PresenterSettings();
            var page = Session(s);
            page.Message("""{"type":"loaded"}""");
            var cmds = page.Message("""{"type":"position","line":2.5,"factor":"fast","playing":true,"mode":"voice"}""");
            Equal(new C.VoicePosition("voice", true), cmds[0]);
            Expect(s.Factor == 1.0 && page.PageFactor == 1.0, "a factor that is not a number is ignored");
            page.Message("""{"type":"position","factor":9}""");
            Expect(s.Factor == 1.5 && page.PageFactor == 9, "the stored pace is clamped");
        });
    }
}
