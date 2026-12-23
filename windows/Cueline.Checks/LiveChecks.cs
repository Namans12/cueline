using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Keep listening's rules (LiveChecks.swift): the call's words and their caps, the window one press sends, when a
/// chunk is cut, and the background state with its retries, sleep, lock and user switch.</summary>
static class LiveChecks
{
    static HeardLine Line(string label, string words, double start, double end) => new(label, words, start, end);

    static CallTranscript Of(params HeardLine[] lines)
    {
        var c = new CallTranscript();
        c.Archive(lines);
        return c;
    }

    static LiveListening After(params LiveEvent[] events)
    {
        var m = new LiveListening();
        foreach (var e in events) m.Handle(e);
        return m;
    }

    static readonly LiveEffect Go = new LiveEffect.StartListener(), Halt = new LiveEffect.StopListener();
    static LiveEffect Retry(double s) => new LiveEffect.ScheduleRetry(s);
    static void Does(LiveListening m, LiveEvent e, params LiveEffect[] effects) => Equal(effects, m.Handle(e).ToArray(), e.ToString());

    public static void Run()
    {
        Words();
        Window();
        State();
    }

    static void Words()
    {
        Check("the call's words: chunks in order, a speaker's lines joined across a cut, and cleared", () =>
        {
            var c = Of(Line("Them", "When do we ship", 0, 2), Line("Me", "In June", 3, 4));
            c.Archive([Line("Me", "probably the first week", 10, 12), Line("Them", "", 13, 13), Line("Them", "Great", 14, 15)]);
            Equal(4, c.Archived.Count, "an empty line is not kept");
            Equal("Them: When do we ship\nMe: In June probably the first week\nThem: Great", c.Text(10_000));
            c.DropMe();
            Equal("Them: When do we ship Great", c.Text(10_000));
            Equal("When do we shipGreat".Length, c.Chars);
            c.Clear(20);
            Expect(!c.HasWords && c.Chars == 0 && c.Text(100) == "");
        });

        Check("the call's words are trimmed at 3 hours and 200,000 characters, whole oldest lines first", () =>
        {
            var c = Of(Line("Them", "old", 0, 10), Line("Me", "newer", 20, 30), Line("Them", "newest", 40, 50));
            c.Trim(10_810);
            Equal(3, c.Archived.Count, "exactly 3 hours stays");
            c.Trim(10_825);
            Expect(c.Archived.Select(l => l.Words).SequenceEqual(["newer", "newest"]) && c.Chars == 11);
            Expect(c.Text(1000).StartsWith(CallTranscript.CutNote + "\n"), "the recap is told the start is gone");
            var big = Of([.. Enumerable.Range(0, 250).Select(i => Line(i % 2 == 0 ? "Them" : "Me", new string('a', 999), i, i))]);
            big.Trim(300);
            Expect(big.Archived.Count == 200 && big.Chars == 199_800 && big.Archived[0].Start == 50);
        });

        Check("the recap gets the last 40,000 characters, from a line's start, and says when the start is left out", () =>
        {
            var c = Of([.. Enumerable.Range(0, 100).Select(i => Line(i % 2 == 0 ? "Them" : "Me", $"{i} " + new string('x', 995), i, i)), Line("Them", "the very last words", 200, 201)]);
            var text = c.Text(RecapPrompt.TranscriptLimit);
            Expect(text.StartsWith(CallTranscript.CutNote + "\n") && text.Length is > 38_000 and <= 40_000 && text.EndsWith("Them: the very last words"), text.Length.ToString());
            Expect(text.Split('\n')[1] is var first && (first.StartsWith("Me: ") || first.StartsWith("Them: ")));
            Equal("Them: hello", Of(Line("Them", "hello", 0, 1)).Text(RecapPrompt.TranscriptLimit));
            NoDashes(CallTranscript.CutNote);
        });

        Check("the chunk being heard counts with its own clock, and is put away once", () =>
        {
            var c = new CallTranscript();
            c.Begin(100);
            var t = new AskTranscript();
            t.Update(Speaker.Them, "hello there", 5);
            c.Heard(t, 105);
            Equal("Them: hello there", c.Recent(110));
            Expect(c.HasWords && c.Archived.Count == 0);
            c.EndChunk(110);
            Equal(new HeardLine("Them", "hello there", 105, 105), c.Archived.Single());
            c.EndChunk(111);
            Equal("Them: hello there", c.Text(100), "nothing twice");
        });

        Check("a chunk is cut in a pause at 3 minutes or 2,500 characters, and at 8,000 whatever is said", () =>
        {
            Expect(!ListenRotation.ShouldCut(500, 0, 100), "nothing heard");
            Expect(!ListenRotation.ShouldCut(179, 2_499, 60) && !ListenRotation.ShouldCut(200, 100, 1.4));
            Expect(ListenRotation.ShouldCut(180, 100, 1.5) && ListenRotation.ShouldCut(10, 2_500, 2));
            Expect(!ListenRotation.ShouldCut(10, 7_999, 0) && ListenRotation.ShouldCut(10, 8_000, 0));
            var c = new CallTranscript();
            c.Begin(0);
            var t = new AskTranscript();
            t.Update(Speaker.Them, "one", 1);
            c.Heard(t, 1);
            t.Update(Speaker.Them, "two", 199);   // the same length, another word: someone is speaking
            c.Heard(t, 199);
            c.Heard(t, 200.4);   // unchanged
            Expect(!c.ShouldCut(200.4) && c.ShouldCut(200.5));
        });

        Check("after an Ask each speaker's next words are a line of their own, and the text reads as before", () =>
        {
            var t = new AskTranscript();
            t.Update(Speaker.Them, "What is the price", 1);
            t.BreakTurns();
            t.Update(Speaker.Them, "What is the price", 1.5);
            t.Update(Speaker.Them, "What is the price and the date", 2);
            t.Update(Speaker.Them, "What is the price and the date then", 2.1);
            Equal([Line("Them", "What is the price", 1, 1.5), Line("Them", "and the date then", 2, 2.1)], t.TimedLines.ToArray());
            Equal("Them: What is the price and the date then", t.Text);
        });
    }

