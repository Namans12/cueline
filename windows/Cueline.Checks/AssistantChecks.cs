using System.Text.Json;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The three assistants (AssistantChecks.swift, AnswerStreamChecks.swift, AskFailureChecks.swift): their names,
/// models, time limits, where they are looked for, their arguments for every chat plan, their streams and failures.</summary>
static class AssistantChecks
{
    const string CallName = "Cueline call, 12 Dec 14:05";
    static readonly Assistant[] All = [Assistant.Claude, Assistant.Codex, Assistant.Antigravity];

    static string[] Claude(string[] lead, string model = "haiku") =>
        ["-p", "--output-format", "stream-json", "--include-partial-messages", "--verbose", .. lead, "--tools", "", "--setting-sources", "",
            "--strict-mcp-config", "--settings", """{"alwaysThinkingEnabled":false}""", "--model", model, "--append-system-prompt", "R"];

    static readonly string[] CodexOff =
    [
        "--ignore-user-config", "--ignore-rules", "--disable", "shell_tool", "--disable", "unified_exec", "--disable", "code_mode_host",
        "--disable", "multi_agent", "--disable", "multi_agent_v2", "--disable", "sleep_tool", "--disable", "apps", "--disable", "browser_use",
        "--disable", "computer_use", "--disable", "image_generation", "--disable", "view_image", "--disable", "skill_search",
        "--disable", "tool_suggest", "--disable", "plugins", "--disable", "hooks", "--disable", "goals", "-c", "web_search=\"disabled\"",
    ];

    static string[] Codex(string[] tail, string effort = "low") =>
        ["exec", "--json", "--skip-git-repo-check", "-s", "read-only", .. CodexOff, "-m", "gpt-6-luna", "-c", $"model_reasoning_effort=\"{effort}\"", .. tail, "-"];

    const string AgySettings = """{"agentMode":"","toolPermission":"strict","allowNonWorkspaceAccess":false,"enableTerminalSandbox":true,"permissions":{"deny":["command(*)","read_file(*)","write_file(*)","read_url(*)","execute_url(*)","download_url(*)","mcp(*)"]}}""";

    static string[] Agy(string[] tail, string model = "gemini-4-hydrogen-low") =>
        ["-p", "Instructions:\nR\n\nU", "--output-format", "stream-json", "--model", model, "--print-timeout", "60s", "--disable-slash-commands", "--settings", AgySettings, .. tail];

    static string[] Args(Assistant a, ChatPlan p, string model = "haiku") => a.Arguments(p, model, "R", "U").ToArray();

    // The lines the Mac's checks use.
    const string Started = """{"type":"thread.started","thread_id":"019e-thread"}""", Turn = """{"type":"turn.started"}""";
    const string Message = """{"type":"item.completed","item":{"id":"item_0","type":"agent_message","text":"OK"}}""";
    const string Completed = """{"type":"turn.completed","usage":{"input_tokens":10,"output_tokens":2}}""";
    const string Warning = """{"type":"item.completed","item":{"type":"error","message":"Model metadata for gpt-6-luna not found. Defaulting to fallback metadata."}}""";
    const string AgyInit = """{"event":"init","conversation_id":"conv-1","init":{"model":"gemini-4-hydrogen-low","cwd":"/x","tools":["a","b"],"permission_mode":"request-review"}}""";
    const string AgyUser = """{"event":"step_update","step_update":{"conversation_id":"conv-1","step_index":0,"state":"DONE","step_type":"user_input"}}""";
    const string AgyDelta = """{"event":"step_update","step_update":{"conversation_id":"conv-1","step_index":1,"state":"ACTIVE","step_type":"agent_response","text_delta":"PINE"}}""";
    const string AgyLast = """{"event":"step_update","step_update":{"conversation_id":"conv-1","step_index":1,"state":"DONE","step_type":"agent_response","text_delta":"APPLE\n","duration_seconds":2.1}}""";
    const string AgyOk = """{"event":"result","result":{"conversation_id":"conv-1","status":"SUCCESS","response":"PINEAPPLE\n","duration_seconds":10.0}}""";

    static ClaudeEvent[] Read(Assistant a, params string[] lines)
    {
        var s = AnswerStream.For(a);
        return lines.SelectMany(s.Read).ToArray();
    }

    static ClaudeEvent Text(string t) => new ClaudeEvent.Text(t);
    static ClaudeEvent Session(string t) => new ClaudeEvent.Session(t);
    static ClaudeEvent Failed(string t) => new ClaudeEvent.Failed(t);
    static readonly ClaudeEvent Done = new ClaudeEvent.Done();

