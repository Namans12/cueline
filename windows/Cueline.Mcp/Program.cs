using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Cueline.Core;

// cueline-mcp.exe: the stdio MCP server Claude Code starts for the Cueline plugin (CueMCP/main.swift). It reads JSON-RPC
// lines on stdin, answers them with McpServer, and passes each tool call to the running app over its pipe, which only
// this Windows user can open. Nothing but JSON-RPC lines goes to stdout; it never crashes on bad input. It has no
// network code. `--pipe <name>` is for the checks.

var me = WindowsIdentity.GetCurrent().User!;
var named = Array.IndexOf(args, "--pipe");
var pipeName = named >= 0 && named + 1 < args.Length ? args[named + 1] : PluginWire.PipeName(me.Value);
var server = new McpServer(CallApp);
var utf8 = new UTF8Encoding(false);
using var input = new StreamReader(Console.OpenStandardInput(), utf8);
using var output = Console.OpenStandardOutput();
try
{
    while (input.ReadLine() is { } line)
    {
        if (server.Handle(line) is not { } reply) continue;
        output.Write(utf8.GetBytes(reply + "\n"));
        output.Flush();
    }
}
catch (IOException) { }   // Claude Code has gone, so there is no one left to answer
return 0;

// One tool call: one request line to the app, one reply line back.
ToolResult CallApp(string tool, JsonElement arguments)
{
    const int answerLimit = 15_000;   // a script load waits for the strip's page
    var request = PluginWire.Request(tool, arguments);
    if (request.Length > PluginWire.MaxRequest) return new(false, PluginWire.TooBig);
    using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
    try { pipe.Connect(1000); }
    catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return new(false, PluginWire.NotRunning); }
    using var limit = new CancellationTokenSource(answerLimit);
    try
    {
        // Someone else's pipe with this name must not get the text.
        if (!me.Equals(pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)))) return new(false, PluginWire.NotRunning);
        pipe.WriteAsync(request, limit.Token).AsTask().GetAwaiter().GetResult();
        var (reply, _) = PluginWire.ReadLine(pipe, PluginWire.MaxRequest, limit.Token).GetAwaiter().GetResult();
        return reply is null ? new(false, "Cueline did not answer. Try again.") : PluginWire.ParseReply(reply);
    }
    catch (OperationCanceledException) { return new(false, "Cueline did not answer in time. Try again."); }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return new(false, "Cueline did not take the request. Try again."); }
}
