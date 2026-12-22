using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Whole Asks through AskController with stand-ins for the strip, the ears and Claude Code (the Mac's
/// --ask-flow-check): the order of things, what is sent, and what is never sent.</summary>
static class AskControllerChecks
{
    /// <summary>The strip, the clock, the ears and Claude Code, writing down what they are asked to do.</summary>
    sealed class World : IAskHost, IAskEars, IAskRunner
    {
        public readonly List<string> Log = [];
        public PresenterSettings Settings { get; set; } = new();
        public double Now { get; set; } = 100;
        readonly List<(double At, Action Do)> timers = [];
        AskTranscript heard = new();
        public Action<ClaudeEvent>? Answer;
        public string Prompt = "", Model = "";
        public string Card => Log.LastOrDefault(l => l.StartsWith("presenter.ask(")) ?? "";

        public void Send(string fn, params object?[] args) => Log.Add(Bridge.Call(fn, args));
        public void SetStatus(string text, double? clearAfter) => Log.Add($"status {text} {clearAfter}");
        public void Pause() => Log.Add("pause");
        public void Resume() => Log.Add("resume");
        public void EndedByRestart(AskRunningMode was) => Log.Add("restart " + was);
        public void Apply(PresenterSettings s) { Settings = s; Log.Add("apply " + s.AskHearing); }

        public IDisposable After(double seconds, Action action)
        {
            var t = (Now + seconds, action);
            timers.Add(t);
            return new Gone(() => timers.Remove(t));
        }

        sealed class Gone(Action end) : IDisposable { public void Dispose() => end(); }

        /// <summary>Time passes; timers fire in order.</summary>
        public void Wait(double seconds)
        {
            var end = Now + seconds;
            while (timers.Count > 0 && timers.MinBy(t => t.At) is var next && next.At <= end)
            {
                timers.Remove(next);
                Now = next.At;
                next.Do();
            }
            Now = end;
        }

        public event Action<AskTranscript>? Updated;
        public event Action<string>? Noted;
        public bool Listening;
        void IAskEars.Start(Hearing h) { heard = new(); Listening = true; Log.Add("ears " + h); }
        void IAskEars.SetHearing(Hearing h) => Log.Add("ears switch " + h);
        AskTranscript IAskEars.Stop() { if (Listening) Log.Add("ears stop"); Listening = false; return heard; }
        public void Hear(Speaker who, string running) { heard.Update(who, running, Now); Updated?.Invoke(heard); }
        public void EarNote(string t) => Noted?.Invoke(t);

        void IAskRunner.Ask(AssistantAsk ask, Action<ClaudeEvent> events)
        {
            Expect(ask.Rules == AskPrompt.Rules);
            (Prompt, Model, Answer, Asked) = (ask.User, ask.Model, events, ask);
            Log.Add("claude " + ask.Model);
        }
        public AssistantAsk? Asked;
        /// <summary>A Claude chat being read for its text: call it with what was found.</summary>
        public Action<string?>? Excerpt;
        public void ReadChat(string id, Action<string?> then) { Log.Add("read " + id); Excerpt = then; }
        public void ChatChanged() => Log.Add("chat");
        void IAskRunner.Cancel() { if (Answer is not null) Log.Add("claude cancel"); Answer = null; }
    }

    static readonly ScriptContext Lines = new("My talk", "Intro", ["one", "two"], 1);

    static (World, AskController) New(bool playing = true)
    {
        var w = new World();
        var c = new AskController(w, w, w);
        c.Position("steady", playing);
        return (w, c);
    }

    /// <summary>An Ask up to Claude Code running.</summary>
    static (World, AskController) Asked(string words = "when is the launch", bool playing = true)
    {
        var (w, c) = New(playing);
        c.Press();
        w.Hear(Speaker.Them, words);
        c.Press();
        c.Context(Lines);
        return (w, c);
    }

    static void Ask(World w, AskController c)
    {
        c.Press();
        w.Hear(Speaker.Them, "when is the launch");
        c.Press();
        c.Context(Lines);
    }

    static ClaudeEvent Text(string t) => new ClaudeEvent.Text(t);
    static readonly ClaudeEvent Done = new ClaudeEvent.Done();

    public static void Run()
    {
        Check("a whole Ask: pause, listen, send with the script lines, stream, close, resume", () =>
        {
            var (w, c) = New();
            c.Press();
            Equal(new[] { "pause", "ears CallerAndMe", "presenter.ask({\"state\":\"listening\",\"note\":\"\"})" }, w.Log.ToArray());
            w.Hear(Speaker.Them, "when is the launch");
            w.Log.Clear();
            c.Press();
            Equal(new[] { "ears stop", "presenter.askContext()", "presenter.ask({\"state\":\"thinking\"})" }, w.Log.ToArray());
            c.Context(Lines);
            Equal(AskPrompt.User("Them: when is the launch", Lines), w.Prompt);
            Equal("haiku", w.Model);
            w.Answer!(Text("In"));
            w.Answer!(Text(" June."));
            Equal("presenter.ask({\"state\":\"answer\",\"question\":\"when is the launch\",\"answer\":\"In June.\"})", w.Card);
            w.Answer!(Done);
            w.Log.Clear();
            c.Close();
            Equal(new[] { "resume", "claude cancel", "presenter.ask({\"state\":\"idle\"})" }, w.Log.ToArray());
        });

        Check("a strip that was paused is not paused or started by Ask", () =>
        {
            var (w, c) = Asked(playing: false);
            w.Answer!(Text("x"));
            c.Close();
            Expect(!w.Log.Contains("pause") && !w.Log.Contains("resume"));
        });

        Check("the page does not give its lines: the question goes without them after 0.5 s", () =>
        {
            var (w, c) = New();
            c.Press();
            w.Hear(Speaker.Them, "hello");
            c.Press();
            w.Wait(0.4);
            Equal("", w.Prompt);
            w.Wait(0.2);
            Equal(AskPrompt.User("Them: hello", ScriptContext.None), w.Prompt);
            w.Prompt = "";
            c.Context(Lines);
            Equal("", w.Prompt, "lines that come late do not ask twice");
        });

        Check("nothing heard: nothing is sent, the pill says so and playback comes back", () =>
        {
            var (w, c) = New();
            c.Press();
            c.Press();
            Expect(w.Log.Contains("status Nothing heard 5") && w.Log.Contains("resume") && !w.Log.Any(l => l.StartsWith("claude")));
            Expect(!w.Log.Contains("presenter.askContext()"));
        });

        Check("a follow-up carries this call's earlier questions; a new script forgets them", () =>
        {
            var (w, c) = Asked();
            w.Answer!(Text("In June."));
            w.Answer!(Done);
            c.Press();
            w.Hear(Speaker.Them, "and the price");
            c.Press();
            c.Context(Lines);
            Equal(AskPrompt.User("Them: and the price", Lines, [new AskExchange("when is the launch", "In June.")]), w.Prompt);
            c.ScriptLoaded();
            w.Answer!(Text("Five dollars."));   // sent in the old call: shown, never remembered in the new one
            w.Answer!(Done);
            Expect(w.Card.Contains("Five dollars."));
            c.Press();
            w.Hear(Speaker.Them, "who are you");
            c.Press();
            c.Context(Lines);
            Expect(!w.Prompt.Contains("Earlier in this call"), w.Prompt);
        });

        Check("a closed or replaced question never shows a late answer", () =>
        {
            var (w, c) = Asked();
            var old = w.Answer!;
            c.Cancel();
            Expect(w.Card.Contains("idle") && w.Log.Contains("claude cancel"));
            old(Text("late"));
            Expect(!w.Card.Contains("late"));
        });

        Check("no answer in 30 s: Claude Code is stopped and the card says so", () =>
        {
            var (w, _) = Asked();
            w.Wait(31);
            Expect(w.Card.Contains("No answer in 30 s") && w.Log.Contains("claude cancel"));
        });

        Check("each assistant has its own time limit, and is named when it gives nothing", () =>
        {
            foreach (var a in Assistants.All)
            {
                var (w, c) = New();
                w.Settings.AskAssistant = a;
                Ask(w, c);
                Equal(a, w.Asked!.Assistant);
                w.Wait(a.TimeoutSeconds() - 2);
                Expect(w.Card.Contains("thinking"), w.Card);
                w.Wait(3);
                Expect(w.Card.Contains($"No answer in {a.TimeoutSeconds()} s"), w.Card);
                Ask(w, c);
                w.Answer!(Done);
                Expect(w.Card.Contains(a.ShortName() + " gave no answer"), w.Card);
            }
        });

        Check("a saved call: the next Ask continues its chat and sends nothing again; Settings hears of it; a new script ends it", () =>
        {
            var (w, c) = New();
            w.Settings.AskSaveChats = true;
            Ask(w, c);
            Expect(w.Asked!.Plan is { Save: true, ContinueId: null } && c.CallChat is null);
            w.Answer!(new ClaudeEvent.Session("s1"));
            w.Answer!(Text("In June."));
            Expect(c.CallChat is null, "not before the whole answer");
            w.Answer!(Done);
            Equal(new CallChat(Assistant.Claude, "s1", null), c.CallChat);
            Equal(1, w.Log.Count(l => l == "chat"));
            Ask(w, c);
            Equal("s1", w.Asked!.Plan.ContinueId);
            Expect(!w.Prompt.Contains("Earlier in this call"), w.Prompt);
            c.ScriptLoaded();
            Expect(c.CallChat is null && w.Log.Count(l => l == "chat") == 2);
            w.Answer!(new ClaudeEvent.Session("s2"));
            w.Answer!(Text("Late."));
            w.Answer!(Done);
            Expect(c.CallChat is null, "an answer from the old call is not this call's chat");
        });

        Check("a copy of a picked Claude chat: its text is read first and sent, and a closed Ask is never sent", () =>
        {
            var (w, c) = New();
            w.Settings.AskChats[Assistant.Claude] = new ChatRef("p1", "T", DateTimeOffset.UnixEpoch, null);
            Ask(w, c);
            Expect(w.Log.Contains("read p1") && w.Asked is null);
            w.Excerpt!("User: hello");
            Equal(AskPrompt.User("Them: when is the launch", Lines, pickedChat: "User: hello"), w.Prompt);
            Expect(w.Prompt.Contains("\nThe chat the presenter picked to continue (its most recent part):\nUser: hello\n"), w.Prompt);
            w.Asked = null;
            Ask(w, c);
            c.Cancel();
            w.Excerpt!("User: hello");
            Expect(w.Asked is null);
            Ask(w, c);
            w.Excerpt!(null);
            Expect(w.Asked is not null && !w.Prompt.Contains("picked to continue"), "a chat that is gone: the Ask still runs");
        });

        Check("a tool call from the presenter's own chat adds what to do about it", () =>
        {
            foreach (var inPlace in new[] { true, false })
            {
                var (w, c) = New();
                w.Settings.AskAssistant = Assistant.Codex;
                w.Settings.AskChatInPlace = inPlace;
                w.Settings.AskChats[Assistant.Codex] = new ChatRef("p1", "T", DateTimeOffset.UnixEpoch, null);
                Ask(w, c);
                w.Answer!(Text("<function_calls>"));
                Equal(inPlace, w.Card.Contains("set Continue in to A copy of the chat in Settings."));
            }
        });

        Check("a tool call written as text stops Claude Code", () =>
        {
            var (w, _) = Asked();
            w.Answer!(Text("<function_calls>"));
            Expect(w.Log.Contains("claude cancel") && w.Card.Contains("\"state\":\"error\""));
        });

        Check("the hear pill switches who is heard, saves it, and applies at once while listening", () =>
        {
            var (w, c) = New();
            c.HearSwitch();
            Expect(w.Settings.AskHearing == Hearing.Caller && !w.Log.Any(l => l.StartsWith("ears")), "not listening: only saved");
            c.Press();
            Expect(w.Log.Contains("ears Caller"), "the microphone is never asked for with the caller icon");
            c.HearSwitch();
            Equal("ears switch CallerAndMe", w.Log[^1]);
            c.SetHearing(Hearing.CallerAndMe);
            Equal("ears switch CallerAndMe", w.Log[^1]);
            Equal(1, w.Log.Count(l => l.StartsWith("ears switch")), "choosing what is chosen does nothing");
        });

        Check("notes: on the listening card, in the pill when idle, and none on an answer", () =>
        {
            var (w, c) = New();
            c.Press();
            w.EarNote("Can't hear the call");
            Expect(w.Card.Contains("hear the call"));
            w.Wait(10);
            Expect(w.Card.Contains("Nothing from the call yet"));
            c.Cancel();
            w.EarNote("x");
            Equal("status x 5", w.Log[^1]);
        });

        Check("the key: a tap is a press, a hold of 0.8 s while listening cancels", () =>
        {
            var (w, c) = New();
            c.KeyDown(); w.Wait(0.1); c.KeyUp();
            Expect(w.Card.Contains("listening"));
            w.Hear(Speaker.Them, "hello");
            c.KeyDown(); w.Wait(0.9); c.KeyUp();
            Expect(w.Card.Contains("idle") && !w.Log.Any(l => l.StartsWith("claude")));
        });

        Check("the page starts again during an Ask: all stops, and what was playing comes back", () =>
        {
            var (w, c) = New();
            c.Press();
            w.Log.Clear();
            c.PageRestarted();
            Expect(w.Log.Contains("ears stop") && w.Log.Contains("restart Steady") && !w.Listening);
            c.Press();
            Expect(w.Card.Contains("listening"), "and Ask works again");
        });

        Check("quitting stops the ears and Claude Code, and nothing ticks on", () =>
        {
            var (w, c) = New();
            c.Press();
            c.Quit();
            Expect(!w.Listening);
            w.Log.Clear();
            w.Wait(120);
            Equal(0, w.Log.Count);
            var (w2, c2) = Asked();
            c2.Quit();
            Expect(w2.Log.Contains("claude cancel"));
        });

        Check("a plugin card: shows with no question, stops a streaming answer, is never remembered, and is refused while Ask is busy", () =>
        {
            var (w, c) = New();
            Equal(null, c.ShowCard("Hello from Claude"));
            Equal("presenter.ask({\"state\":\"answer\",\"question\":\"\",\"answer\":\"Hello from Claude\"})", w.Card);
            Expect(w.Log.Contains("pause"));
            c.Close();
            Expect(w.Card.Contains("idle") && w.Log.Contains("resume"));
            c.Press();
            Equal(PluginTool.Busy, c.ShowCard("no"));
            w.Hear(Speaker.Them, "when is the launch");
            c.Press();
            Equal(PluginTool.Busy, c.ShowCard("no"));
            c.Context(Lines);
            var answer = w.Answer!;
            answer(Text("In Ju"));
            Equal(null, c.ShowCard("From the plugin"));
            answer(Text("ne."));
            Expect(w.Card.Contains("From the plugin") && w.Log.Contains("claude cancel"), "the old answer must not write over it");
            c.Press();
            w.Hear(Speaker.Them, "and the price");
            c.Press();
            c.Context(Lines);
            Expect(!w.Prompt.Contains("From the plugin") && !w.Prompt.Contains("Earlier in this call"));
            w.Answer!(Text("Five."));
            Expect(w.Card.Contains("\"answer\":\"Five.\""), "the next answer shows, not the card");
        });

        Check("Smarter uses the smarter model", () =>
        {
            var (w, c) = New();
            w.Settings.AskModel = "sonnet";
            c.Press();
            w.Hear(Speaker.Them, "hello");
            c.Press();
            c.Context(Lines);
            Equal("sonnet", w.Model);
        });
    }
}
