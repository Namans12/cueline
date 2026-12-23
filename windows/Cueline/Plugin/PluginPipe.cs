using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using Cueline.Core;

namespace Cueline.Plugin;

/// <summary>
/// The app's end of the Claude Code plugin (PluginSocket.swift): a named pipe that only this Windows user can open, and
/// never from another PC. Each connection carries one request line and gets one reply line, then closes. Pipe work runs
/// on background threads; each tool runs on the UI thread.
/// </summary>
sealed class PluginPipe(string name, SynchronizationContext ui, Func<string, System.Text.Json.JsonElement, Task<ToolResult>> run) : IDisposable
{
    /// <summary>How long the other side has to send its request, and to take its answer.</summary>
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    readonly CancellationTokenSource stop = new();

    /// <summary>The usual name, for this user.</summary>
    public static string DefaultName => PluginWire.PipeName(WindowsIdentity.GetCurrent().User!.Value);

    /// <summary>Starts listening. False (and logged) when the pipe could not be made: the plugin then says Cueline is
    /// not running.</summary>
    public bool Start()
    {
        try
        {
            var first = Create(PipeOptions.FirstPipeInstance);   // refused if another program already has this name
            _ = Task.Run(() => Listen(first));
            Log.Write("plugin: listening");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("plugin: the pipe could not be made: " + e.Message);
            return false;
        }
    }

    NamedPipeServerStream Create(PipeOptions more = PipeOptions.None)
    {
        var me = WindowsIdentity.GetCurrent().User!;
        var rights = new PipeSecurity();
        rights.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        rights.SetOwner(me);   // the helper checks this
        rights.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        rights.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | more, 0, 0, rights);
    }

    async Task Listen(NamedPipeServerStream pipe)
    {
        while (true)
        {
            try { await pipe.WaitForConnectionAsync(stop.Token); }
            catch (IOException) { }   // it connected and went away again: Serve finds that out
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { await pipe.DisposeAsync(); return; }
            NamedPipeServerStream next;
            // The next one is made before this one is served, so the name is never free for another program.
            try { next = Create(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write("plugin: the pipe stopped: " + e.Message);
                await pipe.DisposeAsync();
                return;
            }
            var served = pipe;
            _ = Task.Run(() => Serve(served));
            pipe = next;
        }
    }

    async Task Serve(NamedPipeServerStream pipe)
    {
        await using var _ = pipe;
        try
        {
            using var reading = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            reading.CancelAfter(Limit);
            var (line, tooBig) = await PluginWire.ReadLine(pipe, PluginWire.MaxRequest, reading.Token);
            if (line is null && !tooBig) return;
            if (!FromThisUser(pipe)) { Log.Write("plugin: refused a request from another user"); return; }
            var result = tooBig ? new ToolResult(false, PluginWire.TooBig)
                : PluginWire.ParseRequest(line) is { } r ? await OnUi(r.Tool, r.Args)
                : new ToolResult(false, "Cueline could not read that request.");
            using var writing = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            writing.CancelAfter(Limit);
            await pipe.WriteAsync(PluginWire.Reply(result), writing.Token);
            // Closed once the other side has read it and gone.
            var rest = new byte[4096];
            while (await pipe.ReadAsync(rest, writing.Token) > 0) { }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { }
    }

    /// <summary>The pipe's rights already keep others out; this asks Windows who is really there.</summary>
    static bool FromThisUser(NamedPipeServerStream pipe)
    {
        var me = WindowsIdentity.GetCurrent().User;
        SecurityIdentifier? them = null;
        try { pipe.RunAsClient(() => { using var id = WindowsIdentity.GetCurrent(TokenAccessLevels.Query); them = id.User; }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
        return me is not null && them is not null && me.Equals(them);
    }

    Task<ToolResult> OnUi(string tool, System.Text.Json.JsonElement args)
    {
        var done = new TaskCompletionSource<ToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        ui.Post(async _ =>
        {
            try { done.TrySetResult(await run(tool, args)); }
            catch (Exception e)
            {
                Log.Write("plugin: " + e.GetType().Name);   // its message could hold the script
                done.TrySetResult(new(false, "Cueline could not do that. Try again."));
            }
        }, null);
        return done.Task.WaitAsync(stop.Token);
    }

    public void Dispose() => stop.Cancel();   // each pipe closes as its task ends
}
