using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Cueline.Core;
using Cueline.Plugin;

namespace Cueline;

/// <summary>The windows check's plugin items: the real helper (cueline-mcp.exe, beside this exe) spoken to as Claude Code
/// does, against a strip off every screen, over a pipe with a name of its own.</summary>
static partial class WindowsCheck
{
    /// <summary>The helper, running, as an MCP client sees it.</summary>
    sealed class HelperClient : IDisposable
    {
        readonly Process p;
        int id;

        public HelperClient(string exe, string pipe)
        {
            var utf8 = new UTF8Encoding(false);
            p = Process.Start(new ProcessStartInfo(exe, ["--pipe", pipe])
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, StandardInputEncoding = utf8, StandardOutputEncoding = utf8, CreateNoWindow = true,
            })!;
        }

        public async Task<JsonElement> Ask(string method, object? parameters = null)
        {
            await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = ++id, method, @params = parameters }));
            await p.StandardInput.FlushAsync();
            var line = await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20));
            return JsonDocument.Parse(line!).RootElement.GetProperty("result").Clone();
        }

        /// <summary>A tool's answer; a refusal starts with "refused: ".</summary>
        public async Task<string> Tool(string name, object arguments)
        {
            var r = await Ask("tools/call", new { name, arguments });
            return (r.GetProperty("isError").GetBoolean() ? "refused: " : "") + r.GetProperty("content")[0].GetProperty("text").GetString();
        }

        public bool EndsWhenInputCloses() { p.StandardInput.Close(); return p.WaitForExit(3000); }
        public void Dispose() { if (!p.HasExited) p.Kill(); p.Dispose(); }
    }

    static async Task CheckPlugin(List<Item> items)
    {
        void Is(string name, string value, bool ok) => items.Add(new("plugin: " + name, value, ok));
        var exe = Path.Combine(AppContext.BaseDirectory, PluginWire.HelperName);
        if (!File.Exists(exe)) { Is("the helper is beside Cueline.exe", "missing (build.ps1 puts it there)", false); return; }
        CheckHelperInstall(exe, Is);

        var pipe = "Cueline.Check." + Guid.NewGuid().ToString("N");
        using var client = new HelperClient(exe, pipe);
        var tools = await client.Ask("tools/list");
        Is("the helper lists three tools", tools.GetProperty("tools").GetArrayLength().ToString(), tools.GetProperty("tools").GetArrayLength() == 3);
        async Task Says(string name, string tool, object args, string expected)
        {
            var said = await client.Tool(tool, args);
            Is(name, said, said == expected);
        }
        await Says("without Cueline it says so", "strip_status", new { }, "refused: " + PluginWire.NotRunning);

        var who = new AskStandIn();
        using (var s = await TestStrip.Start(p => p with { Ears = () => who, Assistant = () => who }))
        {
            if (!await Until(() => s.Restored, 30000)) { Is("the strip starts", "it did not", false); return; }
            s.App.StartPlugin(pipe);
            async Task<string> Shown() => JsonSerializer.Deserialize<string>(await Page(s, Card)) ?? "";
            await Says("strip_status", "strip_status", new { }, $"check.md, line {RecoveryLine + 1} of {s.App.Session.Lines}, Steady pace, paused");
            await Says("show_on_strip", "show_on_strip", new { text = "Café \u20ac5, <b>\"quoted\"</b>\nsecond line" }, "Shown on the strip.");
            await Pump(200);
            var card = await Shown();
            Is("the card is on the page as plain text", card, card.Contains("Café €5, <b>\"quoted\"</b> second line"));
            await Says("a long text is refused", "show_on_strip", new { text = new string('a', 2001) }, "refused: " + PluginTool.TooLong);
            await Says("a load closes the card", "load_script", new { name = "talk", markdown = "# One\n\nHello there.\n\nGoodbye now.\n" }, "Loaded talk.md on the strip, 2 lines.");
            await Pump(200);
            card = await Shown();
            Is("the script is in, the card is gone", $"card {card}, script {s.App.State.ScriptTitle}", card == "none" && s.App.State.ScriptTitle == "talk.md");
            await Says("a script with no lines gets the page's reason", "load_script", new { name = "empty.md", markdown = "" }, "refused: " + await Refusal(s));
            await Says("a wrong file type is refused", "load_script", new { name = "slides.pdf", markdown = "x" }, "refused: " + ScriptFile.TypesMessage);
            s.App.Perform(KeyAction.Ask);
            await Says("while Ask listens a card is refused", "show_on_strip", new { text = "Hi" }, "refused: " + PluginTool.Busy);
            await Says("while Ask listens a load is refused", "load_script", new { name = "a.md", markdown = "x" }, "refused: " + PluginTool.Busy);
            s.App.Ask.Cancel();
            await Says("a request over 1 MB is refused", "load_script", new { name = "big.md", markdown = new string('a', PluginWire.MaxRequest) }, "refused: " + PluginWire.TooBig);

            await CheckPipe(pipe, Is);
            var many = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Raw(pipe, PluginWire.Request("strip_status", JsonDocument.Parse("{}").RootElement))));
            Is("eight at once all get an answer", many.Count(m => m.StartsWith("{\"ok\":true")).ToString(), many.All(m => m.StartsWith("{\"ok\":true")));
        }
        await Pump(300);
        await Says("after Cueline has quit it says so again", "strip_status", new { }, "refused: " + PluginWire.NotRunning);
        var ended = client.EndsWhenInputCloses();
        Is("the helper ends with Claude Code", YesNo(ended), ended);
    }

    /// <summary>Settings' own look-up and Install, in a scratch Claude Code folder, never in the user's own.</summary>
    static async Task CheckPluginInstall(List<Item> items)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"))) { items.Add(new("plugin install", "set CLAUDE_CONFIG_DIR to a scratch folder first", false)); return; }
        var before = await Task.Run(PluginInstaller.IsInstalled);
        items.Add(new("plugin install: not there at first", YesNo(!before), !before));
        var failure = await Task.Run(PluginInstaller.Install);
        items.Add(new("plugin install: Install", failure ?? "done", failure is null));
        var after = await Task.Run(PluginInstaller.IsInstalled);
        items.Add(new("plugin install: found afterwards", YesNo(after), after));
        failure = await Task.Run(PluginInstaller.Install);
        items.Add(new("plugin install: a second Install does no harm", failure ?? "done", failure is null));
    }

    /// <summary>What the page says about an empty script.</summary>
    static async Task<string> Refusal(TestStrip s)
    {
        string? said = null;
        void Note(string? name, string? error) => said ??= error;
        s.App.Session.LoadEnded += Note;
        s.App.Load("empty.md", "");
        await Until(() => said is not null, 3000);
        s.App.Session.LoadEnded -= Note;
        return said ?? "(nothing)";
    }

    /// <summary>Straight to the pipe, without the helper.</summary>
    static async Task<string> Raw(string pipe, byte[] request, int wait = 10000)
    {
        using var limit = new CancellationTokenSource(wait);
        using var c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await c.ConnectAsync(limit.Token);
        try
        {
            await c.WriteAsync(request, limit.Token);
            return await PluginWire.ReadLine(c, PluginWire.MaxRequest, limit.Token) is { Line: { } l } ? Encoding.UTF8.GetString(l) : "closed";
        }
        catch (IOException) { return "closed"; }
    }

    static async Task CheckPipe(string pipe, Action<string, string, bool> Is)
    {
        using (var c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification))
        {
            await c.ConnectAsync(3000);
            var me = WindowsIdentity.GetCurrent().User!;
            var rules = c.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
            var allowed = rules.Where(r => r.AccessControlType == AccessControlType.Allow).Select(r => r.IdentityReference).ToList();
            var network = rules.Any(r => r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Equals(new SecurityIdentifier(WellKnownSidType.NetworkSid, null)));
            Is("only this user can open the pipe, and not over the network", $"{allowed.Count} allowed, network refused={YesNo(network)}", allowed.Count == 1 && allowed[0].Equals(me) && network);
        }
        var broken = await Raw(pipe, "nonsense\n"u8.ToArray());
        Is("a broken request gets a plain answer", broken, broken.Contains("could not read that request"));
        var clock = Stopwatch.StartNew();
        var silent = await Raw(pipe, "{\"tool\""u8.ToArray());
        Is("half a request is given up", $"{silent} after {clock.Elapsed.TotalSeconds:0.0} s", silent == "closed" && clock.Elapsed.TotalSeconds is > 4 and < 7);
        var taken = false;
        try { using var second = new PluginPipe(pipe, SynchronizationContext.Current!, (_, _) => Task.FromResult(new ToolResult(true, ""))); taken = second.Start(); }
        catch (IOException) { }
        Is("a second program cannot take the name", taken ? "it did" : "refused", !taken);
    }

    /// <summary>The copy of the helper, in a scratch folder: put there, left alone, and replaced even while it runs.</summary>
    static void CheckHelperInstall(string exe, Action<string, string, bool> Is)
    {
        var folder = Directory.CreateTempSubdirectory("cueline-check-").FullName;
        try
        {
            var to = Path.Combine(folder, PluginWire.HelperName);
            var first = PluginHelper.Install(exe, folder) && new FileInfo(to).Length == new FileInfo(exe).Length;
            Is("the helper is copied", YesNo(first), first);
            using (var running = new HelperClient(to, "none"))
            {
                var newer = Path.Combine(folder, "newer.exe");
                File.Copy(exe, newer);
                File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddHours(1));
                var replaced = PluginHelper.Install(newer, folder) && File.GetLastWriteTimeUtc(to) == File.GetLastWriteTimeUtc(newer);
                Is("a new one takes its place while the old one runs", YesNo(replaced), replaced);
                running.EndsWhenInputCloses();
            }
            PluginHelper.Install(Path.Combine(folder, "newer.exe"), folder);
            var left = Directory.GetFiles(folder, ".*").Length;
            Is("the old one is deleted at the next start", $"{left} left", left == 0);
        }
        finally { try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
}
