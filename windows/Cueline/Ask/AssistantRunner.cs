using System.ComponentModel;
using System.Security.AccessControl;
using System.Security.Principal;
using Cueline.Core;
using Microsoft.Win32;

namespace Cueline.Ask;

/// <summary>What to run for an assistant: an exe, or node and a script. `Folder`: where the command was found.</summary>
sealed record Found(IReadOnlyList<string> Command, string Folder);

/// <summary>Finding and starting the user's own Claude Code, Codex or Antigravity (AssistantRunner.swift): never with an
/// API key, always from Cueline's own empty folder (or a picked Claude chat's), and never through cmd.exe.</summary>
static class AssistantCli
{
    /// <summary>The assistants run here, so they see none of the user's files or projects.</summary>
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cueline", "ask");

    /// <summary>--ask-check --with: a stand-in for the assistant, so failures can be tested.</summary>
    internal static string? Instead;

    static readonly object gate = new();
    static readonly Dictionary<Assistant, Found> found = [];
    static readonly Dictionary<Assistant, long> missingUntil = [];

    /// <summary>Null when it is not installed, which is looked for again after a minute (`again`: now).</summary>
    public static Found? Find(Assistant a, bool again = false)
    {
        lock (gate)
        {
            if (found.TryGetValue(a, out var known) && known.Command.All(File.Exists)) return known;
            found.Remove(a);
            if (!again && Environment.TickCount64 < missingUntil.GetValueOrDefault(a)) return null;
            var paths = Paths();
            var now = (Instead is { } i ? [i] : a.Candidates(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), paths))
                .Where(File.Exists).Select(f => Command(f, paths) is { } c ? new Found(c, Path.GetDirectoryName(f)!) : null).FirstOrDefault(c => c is not null);
            if (now is null) missingUntil[a] = Environment.TickCount64 + 60_000;
            else found[a] = now;
            return now;
        }
    }

    /// <summary>PATH as Cueline got it, and as it is now for the PC and the user (installed since).</summary>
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

    /// <summary>`folder`: where it runs, when not the ask folder.</summary>
    public static ChildProcess Start(Found what, IReadOnlyList<string> args, string input = "", string? folder = null)
    {
        MakeFolder();
        return new ChildProcess([.. what.Command, .. args], Assistants.Environment(ChildProcess.OwnEnvironment(), what.Folder), folder ?? Folder, input);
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
    public static string? Version(Found what, int seconds = 10)
    {
        try
        {
            using var child = Start(what, ["--version"]);
            using var limit = new System.Threading.Timer(_ => child.Kill(), null, seconds * 1000, Timeout.Infinite);
            return ClaudeLaunch.VersionNumber(child.Output.ReadToEnd());
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Settings, Check connection: a tiny question with the Faster model that is never saved (except by
    /// Antigravity, which keeps every chat).</summary>
    public static AssistantAsk Test(Assistant a) => new(a, "Reply with the single word OK", ClaudeLaunch.Faster, ChatPlan.Plain, AskPrompt.Rules);

    /// <summary>The longest command line Windows takes, less some room for the program's own path.</summary>
    const int LongestLine = 32_000;

    /// <summary>One whole question: every event, on the calling thread, until the assistant is done, fails, is killed or
    /// reaches its time limit. `started` gets the running child, to kill it.</summary>
    public static void Run(AssistantAsk ask, Action<ChildProcess> started, Action<ClaudeEvent> events)
    {
        var a = ask.Assistant;
        var seconds = ask.Timeout ?? a.TimeoutSeconds();
        var ended = false;
        string? file = null;
        void Fail(string message) { if (!ended) events(new ClaudeEvent.Failed(message)); ended = true; }
        try
        {
            if (Find(a) is not { } what) { Fail(AskFailure.NotInstalled(a)); return; }
            if (ask.Screen is { } shot && a == Assistant.Codex)
            {
                MakeFolder();
                file = ScreenFile.Write(shot, Folder);
            }
            var args = a.Arguments(ask.Plan, ask.Model, ask.Rules, ask.User, seconds, ask.Screen is not null, file);
            if (CommandLine.Join(args).Length > LongestLine) { Fail(AskFailure.TooMuch(a)); return; }
            using var child = Start(what, args, a.Input(ask.Rules, ask.User, ask.Screen), ask.Plan.Folder);
            started(child);
            var late = false;
            using var limit = new System.Threading.Timer(_ => { late = true; child.Kill(); }, null, seconds * 1000, Timeout.Infinite);
            var stream = AnswerStream.For(a, seconds);
            while (!ended && child.Output.ReadLine() is { } line)
                foreach (var e in stream.Read(line))
                {
                    if (ended) break;
                    if (e is ClaudeEvent.Failed f) { Fail(AskFailure.FromText(f.Message, a)); break; }
                    events(e);
                    ended = e is ClaudeEvent.Done;
                }
            if (ended) { child.WaitForExit(2000); return; }   // it is finishing by itself; the rest is ended by Dispose
            Fail(late ? AskFailure.TimedOut(seconds) : AskFailure.AfterExit(child.Errors(), a));
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            Log.Write($"ask: {a.ShortName()} did not run: " + e.GetType().Name + ": " + e.Message);
            Fail(AskFailure.CouldNotStart(a));
        }
        finally { if (file is not null) ScreenFile.Delete(file); }
    }
}

/// <summary>The assistant for Ask: one question at a time, its events on the UI thread. The words sent and the answer are
/// never written to the log.</summary>
sealed class AssistantRunner(SynchronizationContext ui) : IAskRunner
{
    readonly object gate = new();
    ChildProcess? child;
    int question;

    public void Ask(AssistantAsk ask, Action<ClaudeEvent> events)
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
            AssistantCli.Run(ask, c =>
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
