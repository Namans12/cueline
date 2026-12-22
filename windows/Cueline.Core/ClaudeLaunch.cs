using System.Text;
using System.Text.RegularExpressions;

namespace Cueline.Core;

/// <summary>Why asking Claude Code failed, in the words the strip shows (AskFailure in ClaudeLaunch.swift).</summary>
public static partial class AskFailure
{
    public const string NotInstalled = "Claude Code is not installed";
    /// <summary>The Mac says "Open Terminal", its app's name.</summary>
    public const string NotSignedIn = "Claude Code is not signed in. Open a terminal, run claude and type /login.";
    public const string LimitReached = "Your Claude plan's limit is reached";
    public const string Stopped = "Claude Code stopped without an answer";
    public const string NoAnswer = "Claude Code gave no answer";
    public const string CouldNotStart = "Could not start Claude Code";
    public static string TimedOut(int seconds) => $"No answer in {seconds} s";

    static readonly string[] SignIn = ["login", "logged in", "log in", "authenticate", "authentication", "oauth", "not signed in", "unauthorized"];

    /// <summary>"401" as a word of its own, not inside a longer run of letters or digits such as a chat id.</summary>
    [GeneratedRegex("(?<![a-z0-9])401(?![a-z0-9])")]
    private static partial Regex Word401();

    static string? Known(string text)
    {
        var lower = text.ToLowerInvariant();
        if (SignIn.Any(lower.Contains) || Word401().IsMatch(lower)) return NotSignedIn;
        return lower.Contains("limit") ? LimitReached : null;
    }

    /// <summary>The message for a failed result's text.</summary>
    public static string FromText(string text) => Known(text) ?? (text.Trim() is { Length: > 0 } t ? t : Stopped);

    /// <summary>The message when Claude Code exited before any answer or error result: a sign-in or limit message on
    /// stderr, else stderr's last line that is not empty (cut to 120 characters), else a plain sentence.</summary>
    public static string AfterExit(string stderr)
    {
        if (Known(stderr) is { } known) return known;
        var last = stderr.Split('\n', '\r').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? Stopped;
        return last.Length > 120 ? last[..120] : last;
    }
}

/// <summary>The fixed parts of starting `claude -p` (ClaudeLaunch.swift): arguments, environment and where to look for
/// it. Always the user's own login, never an API key.</summary>
public static partial class ClaudeLaunch
{
    /// <summary>Seconds to wait for an answer before failing with "No answer in 30 s".</summary>
    public const int TimeoutSeconds = 30;
    public const string Faster = "haiku", Smarter = "sonnet";

    /// <summary>A plain Ask: nothing saved, no tools, no user settings or MCP servers, no thinking.</summary>
    public static IReadOnlyList<string> Arguments(string model, string rules) =>
    [
        "-p", "--output-format", "stream-json", "--include-partial-messages", "--verbose", "--no-session-persistence",
        "--tools", "", "--setting-sources", "", "--strict-mcp-config", "--settings", """{"alwaysThinkingEnabled":false}""",
        "--model", model == Smarter ? Smarter : Faster, "--append-system-prompt", rules,
    ];

    static readonly string[] Dropped = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX"];

    /// <summary>The app's environment without anything that would switch Claude Code away from the user's login. Names
    /// are the same in any case, as Windows has them.</summary>
    public static Dictionary<string, string> Environment(IEnumerable<KeyValuePair<string, string>> env)
    {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in env) all[k] = v;
        foreach (var k in Dropped) all.Remove(k);
        return all;
    }

    /// <summary>Where to look, in order: Claude Code's own install folder, npm's, then every full path in `paths` (PATH
    /// as Cueline got it, and as Windows has it now, in case it was installed since Cueline started).</summary>
    public static IReadOnlyList<string> Candidates(string home, string appData, IEnumerable<string?> paths)
    {
        var folders = paths.SelectMany(p => (p ?? "").Split(';')).Select(f => f.Trim().Trim('"')).Where(Path.IsPathFullyQualified);
        return [Path.Combine(home, @".local\bin\claude.exe"),
            .. new[] { Path.Combine(appData, "npm") }.Concat(folders).Distinct(StringComparer.OrdinalIgnoreCase)
                .SelectMany(f => new[] { Path.Combine(f, "claude.exe"), Path.Combine(f, "claude.cmd") })];
    }

    [GeneratedRegex("\"%~?dp0%?\\\\([^\"%]+\\.(?:exe|js|cjs|mjs))\"\\s+%\\*", RegexOptions.IgnoreCase)]
    private static partial Regex Shim();

    /// <summary>The program an npm launcher (`claude.cmd` in `folder`) starts: claude.exe, or a script for node. Run
    /// directly, so the prompt rules never go through cmd.exe, which would read the quotes and % in them.</summary>
    public static string? ShimTarget(string cmd, string folder) =>
        Shim().Match(cmd) is { Success: true } m ? Path.Combine(folder, m.Groups[1].Value) : null;

    /// <summary>The first word of `claude --version` that starts with a digit: "2.1.292 (Claude Code)" gives "2.1.292".</summary>
    public static string? VersionNumber(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(w => char.IsAsciiDigit(w[0]));
}

/// <summary>A Windows command line from separate arguments, quoted as CommandLineToArgvW and the C runtime read it.</summary>
public static class CommandLine
{
    public static string Join(IEnumerable<string> args) => string.Join(" ", args.Select(Quote));

    static string Quote(string a)
    {
        if (a.Length > 0 && !a.Any(c => char.IsWhiteSpace(c) || c == '"')) return a;
        var b = new StringBuilder("\"");
        var slashes = 0;
        foreach (var c in a)
        {
            if (c == '\\') { slashes++; continue; }
            // Backslashes are only special before a quote: they are doubled there, and the quote gets one more.
            b.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return b.Append('\\', slashes * 2).Append('"').ToString();
    }
}
