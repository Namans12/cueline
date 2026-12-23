using Cueline.Core;
using static Cueline.Checks.Checks;
using C = Cueline.Core.PageCommand;

namespace Cueline.Checks;

/// <summary>What the app does with the page's messages, in the Mac's order, and starting the page again after its
/// web process dies.</summary>
static class PageChecks
{
    static PageSession Session(PresenterSettings s) => new(() => s);

    const string Loaded = """{"type":"loaded"}""";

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

        Check("Ask's clicks and script lines reach the app, whatever they hold", () =>
        {
            var page = new PageSession(() => new PresenterSettings());
            Equal<C[]>([new C.Ask(AskClick.Press)], page.Message("""{"type":"askPress"}""").ToArray());
            Equal<C[]>([new C.Ask(AskClick.HearSwitch)], page.Message("""{"type":"hearSwitch"}""").ToArray());
            Equal<C[]>([new C.Ask(AskClick.Cancel)], page.Message("""{"type":"askCancel"}""").ToArray());
            Equal<C[]>([new C.Ask(AskClick.Close)], page.Message("""{"type":"askClose"}""").ToArray());
            Equal<C[]>([new C.Ask(AskClick.Older)], page.Message("""{"type":"askOlder"}""").ToArray());
            Equal<C[]>([new C.Ask(AskClick.Newer)], page.Message("""{"type":"askNewer"}""").ToArray());
            Equal<C[]>([new C.Ask(AskClick.Type)], page.Message("""{"type":"askType"}""").ToArray());
            Equal<C[]>([new C.Ask(AskClick.TypeClose)], page.Message("""{"type":"askTypeClose"}""").ToArray());
            Equal<C[]>([new C.Ask(AskClick.TypeActivity)], page.Message("""{"type":"askTypeActivity"}""").ToArray());
            Equal<C[]>([new C.AskTyped("hi")], page.Message("""{"type":"askTyped","text":"hi"}""").ToArray());
            Equal<C[]>([new C.AskTypeBox(new RectD(1, 2, 30, 4))], page.Message("""{"type":"askTypeBox","x":1,"y":2,"w":30,"h":4}""").ToArray());
            foreach (var bad in new[] { "\"w\":0,\"h\":4", "\"w\":\"9\",\"h\":4", "\"w\":9", "\"w\":100000,\"h\":4" }) Equal(0, page.Message($$"""{"type":"askTypeBox","x":1,"y":2,{{bad}}}""").Count);
            Equal<C[]>([new C.AskFor(AskPreset.Sumup)], page.Message("""{"type":"askPreset","preset":"sumup"}""").ToArray());
            foreach (var bad in new[] { "\"x\"", "7", "null" }) Equal<C[]>([], page.Message("{\"type\":\"askPreset\",\"preset\":" + bad + "}").ToArray());
            ScriptContext Read(string json) => ((C.AskContext)page.Message(json).Single()).Script;
            var s = Read("""{"type":"askContext","title":"T","section":"S","lines":["a","b"],"current":1}""");
            Expect(s is { Title: "T", Section: "S", Current: 1 } && s.Lines.SequenceEqual(["a", "b"]));
            Equal(1, Read("""{"type":"askContext","lines":["a","b"],"current":9}""").Current);
            Expect(Read("""{"type":"askContext","title":7,"lines":{},"current":"x"}""") is { Title: "", Lines.Count: 0, Current: 0 });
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

        Check("a script chosen before the page is ready is loaded instead of the stored one", () =>
        {
            var s = new PresenterSettings { LastScript = new LastScript("old.md", "old", 4) };
            var page = Session(s);
            page.Load("first.md", "first");
            page.Load("new.md", "new");
            Equal(new C.LoadScript("new.md", "new"), page.Message(Loaded).OfType<C.LoadScript>().SingleOrDefault());
            Expect(page.Message(Loaded).Contains(new C.Save()), "and recorded");
            Equal(new LastScript("new.md", "new", 0), s.LastScript);
            Expect(page.TrustPositions);
        });

        Check("a script chosen while the stored one is coming back wins", () =>
        {
            var s = new PresenterSettings { LastScript = new LastScript("old.md", "old", 4) };
            var page = Session(s);
            page.Message(Loaded);
            var sent = page.Load("new.md", "new").Concat(page.Message(Loaded)).ToArray();
            Equal(1, sent.Count(c => c is C.LoadScript { Name: "new.md" }));
            Equal(0, sent.Count(c => c is C.Restore), "the old line is not restored into the new script");
            page.Message(Loaded);
            Equal("new.md", s.LastScript!.Name);
            Expect(page.Phase == PagePhase.Live && page.TrustPositions);
        });

        Check("a script chosen just before or after the page stops is loaded once it is back", () =>
        {
            foreach (var before in new[] { true, false })
            {
                var s = new PresenterSettings { LastScript = new LastScript("old.md", "old", 4) };
                var page = Session(s);
                page.Message(Loaded);
                page.Message(Loaded);
                page.RestoreDone(page.Generation);
                if (before) page.Load("new.md", "new");
                page.Died(1);
                if (!before) page.Load("new.md", "new");
                Equal(new C.LoadScript("new.md", "new"), page.Message(Loaded).OfType<C.LoadScript>().Single(), $"before: {before}");
                page.Message(Loaded);
                Equal("new.md", s.LastScript!.Name);
            }
        });

        Check("two scripts chosen one after the other: the second one wins, and the page is not started again", () =>
        {
            var s = new PresenterSettings();
            var page = Session(s);
            page.Message(Loaded);
            var gen = page.Generation;
            var sent = page.Load("a.md", "a").Concat(page.Load("b.md", "b")).ToList();
            for (var i = 0; i < sent.Count(c => c is C.LoadScript) && i < 5; i++) sent.AddRange(page.Message(Loaded));
            Equal("b.md", sent.OfType<C.LoadScript>().Last().Name);
            Equal("b.md", s.LastScript!.Name);
            Equal(gen, page.Generation, "not taken for a page that started again");
        });

        Check("a script chosen at start that cannot be used says why, and the stored one comes back", () =>
        {
            var s = new PresenterSettings { LastScript = new LastScript("old.md", "old", 4) };
            var page = Session(s);
            page.Load("bad.md", "bad");
            page.Message(Loaded);
            Equal<C[]>([new C.LoadScript("old.md", "old"), new C.SetStatus("Bad.")],
                       page.Message("""{"type":"error","message":"Bad."}""").ToArray());
            Equal<C[]>([new C.Restore(4, 1, page.Generation)], page.Message(Loaded).ToArray());
            var early = Session(s);
            early.Load("new.md", "new");
            Equal<C[]>([new C.SetStatus("Bad.")], early.Message("""{"type":"error","message":"Bad."}""").ToArray(), "before the page is ready");
            Equal(PagePhase.WaitingForSample, early.Phase);
        });

        Check("a script that stops the page is tried once more, then the stored one comes back", () =>
        {
            var s = new PresenterSettings { LastScript = new LastScript("old.md", "old", 4) };
            var page = Session(s);
            page.Load("bad.md", "bad");
            Equal("bad.md", page.Message(Loaded).OfType<C.LoadScript>().Single().Name);
            page.Died(1);
            Equal("bad.md", page.Message(Loaded).OfType<C.LoadScript>().Single().Name);
            page.Died(2);
            Equal("old.md", page.Message(Loaded).OfType<C.LoadScript>().Single().Name);
        });

        Check("the strip is shown only once the page has the right script at its line", () =>
        {
            var s = new PresenterSettings { LastScript = new LastScript("old.md", "old", 4) };
            var page = Session(s);
            Expect(!page.Settled, "starting");
            page.Message(Loaded);
            Expect(!page.Settled, "the sample is in, the stored script is on its way");
            page.Message(Loaded);
            Expect(!page.Settled, "its line is not restored yet");
            page.RestoreDone(page.Generation);
            Expect(page.Settled);
            page.Died(1);
            Expect(!page.Settled, "starting again");
            page.Message(Loaded);
            page.Message("""{"type":"error"}""");
            Expect(page.Settled, "a stored script that fails does not keep the strip hidden");
            var fresh = Session(new PresenterSettings());
            fresh.Message(Loaded);
            Expect(fresh.Settled, "no stored script: the sample is right");
        });

        Check("a saved script over the size limit is not sent to the page, and it is not thrown away", () =>
        {
            // Versions before 0.2.3 had no limit, so settings.json can hold a longer script than Open accepts now.
            var big = new LastScript("big.md", new string('a', ScriptFile.MaxTextChars + 1), 7);
            var s = new PresenterSettings { LastScript = big, Recents = [big] };
            var page = Session(s);
            var sent = page.Message(Loaded);
            Equal(0, sent.Count(c => c is C.LoadScript), "at start");
            Equal(ScriptFile.TooBigMessage, sent.OfType<C.SetStatus>().Single().Text);
            Expect(page.Settled, "the strip shows, with the message");
            page.Message("""{"type":"position","line":0,"factor":1}""");
            Expect(s.LastScript == big && s.Recents.Count == 1, "the sample's line is not saved over it");

            Equal(ScriptFile.TooBigMessage, page.Load(big.Name, big.Text).OfType<C.SetStatus>().Single().Text, "from Recent Scripts or Paste");
            Expect(page.Load("ok.md", new string('a', ScriptFile.MaxTextChars)).Single() is C.LoadScript, "a script at the limit loads");
        });

        Check("a click on the strip's look pill reaches the app", () =>
        {
            var page = Session(new PresenterSettings());
            page.Message(Loaded);
            Equal<C[]>([new C.SwitchLook()], page.Message("""{"type":"switchLook"}""").ToArray());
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
