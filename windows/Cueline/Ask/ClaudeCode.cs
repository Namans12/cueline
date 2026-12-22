using System.ComponentModel;
using System.Security.AccessControl;
using System.Security.Principal;
using Cueline.Core;
using Microsoft.Win32;

namespace Cueline.Ask;

/// <summary>Finding and starting the user's own Claude Code (AssistantRunner.swift): never with an API key, always from
/// Cueline's own empty folder, and never through cmd.exe.</summary>
static class ClaudeCode
{
    /// <summary>Claude Code runs here, so it sees none of the user's files or projects.</summary>
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cueline", "ask");

    /// <summary>--ask-check --with: a stand-in for Claude Code, so failures can be tested.</summary>
    internal static string? Instead;

    static readonly object gate = new();
    static IReadOnlyList<string>? found;
    static long missingUntil;

    /// <summary>What to run, and its first arguments: claude.exe, or node and Claude Code's script. Null when it is not
    /// installed, which is looked for again after a minute (`again`: now).</summary>
    public static IReadOnlyList<string>? Find(bool again = false)
    {
        lock (gate)
        {
            if (found is not null && found.All(File.Exists)) return found;
            if (!again && Environment.TickCount64 < missingUntil) return null;
            var paths = Paths();
            found = (Instead is { } i ? [i] : ClaudeLaunch.Candidates(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), paths)).Where(File.Exists).Select(f => Command(f, paths)).FirstOrDefault(c => c is not null);
            if (found is null) missingUntil = Environment.TickCount64 + 60_000;
            return found;
        }
    }

    /// <summary>PATH as Cueline got it, and as it is now for the PC and the user (Claude Code installed since).</summary>
    static string?[] Paths()
    {
        static string? Read(RegistryKey root, string key) { using var k = root.OpenSubKey(key); return k?.GetValue("Path") as string; }
        return [Environment.GetEnvironmentVariable("PATH"),
            Read(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment"), Read(Registry.CurrentUser, "Environment")];
    }

    static IReadOnlyList<string>? Command(string file, string?[] paths)
    {
        if (!file.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)) return [file];
        var folder = Path.GetDirectoryName(file)!;
        try
        {
            if (ClaudeLaunch.ShimTarget(File.ReadAllText(file), folder) is not { } target || !File.Exists(target)) return null;
            if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return [target];
            var node = paths.SelectMany(p => (p ?? "").Split(';')).Select(f => f.Trim().Trim('"')).Where(Path.IsPathFullyQualified)
                .Prepend(folder).Select(f => Path.Combine(f, "node.exe")).FirstOrDefault(File.Exists);
            return node is null ? null : [node, target];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static ChildProcess Start(IReadOnlyList<string> command, IReadOnlyList<string> args, string input)
    {
        MakeFolder();
        return new ChildProcess([.. command, .. args], ClaudeLaunch.Environment(ChildProcess.OwnEnvironment()), Folder, input);
    }

    /// <summary>Readable by this user only (and by Windows itself).</summary>
    static void MakeFolder()
    {
        if (Directory.Exists(Folder)) return;
        var rights = new DirectorySecurity();
        rights.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var who in new IdentityReference[] { WindowsIdentity.GetCurrent().User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            rights.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        Directory.CreateDirectory(Path.GetDirectoryName(Folder)!);
        rights.CreateDirectory(Folder);
    }

    /// <summary>The installed version, or null when it does not say within `seconds`. Blocks: not on the UI thread.</summary>
    public static string? Version(IReadOnlyList<string> command, int seconds = 10)
    {
        try
        {
            using var child = Start(command, ["--version"], "");
            using var limit = new System.Threading.Timer(_ => child.Kill(), null, seconds * 1000, Timeout.Infinite);
            return ClaudeLaunch.VersionNumber(child.Output.ReadToEnd());
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>One whole question: every event, on the calling thread, until Claude Code is done, fails or is killed.
    /// `started` gets the running child, to kill it. `seconds`: a limit, for the checks (Ask has its own).</summary>
    public static void Run(string user, string model, string rules, Action<ChildProcess> started, Action<ClaudeEvent> events, int? seconds = null)
    {
        var ended = false;
        void Fail(string message) { if (!ended) events(new ClaudeEvent.Failed(message)); ended = true; }
        try
        {
            if (Find() is not { } command) { Fail(AskFailure.NotInstalled); return; }
            using var child = Start(command, ClaudeLaunch.Arguments(model, rules), user);
            started(child);
            var late = false;
            using var limit = seconds is { } s ? new System.Threading.Timer(_ => { late = true; child.Kill(); }, null, s * 1000, Timeout.Infinite) : null;
            var stream = new ClaudeStream();
            while (!ended && child.Output.ReadLine() is { } line)
                foreach (var e in stream.Read(line))
                {
                    if (ended) break;
                    if (e is ClaudeEvent.Failed f) { Fail(AskFailure.FromText(f.Message)); break; }
                    events(e);
                    ended = e is ClaudeEvent.Done;
                }
            if (ended) { child.WaitForExit(2000); return; }   // it is finishing by itself; the rest is ended by Dispose
            Fail(late ? AskFailure.TimedOut(seconds!.Value) : AskFailure.AfterExit(child.Errors()));
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            Log.Write("ask: Claude Code did not run: " + e.GetType().Name + ": " + e.Message);
            Fail(AskFailure.CouldNotStart);
        }
    }
}

/// <summary>Claude Code for Ask: one question at a time, its events on the UI thread. The words sent and the answer are
/// never written to the log.</summary>
sealed class ClaudeRunner(SynchronizationContext ui) : IAskRunner
{
    readonly object gate = new();
    ChildProcess? child;
    int question;

    public void Ask(string user, string model, string rules, Action<ClaudeEvent> events)
    {
        Cancel();
        int mine;
        lock (gate) mine = ++question;
        void Post(ClaudeEvent e)
        {
            try { ui.Post(_ => { if (mine == question) events(e); }, null); }   // `question` changes only on the UI thread
            catch (Exception x) when (x is InvalidOperationException or InvalidAsynchronousStateException) { }   // quitting
        }
        new Thread(() =>
        {
            ClaudeCode.Run(user, model, rules, c =>
            {
                lock (gate) { if (mine == question) { child = c; return; } }
                c.Kill();   // cancelled while it was starting
            }, Post);
            lock (gate) if (mine == question) child = null;
        }) { IsBackground = true, Name = "Cueline ask" }.Start();
    }

    public void Cancel()
    {
        lock (gate)
        {
            question++;
            child?.Kill();
            child = null;
        }
    }
}