    static void Window()
    {
        Check("the window is the last 90 s in whole lines", () =>
        {
            var c = Of(Line("Them", "long ago", 0, 5), Line("Me", "about two minutes ago", 100, 105), Line("Them", "this ran on", 140, 215));
            Equal("Them: this ran on", c.Recent(302), "a line that reaches into it comes whole");
            Equal("Me: about two minutes ago\nThem: this ran on", c.Recent(195), "a line that ended exactly 90 s ago is in");
            Equal("Them: this ran on", c.Recent(195.1));
            Equal("", c.Recent(10_000));
        });

        Check("the window begins at most 3 s before the last answered Ask, and is never under 15 s", () =>
        {
            Equal((60.0, (double?)103.0), AskWindow.Range(150, 106));
            Equal((210.0, null), AskWindow.Range(300, 106), "that Ask is long ago");
            Equal((145.0, null), AskWindow.Range(160, 150), "13 s left: 15");
            Equal((70.0, (double?)145.0), AskWindow.Range(160, 148), "exactly 15 s left");
            Equal((910.0, null), AskWindow.Range(1000, null));
            var c = Of(Line("Them", "What is the price", 100, 103), Line("Me", "Let me check", 104, 105), Line("Them", "Also when does it ship", 140, 143));
            c.Asked(106);
            Expect(c.Recent(150).Contains("What is the price"), "not answered yet: its question goes again");
            c.Answered();
            Equal("Me: Let me check\nThem: Also when does it ship", c.Recent(150));
            c.Asked(143);
            c.Answered();
            Equal("Them: Also when does it ship", c.Recent(148));
        });

        Check("the window is at most 4,000 characters, newest kept; a line that is too long keeps its end", () =>
        {
            var words = string.Concat(Enumerable.Repeat("word ", 199)) + "end";
            var w = Of([.. Enumerable.Range(0, 6).Select(i => Line(i % 2 == 0 ? "Them" : "Me", $"{i} " + words, i, i + 1))]).Recent(10);
            Expect(w.Length <= 4000 && w.StartsWith("Me: 3 word") && w.EndsWith("Me: 5 " + words) && w.Split('\n').Length == 3, w[..20]);
            var one = Of(Line("Them", string.Concat(Enumerable.Repeat("talk ", 2000)) + "last", 0, 9)).Recent(10);
            Expect(one.Length <= 4000 && one.StartsWith("Them: talk talk") && one.EndsWith("talk last"));
            Expect(Of(Line("Them", new string('a', 5000), 0, 9)).Recent(10).Length == 4000, "one endless word");
        });
    }