    public static void Run()
    {
        Check("assistants: names, commands and time limits", () =>
        {
            Equal(All, Assistants.All.ToArray());
            Equal(new[] { "Claude Code", "Codex (ChatGPT)", "Antigravity (Gemini)" }, All.Select(a => a.DisplayName()).ToArray());
            Equal(new[] { "Claude Code", "Codex", "Antigravity" }, All.Select(a => a.ShortName()).ToArray());
            Equal(new[] { "claude", "codex", "antigravity" }, All.Select(a => a.Name()).ToArray());
            Equal(new[] { "claude", "codex", "agy" }, All.Select(a => a.Command()).ToArray());
            Equal(new[] { 30, 45, 60 }, All.Select(a => a.TimeoutSeconds()).ToArray());
            foreach (var a in All) { Equal(a, Assistants.Parse(a.Name())); NoDashes(a.DisplayName()); }
            Equal(null, Assistants.Parse("gemini-cli"));
        });

        Check("assistants: Faster and Smarter are the Mac's models; anything unknown is Faster", () =>
        {
            Equal(new[] { "--model", "sonnet" }, Assistant.Claude.ModelArguments("sonnet").ToArray());
            Equal(new[] { "-m", "gpt-6-luna", "-c", "model_reasoning_effort=\"low\"" }, Assistant.Codex.ModelArguments("haiku").ToArray());
            Equal(new[] { "-m", "gpt-6-luna", "-c", "model_reasoning_effort=\"medium\"" }, Assistant.Codex.ModelArguments("sonnet").ToArray());
            Equal(new[] { "--model", "gemini-4-hydrogen-low" }, Assistant.Antigravity.ModelArguments("haiku").ToArray());
            Equal(new[] { "--model", "gemini-4-hydrogen-medium" }, Assistant.Antigravity.ModelArguments("sonnet").ToArray());
            foreach (var a in All) Equal(a.ModelArguments("haiku").ToArray(), a.ModelArguments("nonsense").ToArray());
        });

        Check("assistants: each is looked for in its usual folders, then on PATH, never in a relative folder", () =>
        {
            const string home = @"C:\Users\x", roaming = @"C:\Users\x\AppData\Roaming", local = @"C:\Users\x\AppData\Local";
            Equal(new[]
            {
                @"C:\Users\x\.local\bin\codex.exe", @"C:\Users\x\.local\bin\codex.cmd", @"C:\Users\x\AppData\Roaming\npm\codex.exe",
                @"C:\Users\x\AppData\Roaming\npm\codex.cmd", @"D:\tools\codex.exe", @"D:\tools\codex.cmd",
            }, Assistant.Codex.Candidates(home, roaming, local, [@"D:\tools;;.;bin", @"D:\tools", null]).ToArray());
            var agy = Assistant.Antigravity.Candidates(home, roaming, local, []);
            Expect(agy.Contains(@"C:\Users\x\AppData\Local\agy\bin\agy.exe") && agy.Contains(@"C:\Users\x\AppData\Roaming\npm\agy.cmd"));
        });

        Check("assistants: no API key or provider switch reaches any of them, and the command's folder is first on PATH", () =>
        {
            string[] keys = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX", "OPENAI_API_KEY",
                "openai_base_url", "GEMINI_API_KEY", "GOOGLE_API_KEY", "GOOGLE_GENAI_USE_VERTEXAI"];
            var own = keys.ToDictionary(k => k, _ => "v");
            own["USERPROFILE"] = @"C:\Users\x";
            own["Path"] = @"C:\Windows;C:\NPM;D:\b";
            var env = Assistants.Environment(own, @"C:\npm");
            Equal(new[] { "Path", "USERPROFILE" }, env.Keys.Order().ToArray());
            Equal(@"C:\npm;C:\Windows;D:\b", env["PATH"], "first, and only once");
            Equal(@"C:\Windows;C:\NPM;D:\b", Assistants.Environment(own, null)["PATH"]);
        });

        Check("Claude: arguments for every plan, rules last; not saving and names only where they belong", () =>
        {
            Equal(Claude(["--no-session-persistence"]), Args(Assistant.Claude, ChatPlan.Plain));
            Equal(Claude(["--no-session-persistence"], "sonnet"), Args(Assistant.Claude, ChatPlan.Plain, "sonnet"));
            Equal(Claude(["-n", CallName]), Args(Assistant.Claude, new(Save: true, Name: CallName)));
            Equal(Claude(["--resume", "c1"]), Args(Assistant.Claude, new("c1", Save: true)));
            Equal(Claude(["--no-session-persistence", "--resume", "p1", "--fork-session"]), Args(Assistant.Claude, new("p1", Fork: true)));
            Equal(Claude(["--resume", "p1", "--fork-session", "-n", CallName]), Args(Assistant.Claude, new("p1", Fork: true, Save: true, Name: CallName)));
        });

