using System.Text;
using System.Text.Json;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The Claude Code plugin (PluginChecks.swift, PluginInstallChecks.swift and the MCP checks): what its tools
/// accept and say, the lines between the helper and the app, the helper's JSON-RPC, and the Install button's commands.</summary>
static class PluginChecks
{
    static ToolResult Ok(string t) => new(true, t);
    static ToolResult No(string t) => new(false, t);
    static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
    static JsonElement Str(string s) => Json(JsonSerializer.Serialize(s));

    static McpServer Server(List<string>? calls = null, ToolResult? answer = null) => new((tool, args) =>
    {
        calls?.Add(tool + " " + args.GetRawText());
        return answer ?? Ok("done");
    });

    static JsonElement Reply(string line, McpServer? s = null) => Json((s ?? Server()).Handle(line)!);
    static int Code(string line) => Reply(line).GetProperty("error").GetProperty("code").GetInt32();

    public static void Run()
    {
        Check("plugin: show_on_strip text is checked", () =>
        {
            Equal(Ok("Hello from Claude"), PluginTool.Text(Str("  Hello from Claude \n")));
            foreach (var empty in new JsonElement?[] { Str(""), Str(" \n\t"), null, Json("42") }) Equal(No(PluginTool.NoText), PluginTool.Text(empty));
            Equal(Ok(new string('a', 2000)), PluginTool.Text(Str(new string('a', 2000))));
            Equal(No("That text is too long for the strip."), PluginTool.Text(Str(new string('a', 2001))));
            Expect(PluginTool.Text(Str(string.Concat(Enumerable.Repeat("\U0001F600", 2000)))).Ok, "characters, not UTF-16 units");
            Equal("Cueline is busy with an Ask. Try again in a moment.", PluginTool.Busy);
            Equal("Cueline is not running. Open Cueline and try again.", PluginWire.NotRunning);
        });

        Check("plugin: load_script is refused only while Ask listens or thinks", () =>
        {
            Equal(PluginTool.Busy, PluginTool.LoadRefusal(new AskState.Listening(0)));
            Equal(PluginTool.Busy, PluginTool.LoadRefusal(new AskState.Thinking(0)));
            foreach (var s in new AskState[] { new AskState.Idle(), new AskState.Answer(), new AskState.Error("x") }) Equal(null, PluginTool.LoadRefusal(s));
        });

        Check("plugin: a script name gets the drop's checks", () =>
        {
            Equal(Ok("pitch.md"), PluginTool.ScriptName(Str("pitch.md")));
            Equal(Ok("Pitch.md"), PluginTool.ScriptName(Str(" Pitch ")), "no extension is markdown");
            Equal(Ok("talk.cueline.md"), PluginTool.ScriptName(Str("talk.cueline.md")));
            Equal(Ok("notes.TXT"), PluginTool.ScriptName(Str("notes.TXT")));
            Equal(Ok("b.md"), PluginTool.ScriptName(Str("/tmp/a/b.md")), "a path keeps only its file name");
            Equal(Ok("b.md"), PluginTool.ScriptName(Str(@"C:\talks\b.md")));
            Equal(No(ScriptFile.TypesMessage), PluginTool.ScriptName(Str("slides.pdf")));
            foreach (var none in new JsonElement?[] { Str(""), Str("/"), null, Json("3") }) Equal(No(PluginTool.NoName), PluginTool.ScriptName(none));
            Expect(PluginTool.Markdown(Str("# Hi")) == "# Hi" && PluginTool.Markdown(null) == "" && PluginTool.Markdown(Json("3")) == "");
        });

        Check("plugin: strip_status line", () =>
        {
            Equal("pitch.md, line 1 of 12, Steady pace, playing", PluginTool.Status("pitch.md", 0, 12, voice: false, playing: true));
            Equal("Sample script, line 12 of 12, Follow my voice, paused", PluginTool.Status("Sample script", 11, 12, voice: true, playing: false));
            Equal("a.md, line 3 of 3, Steady pace, paused", PluginTool.Status("a.md", 40, 3, voice: false, playing: false));
            Equal("a.md, line 1 of 1, Steady pace, paused", PluginTool.Status("a.md", -2, 0, voice: false, playing: false));
        });

        Check("plugin: the request and reply lines between the helper and the app", () =>
        {
            var req = PluginWire.Request("show_on_strip", Json("""{"text":"Hi\nthere \u20ac"}"""));
            Expect(req[^1] == (byte)'\n' && !req[..^1].Contains((byte)'\n'), "one line, newline-terminated");
            var parsed = PluginWire.ParseRequest(req[..^1])!.Value;
            Expect(parsed.Tool == "show_on_strip" && parsed.Args.GetProperty("text").GetString() == "Hi\nthere \u20ac");
            foreach (var none in new[] { """{"tool":"strip_status"}""", """{"tool":"strip_status","args":null}""" })
                Equal(0, PluginWire.ParseRequest(Encoding.UTF8.GetBytes(none))!.Value.Args.EnumerateObject().Count());
            foreach (var bad in new[] { "", "nope", "[]", """{"args":{}}""", """{"tool":3}""", """{"tool":"x","args":[1]}""" })
                Expect(PluginWire.ParseRequest(Encoding.UTF8.GetBytes(bad)) is null, "refused: " + bad);
            foreach (var r in new[] { Ok("line 1"), No(PluginTool.Busy) })
            {
                var line = PluginWire.Reply(r);
                Expect(line[^1] == (byte)'\n');
                Equal(r, PluginWire.ParseReply(line[..^1]));
            }
            foreach (var bad in new[] { "garbage", "[]", "{}", """{"ok":true}""", """{"ok":"yes","text":"x"}""", """{"ok":false,"text":"x"}""" })
                Equal(No(PluginWire.Unreadable), PluginWire.ParseReply(Encoding.UTF8.GetBytes(bad)), bad);
            Equal(1_048_576, PluginWire.MaxRequest);
        });

        Check("mcp: initialize, ping and tools/list", () =>
        {
            var init = Reply("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26"}}""");
            Equal("2025-03-26", init.GetProperty("result").GetProperty("protocolVersion").GetString());
            Equal("cueline", init.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString());
            Expect(init.GetProperty("id").GetInt32() == 1 && init.GetProperty("jsonrpc").GetString() == "2.0");
            Equal("2025-06-18", Reply("""{"jsonrpc":"2.0","id":"a","method":"initialize"}""").GetProperty("result").GetProperty("protocolVersion").GetString());
            Equal("{}", Reply("""{"jsonrpc":"2.0","id":2,"method":"ping"}""").GetProperty("result").GetRawText());
            var tools = Reply("""{"jsonrpc":"2.0","id":3,"method":"tools/list"}""").GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
            Equal(new[] { "show_on_strip", "load_script", "strip_status" }, tools.Select(t => t.GetProperty("name").GetString()).ToArray());
            Equal("""["name","markdown"]""", tools[1].GetProperty("inputSchema").GetProperty("required").GetRawText());
            // The words the assistant reads are the Mac's.
            var swift = RepoFiles.Read("mac/Sources/PresenterCore/MCPServer.swift");
            foreach (var t in tools) Expect(swift.Contains(t.GetProperty("description").GetString()!), t.GetProperty("name").GetString());
        });

        Check("mcp: tools/call reaches the app and carries its answer or its refusal", () =>
        {
            var calls = new List<string>();
            var r = Reply("""{"jsonrpc":"2.0","id":"x-1","method":"tools/call","params":{"name":"show_on_strip","arguments":{"text":"Hi"}}}""", Server(calls)).GetProperty("result");
            Equal(new[] { """show_on_strip {"text":"Hi"}""" }, calls.ToArray());
            Expect(!r.GetProperty("isError").GetBoolean() && r.GetProperty("content")[0].GetProperty("text").GetString() == "done");
            calls.Clear();
            foreach (var none in new[] { "", ""","arguments":null""" })
                Reply("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"strip_status"X}}""".Replace("X", none), Server(calls));
            Equal(new[] { "strip_status {}", "strip_status {}" }, calls.ToArray());
            var no = Reply("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"strip_status"}}""", Server(answer: No("Cueline is not running."))).GetProperty("result");
            Expect(no.GetProperty("isError").GetBoolean() && no.GetProperty("content")[0].GetProperty("text").GetString() == "Cueline is not running.");
        });

        Check("mcp: broken lines, wrong ids and notifications", () =>
        {
            foreach (var quiet in new[] { "", "   ", """{"jsonrpc":"2.0","method":"notifications/initialized"}""", """{"jsonrpc":"2.0","id":9,"result":{}}""", """{"jsonrpc":"2.0","method":"tools/call","params":{"name":"strip_status"}}""" })
                Equal(null, Server().Handle(quiet), quiet);
            Equal(-32700, Code("{nope"));
            foreach (var bad in new[] { "[]", "3", "\"x\"", "null", """{"id":1}""", """{"id":true,"method":"ping"}""", """{"id":null,"method":"ping"}""", """{"id":[1],"method":"ping"}""" }) Equal(-32600, Code(bad), bad);
            Equal(-32601, Code("""{"id":1,"method":"resources/list"}"""));
            Equal(-32602, Code("""{"id":1,"method":"tools/call","params":{"name":"rm"}}"""));
            Equal(-32602, Code("""{"id":1,"method":"tools/call"}"""));
            Equal(-32602, Code("""{"id":1,"method":"tools/call","params":{"name":"strip_status","arguments":[1]}}"""));
            Expect(!Server(answer: Ok("a\nb")).Handle("""{"id":1,"method":"tools/call","params":{"name":"strip_status"}}""")!.Contains('\n'), "always one line");
        });

        Check("plugin install: the commands are the Mac's", () =>
        {
            Equal(new[] { "plugin", "marketplace", "add", "Namans12/cueline", "--json", "--sparse", ".claude-plugin", "claude-plugin" }, PluginInstall.AddMarketplace.ToArray());
            Equal(new[] { "plugin", "install", "cueline@cueline", "--json" }, PluginInstall.InstallPlugin.ToArray());
            Equal(new[] { "plugin", "list", "--json" }, PluginInstall.ListPlugins.ToArray());
            Expect(RepoFiles.Read("mac/Sources/PresenterCore/PluginInstall.swift").Contains($"marketplaceSource = \"{PluginInstall.MarketplaceSource}\""));
        });

        Check("plugin: the shared files start the helper on both the Mac and Windows", () =>
        {
            var start = Json(RepoFiles.Read("claude-plugin/.mcp.json")).GetProperty("mcpServers").GetProperty("cueline").GetProperty("command").GetString();
            Equal("${CLAUDE_PLUGIN_ROOT}/bin/cueline-mcp", start);   // Windows finds the .cmd beside it
            Equal("@\"%LOCALAPPDATA%\\Cueline\\" + PluginWire.HelperName + "\" %*\n", RepoFiles.Read("claude-plugin/bin/cueline-mcp.cmd"));
            var mac = RepoFiles.Read("claude-plugin/bin/cueline-mcp");
            Expect(mac.StartsWith("#!/bin/sh\n") && mac.EndsWith("exec \"$HOME/Library/Application Support/Cueline/cueline-mcp\" \"$@\"\n"), mac);
        });

        Check("plugin install: an existing install is found in the list", () =>
        {
            Expect(PluginInstall.IsInstalled("""[{"id":"code-review@claude-plugins-official","enabled":true},{"id":"cueline@cueline","enabled":true}]"""));
            foreach (var not in new[] { """[{"id":"cueline@other"},{"id":"x@cueline"}]""", "[]", "", "not json", "{}", """{"id":"cueline@cueline"}""", "[1,2]", """[{"id":3}]""" })
                Expect(!PluginInstall.IsInstalled(not), not);
        });

        Check("plugin rows: Codex and Antigravity get the helper by its full path, and are asked whether they have it", () =>
        {
            const string helper = @"C:\Users\a b\AppData\Local\Cueline\cueline-mcp.exe";
            Equal(new[] { "mcp", "add", "cueline", "--", helper }, PluginInstall.AddArguments(Assistant.Codex, helper).ToArray());
            Equal(new[] { "mcp", "add", "cueline", helper }, PluginInstall.AddArguments(Assistant.Antigravity, helper).ToArray());
            Equal(new[] { "mcp", "list", "--json" }, PluginInstall.ListArguments(Assistant.Codex).ToArray());
            Equal(new[] { "mcp", "list" }, PluginInstall.ListArguments(Assistant.Antigravity).ToArray());
            Expect(PluginInstall.IsAdded(Assistant.Codex, """[{"name":"other"},{"name":"cueline","transport":{}}]"""));
            foreach (var not in new[] { "[]", "", "cueline", """[{"name":"cueline2"}]""", """[{"name":"x","command":"cueline"}]""" }) Expect(!PluginInstall.IsAdded(Assistant.Codex, not), not);
            Expect(PluginInstall.IsAdded(Assistant.Antigravity, "NAME     TYPE\r\nother    stdio\r\ncueline  stdio  enabled\r\n"));
            foreach (var not in new[] { "", "NAME TYPE", "cueline2 stdio", "other cueline" }) Expect(!PluginInstall.IsAdded(Assistant.Antigravity, not), not);
        });

        Check("plugin install: failure text", () =>
        {
            Equal("Remote branch x not found", PluginInstall.FailureMessage("", "\n  \nRemote branch x not found\nmore\n"));
            Equal("real reason", PluginInstall.FailureMessage("", "---\nreal reason\n"), "skips lines with no words");
            Equal("Failed to install plugin \"x\"", PluginInstall.FailureMessage("", "\u2718 Failed to install plugin \"x\"\r\n"));
            Equal("Manifest is missing", PluginInstall.FailureMessage("log line\n{\"outcome\":\"failed\",\"message\":\"Manifest is missing\"}", " \n"));
            Equal("The install did not finish.", PluginInstall.FailureMessage("", ""));
            Equal("The install did not finish.", PluginInstall.FailureMessage("noise\n[1]\n3", ""));
            var cut = PluginInstall.FailureMessage("", string.Concat(Enumerable.Repeat("word ", 60)));
            Expect(cut.Length <= 120 && cut.StartsWith("word word"));
            Equal("Not found - try again - later", PluginInstall.FailureMessage("", "Not found \u2014 try again \u2013 later"));
        });

        Check("the page session knows the line and says how each load ended, for the plugin", () =>
        {
            var set = new PresenterSettings();
            var s = new PageSession(() => set);
            var ended = new List<string>();
            s.LoadEnded += (name, error) => ended.Add($"{name}|{error}");
            Expect(!s.TakesScript, "not before the page is there");
            s.Message("""{"type":"loaded","lines":3}""");
            Expect(s.TakesScript && s.Lines == 3 && s.Line == 0 && ended.Count == 0, "the sample is nobody's load");
            s.Message("""{"type":"position","line":2,"playing":true}""");
            Equal(2, s.Line);
            s.Load("a.md", "x");
            Expect(!s.TakesScript);
            s.Message("""{"type":"loaded","lines":7}""");
            Expect(s.TakesScript && s.Lines == 7 && s.Line == 0);
            s.Load("b.md", "");
            s.Message("""{"type":"error","message":"No lines."}""");
            s.Load("c.md", new string('a', ScriptFile.MaxTextChars + 1));
            s.Load("d.md", "x");
            s.Load("e.md", "x");   // the user's newer choice wins: only that one is recorded
            s.Message("""{"type":"loaded","lines":1}""");
            s.Message("""{"type":"loaded","lines":1}""");
            Equal(new[] { "a.md|", "|No lines.", "|" + ScriptFile.TooBigMessage, "e.md|" }, ended.ToArray());
        });

        Check("a plugin card pauses what runs, replaces a card, and is refused while Ask is busy", () =>
        {
            var f = new AskFlow();
            Equal(new AskEffect[] { new AskEffect.PausePlayback() }, f.Handle(new AskEvent.Show(), false).ToArray());
            Equal<AskState>(new AskState.Answer(), f.State);
            Equal(0, f.Handle(new AskEvent.Show(), true).Count, "replaces its own card");
            Equal(new AskEffect[] { new AskEffect.ResumePlayback() }, f.Handle(new AskEvent.Close(), true).ToArray());
            f.Handle(new AskEvent.PillClick(0), false);
            Equal(0, f.Handle(new AskEvent.Show(), true).Count);
            Equal<AskState>(new AskState.Listening(0), f.State);
        });
    }
}