    static void State()
    {
        Check("a start that fails is tried again after 1, 2, 4, 8 and 15 s, then it stops with a note", () =>
        {
            var m = After(new LiveEvent.Start());
            Expect(m.Phase == LivePhase.Starting && m.Engaged && !m.Hearing);
            Does(m, new LiveEvent.Start());
            foreach (var wait in LiveListening.Backoff)
            {
                Does(m, new LiveEvent.Started(false, wait), Halt, Retry(wait));
                Expect(m.Phase == LivePhase.Retrying && m.Engaged, "what was heard can still be sent");
                Does(m, new LiveEvent.RetryTimer(), Go);
            }
            Does(m, new LiveEvent.Started(false, 20), Halt, new LiveEffect.Note(LiveListening.StoppedNote));
            Expect(m.Phase == LivePhase.Failed && !m.Engaged && LiveListening.StoppedNote.Length <= 60);
            foreach (var e in new LiveEvent[] { new LiveEvent.RetryTimer(), new LiveEvent.Wake(), new LiveEvent.Broke(21), new LiveEvent.Stop() }) Does(m, e);
            Does(m, new LiveEvent.Adopted(true, 30));
            Expect(m.Hearing, "the next Ask starts it again");
        });

        Check("a run of 30 s starts the count again, and a listener that keeps dying still stops", () =>
        {
            var m = After(new LiveEvent.Adopted(true, 0));
            Does(m, new LiveEvent.Broke(5), Halt, Retry(1));
            m.Handle(new LiveEvent.RetryTimer());
            m.Handle(new LiveEvent.Started(true, 7));
            Does(m, new LiveEvent.Broke(8), Halt, Retry(2));
            m.Handle(new LiveEvent.RetryTimer());
            m.Handle(new LiveEvent.Started(true, 10));
            Does(m, new LiveEvent.Broke(40), Halt, Retry(1));
            Does(After(), new LiveEvent.Adopted(false, 0), Halt, Retry(1));
            foreach (var (every, limit) in new[] { (40, LiveListening.MaxFailures), (61, LiveListening.MaxFailuresPerCall) })
            {
                var k = After(new LiveEvent.Adopted(true, 0));
                var fails = 0;
                for (double t = every; k.Engaged && fails < 100; t += every)
                {
                    k.Handle(new LiveEvent.Broke(t));
                    fails++;
                    k.Handle(new LiveEvent.RetryTimer());
                    k.Handle(new LiveEvent.Started(true, t + 1));
                }
                Equal(limit, fails, $"one failure every {every} s");
            }
        });

        Check("sleep, a lock and another user each pause it, and it resumes 2 s after all are over", () =>
        {
            var m = After(new LiveEvent.Adopted(true, 0));
            Does(m, new LiveEvent.Sleep(), Halt);
            Expect(m.Phase == LivePhase.Paused && m.Engaged && !m.Hearing);
            Does(m, new LiveEvent.Broke(1));
            Does(m, new LiveEvent.Lock());
            Does(m, new LiveEvent.SwitchedOut());
            Does(m, new LiveEvent.Wake());
            Does(m, new LiveEvent.Unlock());
            Does(m, new LiveEvent.SwitchedIn(), Retry(2));
            Does(m, new LiveEvent.Lock(), Halt);
            Does(m, new LiveEvent.RetryTimer());
            Does(m, new LiveEvent.Unlock(), Retry(2));
            Does(m, new LiveEvent.RetryTimer(), Go);
            Does(m, new LiveEvent.Sleep(), Halt);
            Does(m, new LiveEvent.Started(true, 31));
            Equal(LivePhase.Paused, m.Phase, "a late start changes nothing");
            Does(m, new LiveEvent.Stop(), Halt);
            Does(m, new LiveEvent.Wake());
            Equal(LivePhase.Off, m.Phase);
            Does(After(new LiveEvent.Lock()), new LiveEvent.Start());
            Does(After(new LiveEvent.Lock()), new LiveEvent.Adopted(true, 0), Halt);
        });

        Check("live: a press sends at once from any card, nothing heard sends nothing, and the switch keeps the listen", () =>
        {
            var f = new AskFlow();
            void Press(double t, params AskEffect[] effects) => Equal(effects, f.Handle(new AskEvent.PillClick(t), true).ToArray());
            var (send, cancel, stop, keep) = (new AskEffect.Send(), new AskEffect.CancelAnswer(), new AskEffect.StopListening(), new AskEffect.KeepListening());
            f.SetLive(true, true);
            Press(0, new AskEffect.PausePlayback(), send);
            Equal(new AskState.Thinking(0), f.State);
            Press(1, cancel, send);
            f.Handle(new AskEvent.AnswerStarted(), true);
            Press(2, cancel, send);
            f.Handle(new AskEvent.Failed("x"), true);
            Press(3, cancel, send);
            f.Handle(new AskEvent.KeyDown(4), true);
            Equal(new AskEffect[] { cancel, send }, f.Handle(new AskEvent.KeyUp(6), true).ToArray(), "a hold cancels only a listen");
            f.SetLive(true, false);
            Press(7, new AskEffect.Note(AskWindow.NothingHeard));
            Equal(new AskState.Thinking(6), f.State, "what was there stays");
            foreach (var on in new[] { true, false })
                foreach (AskEvent e in new AskEvent[] { new AskEvent.PillClick(1), new AskEvent.Requested(1, false), new AskEvent.Tick(AskFlow.ListenLimit) })
                {
                    var g = new AskFlow { KeepOnSend = on };
                    g.Handle(new AskEvent.PillClick(0), false);
                    g.Handle(new AskEvent.Sendable(true), false);
                    Equal(new AskEffect[] { on ? keep : stop, send }, g.Handle(e, false).ToArray(), $"{on} {e}");
                }
            var none = new AskFlow { KeepOnSend = true };
            none.Handle(new AskEvent.PillClick(0), false);
            Equal(new AskEffect[] { stop, new AskEffect.Note("Nothing heard") }, none.Handle(new AskEvent.PillClick(1), false).ToArray());
        });

        Check("the Keep listening setting is off by default and kept", () =>
        {
            Expect(!new PresenterSettings().AskKeepListening && !SettingsJson.Decode("{\"askKeepListening\":\"yes\"}").AskKeepListening);
            Expect(SettingsJson.Decode(SettingsJson.Encode(new() { AskKeepListening = true })).AskKeepListening);
        });
    }
}