        Check("Codex: arguments for every plan, --ephemeral only when not saving, the prompt on stdin", () =>
        {
            Equal(Codex(["--ephemeral"]), Args(Assistant.Codex, ChatPlan.Plain));
            Equal(Codex(["--ephemeral"], "medium"), Args(Assistant.Codex, ChatPlan.Plain, "sonnet"));
            Equal(Codex([]), Args(Assistant.Codex, new(Save: true, Name: CallName)), "Codex has no name flag");
            Equal(Codex(["resume", "c1"]), Args(Assistant.Codex, new("c1", Save: true)));
            Equal(Codex(["--ephemeral", "fork", "p1"]), Args(Assistant.Codex, new("p1", Fork: true)));
            Equal(Codex(["fork", "p1"]), Args(Assistant.Codex, new("p1", Fork: true, Save: true)));
        });

        Check("Antigravity: the prompt is the -p value, a chat is added to and never forked, every tool is denied", () =>
        {
            Equal(Agy([]), Args(Assistant.Antigravity, ChatPlan.Plain));
            Equal(Agy([]), Args(Assistant.Antigravity, new(Save: true)));
            Equal(Agy(["--conversation", "p1"], "gemini-4-hydrogen-medium"), Args(Assistant.Antigravity, new("p1", Save: true), "sonnet"));
            Equal(Agy(["--conversation", "p1"]), Args(Assistant.Antigravity, new("p1", Fork: true, Save: true, Name: CallName)));
            Expect(Assistant.Antigravity.Arguments(ChatPlan.Plain, "haiku", "R", "U", 90).Contains("90s"));
            Expect(JsonDocument.Parse(AgySettings).RootElement.GetProperty("permissions").GetProperty("deny").GetArrayLength() == 7);
        });

        Check("stdin: Claude the prompt, Codex the rules and the prompt, Antigravity nothing", () =>
        {
            Equal("U", Assistant.Claude.Input("R", "U"));
            Equal("Instructions:\nR\n\nU", Assistant.Codex.Input("R", "U"));
            Equal("", Assistant.Antigravity.Input("R", "U"));
        });

        Check("a picked chat: a Claude copy never resumes it; the chat itself is resumed, with no copy and no name", () =>
        {
            var pick = new ChatRef("p1", "T", DateTimeOffset.UnixEpoch, null);
            foreach (var save in new[] { false, true })
            {
                ChatPlan Plan(Assistant a, bool inPlace) => ChatPlan.Make(a, null, pick, save, inPlace, _ => true, new DateTime(2026, 12, 12, 14, 5, 0));
                Equal(Claude(["--resume", "p1"]), Args(Assistant.Claude, Plan(Assistant.Claude, true)));
                Equal(Codex(["resume", "p1"]), Args(Assistant.Codex, Plan(Assistant.Codex, true)));
                Equal(Claude(save ? ["-n", CallName] : ["--no-session-persistence"]), Args(Assistant.Claude, Plan(Assistant.Claude, false)));
            }
        });

        Check("Codex's stream: the chat, the whole answer, done once; warnings and junk are ignored", () =>
        {
            ClaudeEvent[] whole = [Session("019e-thread"), Text("OK"), Done];
            Equal(whole, Read(Assistant.Codex, Started, Turn, Message, Completed));
            Equal(whole, Read(Assistant.Codex, Started, Started, "not json at all", "", "[1,2]", """{"type":"mystery"}""", Turn, Warning, Message, Completed, Completed, Message));
            Equal(new[] { Text("OK") }, Read(Assistant.Codex, """{"type":"thread.started"}""", Message));
            Equal(new[] { Text("OK"), Text("\n\nThen this"), Done },
                Read(Assistant.Codex, Message.Replace("\"OK\"", "\"\""), Message, Message.Replace("\"OK\"", "\"Then this\""), Completed));
        });

        Check("Codex's stream: a failed turn is one failure with its message", () =>
        {
            const string why = "The 'gpt-6.2-sol' model is not supported when using Codex with a ChatGPT account.";
            const string error = $$"""{"type":"error","message":"{{why}}"}""", failed = $$$"""{"type":"turn.failed","error":{"message":"{{{why}}}"}}""";
            Equal(new[] { Session("019e-thread"), Failed(why) }, Read(Assistant.Codex, Started, Turn, error, failed));
            Equal(new[] { Failed(why) }, Read(Assistant.Codex, failed, Completed, Message));
            Equal(new[] { Failed(why) }, Read(Assistant.Codex, error, """{"type":"turn.failed","error":{}}"""), "the error line's message");
            Equal(new[] { Failed("Codex stopped without an answer") }, Read(Assistant.Codex, """{"type":"turn.failed"}"""));
            Equal(Array.Empty<ClaudeEvent>(), Read(Assistant.Codex, error), "it may try again: only a failed turn ends it");
        });

