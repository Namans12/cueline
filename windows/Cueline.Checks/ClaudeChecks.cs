using System.Text.Json;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>Claude Code's stream, how it is started, where it is looked for and what its failures say (the stream
/// checks of AskTextChecks.swift, ClaudeRunChecks.swift and AskFailureChecks.swift).</summary>
static class ClaudeChecks
{
    const string Delta = """{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hi"}}}""";
    const string Stop = """{"type":"stream_event","event":{"type":"message_stop"}}""";
    const string OkResult = """{"type":"result","subtype":"success","is_error":false,"result":"Hi"}""";
    static readonly ClaudeEvent Done = new ClaudeEvent.Done(), Hi = new ClaudeEvent.Text("Hi");
    static ClaudeEvent Failed(string t) => new ClaudeEvent.Failed(t);

    static ClaudeEvent[] Events(params string[] lines)
    {
        var s = new ClaudeStream();
        return lines.SelectMany(s.Read).ToArray();
    }

    public static void Run()
    {
        Check("Claude's stream: the recorded run gives its answer text, then done once", () =>
        {
            var lines = RepoFiles.Read("tests/fixtures/claude-stream.jsonl").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Equal(28, lines.Length);
            using var result = JsonDocument.Parse(lines.First(l => l.Contains("\"type\":\"result\"")));
            var all = Events(lines);
            Expect(all[^1] == Done && all.Count(e => e == Done) == 1);
            var text = string.Concat(all.OfType<ClaudeEvent.Text>().Select(t => t.Value));
            Expect(text.Length > 0);
            Equal(result.RootElement.GetProperty("result").GetString(), text);
        });

        Check("Claude's stream: errors, junk and lines that add nothing", () =>
        {
            Equal(new[] { Failed("Not logged in") }, Events("""{"type":"result","is_error":true,"result":"Not logged in"}"""));
            Equal(new[] { Hi, Failed("Rate limited") }, Events(Delta, """{"type":"result","is_error":true,"result":"Rate limited"}"""));
            Equal(new[] { Failed("Claude stopped without an answer.") }, Events("""{"type":"result","is_error":true}"""));
            Equal(Array.Empty<ClaudeEvent>(), Events("not json", "", "   ", "[1,2]", "{", "42", """{"type":7}""", "\"x\""));
            Equal(new[] { Hi, Done }, Events(Delta, Stop, OkResult), "a successful result after message_stop gives nothing");
            Equal(Array.Empty<ClaudeEvent>(), Events(
                """{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"thinking_delta","thinking":"hm"}}}""",
                """{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"signature_delta","signature":"s"}}}""",
                """{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":""}}}""",
                """{"type":"mystery","x":1}""", """{"type":"stream_event","event":{"type":"mystery"}}""", """{"type":"stream_event"}""",
                """{"type":"stream_event","event":[]}""", """{"type":"system","subtype":"init"}""", """{"type":"rate_limit_event"}"""));
            Equal(new[] { Hi, Done }, Events(Delta, """{"type":"assistant","message":{"content":[{"type":"text","text":"Hi"}]}}""", Stop, Stop));
            Equal(new[] { Hi, Done }, Events(Delta, OkResult, OkResult), "a result with no message_stop still ends it, once");
        });

        Check("Claude's arguments are the Mac's fixed flags, one per argument, rules last", () =>
        {
            Equal(new[]
            {
                "-p", "--output-format", "stream-json", "--include-partial-messages", "--verbose", "--no-session-persistence",
                "--tools", "", "--setting-sources", "", "--strict-mcp-config", "--settings", """{"alwaysThinkingEnabled":false}""",
                "--model", "sonnet", "--append-system-prompt", "RULES TEXT",
            }, Assistant.Claude.Arguments(ChatPlan.Plain, "sonnet", "RULES TEXT", "").ToArray());
            Equal("haiku", Assistant.Claude.Arguments(ChatPlan.Plain, "haiku", "x", "")[14]);
            Equal("haiku", Assistant.Claude.Arguments(ChatPlan.Plain, "opus", "x", "")[14], "anything unknown is Faster");
        });

        Check("Claude's environment drops the API keys and provider switches, keeps the rest", () =>
        {
            var env = Assistants.Environment(new Dictionary<string, string>
            {
                ["ANTHROPIC_API_KEY"] = "k", ["anthropic_auth_token"] = "t", ["CLAUDE_CODE_USE_BEDROCK"] = "1", ["CLAUDE_CODE_USE_VERTEX"] = "1",
                ["USERPROFILE"] = @"C:\Users\x", ["Path"] = @"C:\Windows",
            }, null);
            Equal(new[] { "Path", "USERPROFILE" }, env.Keys.Order().ToArray());
            Equal(@"C:\Windows", env["PATH"], "names in any case, as Windows reads them");
        });

        Check("Claude is looked for in its install folder, npm's, then PATH, never in a relative folder", () =>
        {
            Equal(new[]
            {
                @"C:\Users\x\.local\bin\claude.exe", @"C:\Users\x\.local\bin\claude.cmd", @"C:\Users\x\AppData\Roaming\npm\claude.exe", @"C:\Users\x\AppData\Roaming\npm\claude.cmd",
                @"D:\tools\claude.exe", @"D:\tools\claude.cmd", @"E:\my bin\claude.exe", @"E:\my bin\claude.cmd",
            }, Assistant.Claude.Candidates(@"C:\Users\x", @"C:\Users\x\AppData\Roaming", @"C:\Users\x\AppData\Local", [@"D:\tools;;.;bin; ""E:\my bin\"" ", @"D:\tools", null]).ToArray());
        });

        Check("npm's claude.cmd is read for the program it starts, so cmd.exe never sees the arguments", () =>
        {
            const string head = "@ECHO off\r\nGOTO start\r\n:find_dp0\r\nSET dp0=%~dp0\r\nEXIT /b\r\n:start\r\nSETLOCAL\r\nCALL :find_dp0\r\n";
            const string node = head + "\r\nIF EXIST \"%dp0%\\node.exe\" (\r\n  SET \"_prog=%dp0%\\node.exe\"\r\n) ELSE (\r\n  SET \"_prog=node\"\r\n)\r\n\r\n" +
                "endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & \"%_prog%\"  \"%dp0%\\node_modules\\@anthropic-ai\\claude-code\\cli.js\" %*\r\n";
            Equal(@"C:\npm\node_modules\@anthropic-ai\claude-code\cli.js", ClaudeLaunch.ShimTarget(node, @"C:\npm"));
            Equal(@"C:\npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe",
                ClaudeLaunch.ShimTarget(head + "\"%dp0%\\node_modules\\@anthropic-ai\\claude-code\\bin\\claude.exe\"   %*\r\n", @"C:\npm"));
            Equal(null, ClaudeLaunch.ShimTarget("@echo hello", @"C:\npm"));
        });

        Check("command lines are quoted the way Windows programs read them", () =>
        {
            Equal("a.exe -p \"\" \"two words\" \"say \\\"hi\\\"\" C:\\x\\ \"C:\\a b\\\\\" \"{\\\"k\\\":false}\" \"x\\\\\\\"y\" \"l1\nl2\"",
                CommandLine.Join(["a.exe", "-p", "", "two words", "say \"hi\"", @"C:\x\", @"C:\a b\", "{\"k\":false}", "x\\\"y", "l1\nl2"]));
        });

        Check("the version number in `claude --version`", () =>
        {
            Equal("2.1.292", ClaudeLaunch.VersionNumber("2.1.292 (Claude Code)\n"));
            Equal(null, ClaudeLaunch.VersionNumber("no version here"));
        });

        Check("failure texts map to the right message", () =>
        {
            foreach (var text in new[]
                     {
                         "Failed to authenticate: OAuth session expired and could not be refreshed", "Not logged in \u00B7 Please run /login", "please LOG IN",
                         "Error: not signed in", "Unauthorized", "Authentication required", "Status: 401", "(401)", "HTTP/1.1 401 x", "code=401",
                     })
                Equal(AskFailure.NotSignedIn(), AskFailure.FromText(text), text);
            foreach (var text in new[] { "Could not find chat 2c401f3a-9b1e", "order 14015 failed", "the 4010 id", "id 0401", "boom" })
                Equal(text, AskFailure.FromText(text), "not a sign-in");
            Equal(AskFailure.LimitReached(), AskFailure.FromText("Claude AI usage limit reached|1760000000"));
            Equal(AskFailure.LimitReached(), AskFailure.FromText("Rate LIMIT hit"));
            Equal("boom", AskFailure.FromText("  boom \n"));
            Equal("Claude Code stopped without an answer", AskFailure.FromText(""));
            Equal("Claude Code is not installed", AskFailure.NotInstalled());
            Equal("Claude Code is not signed in. Open a terminal, run claude and type /login.", AskFailure.NotSignedIn());
            Equal("Your Claude plan's limit is reached", AskFailure.LimitReached());
            Equal("No answer in 30 s", AskFailure.TimedOut(30));
            foreach (var m in new[] { AskFailure.NotInstalled(), AskFailure.NotSignedIn(), AskFailure.LimitReached(), AskFailure.Stopped(), AskFailure.CouldNotStart() }) NoDashes(m);
        });

        Check("a Claude Code that exits without an answer fails at once with its last error line", () =>
        {
            Equal(AskFailure.Stopped(), AskFailure.AfterExit(""));
            Equal(AskFailure.Stopped(), AskFailure.AfterExit(" \n\n  "));
            Equal(AskFailure.NotSignedIn(), AskFailure.AfterExit("Not logged in \u00B7 Please run /login\r\n"));
            Equal(AskFailure.LimitReached(), AskFailure.AfterExit("warming up\nClaude AI usage limit reached\n"));
            Equal("second line", AskFailure.AfterExit("first\r\n  second line \r\n\r\n"));
            Equal(new string('x', 120), AskFailure.AfterExit("a\n" + new string('x', 300)));
        });
    }
}