        Check("Antigravity's stream: the chat, the pieces as they come, done once", () =>
        {
            Equal(new[] { Session("conv-1"), Text("PINE"), Text("APPLE\n"), Done }, Read(Assistant.Antigravity, AgyInit, AgyUser, AgyDelta, AgyLast, AgyOk));
            const string tool = """{"event":"step_update","step_update":{"step_index":2,"state":"ACTIVE","step_type":"tool_call","text_delta":"nope"}}""";
            Equal(new[] { Session("conv-1"), Text("PINE"), Done }, Read(Assistant.Antigravity, "warming up", AgyInit, AgyInit, tool, "{}", AgyDelta, AgyOk, AgyOk, AgyDelta));
            Equal(new[] { Session("conv-1"), Text("PINEAPPLE\n"), Done }, Read(Assistant.Antigravity, AgyInit, AgyOk), "no pieces: the whole response");
            Equal(new[] { Done }, Read(Assistant.Antigravity, """{"event":"result","result":{"status":"SUCCESS","response":""}}"""));
        });

        Check("Antigravity's stream: a result that is not a success is a failure", () =>
        {
            const string bad = """{"event":"result","result":{"conversation_id":"","status":"ERROR","response":"","error":"invalid model selection"}}""";
            Equal(new[] { Failed("invalid model selection") }, Read(Assistant.Antigravity, bad, AgyOk));
            Equal(new[] { Failed("Antigravity stopped without an answer") }, Read(Assistant.Antigravity, """{"event":"result","result":{"status":"ERROR","error":"  "}}"""));
            Equal(new[] { Text("PINE"), Failed("No answer in 60 s") }, Read(Assistant.Antigravity, AgyDelta, """{"event":"result","result":{"status":"TIMEOUT"}}"""));
        });

        Check("Claude's stream gives the chat once", () =>
        {
            const string init = """{"type":"system","subtype":"init","session_id":"s-1","tools":[],"model":"haiku"}""";
            Equal(new[] { Session("s-1") }, Read(Assistant.Claude, init, """{"type":"system","subtype":"hook_started","session_id":"s-1"}""", init));
            Equal(Array.Empty<ClaudeEvent>(), Read(Assistant.Claude, """{"type":"system","subtype":"init","session_id":""}""", """{"type":"system"}"""));
        });

        Check("the chat's id is not part of the answer, and an empty answer names who gave it", () =>
        {
            var a = new AskAnswer();
            var q = a.Begin();
            Equal(AskOutcomeKind.Ignore, a.Take(Session("abc"), q).Kind);
            a.Take(Text("Hi"), q);
            Equal(new AskOutcome(AskOutcomeKind.Done, "Hi"), a.Take(Done, q));
            foreach (var who in All) Equal(new AskOutcome(AskOutcomeKind.Failed, who.ShortName() + " gave no answer"), a.Take(Done, a.Begin(), who));
        });

        Check("failures name the assistant and say how to sign in", () =>
        {
            Equal(new[] { "Claude Code is not installed", "Codex is not installed", "Antigravity is not installed" }, All.Select(a => AskFailure.NotInstalled(a)).ToArray());
            Equal(new[]
            {
                "Claude Code is not signed in. Open a terminal, run claude and type /login.", "Codex is not signed in. Open a terminal and run codex login.",
                "Antigravity is not signed in. Open a terminal, run agy and sign in.",
            }, All.Select(a => AskFailure.NotSignedIn(a)).ToArray());
            Equal(new[] { "Your Claude plan's limit is reached", "Your ChatGPT plan's limit is reached", "Your Antigravity limit is reached" },
                All.Select(a => AskFailure.LimitReached(a)).ToArray());
            foreach (var a in All)
            {
                Equal(a.ShortName() + " stopped without an answer", AskFailure.AfterExit("", a));
                Equal(AskFailure.NotSignedIn(a), AskFailure.AfterExit("ERROR: Not logged in", a));
                Equal(AskFailure.NotSignedIn(a), AskFailure.FromText("HTTP 401 from server", a));
                Equal(AskFailure.LimitReached(a), AskFailure.FromText("You've hit your usage limit.", a));
                Equal("Could not start " + a.ShortName(), AskFailure.CouldNotStart(a));
                NoDashes(AskFailure.NotSignedIn(a) + AskFailure.TooMuch(a));
            }
        });
    }
}
