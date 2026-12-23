using System.Text;
using System.Text.RegularExpressions;

namespace Cueline.Core;

/// <summary>Why asking an assistant failed, in the words the strip shows (AskFailure in ClaudeLaunch.swift).</summary>
public static partial class AskFailure
{
    public static string NotInstalled(Assistant a = Assistant.Claude) => a.ShortName() + " is not installed";
    /// <summary>The Mac says "Open Terminal", its app's name.</summary>
    public static string NotSignedIn(Assistant a = Assistant.Claude) => a switch
    {
        Assistant.Codex => "Codex is not signed in. Open a terminal and run codex login.",
        Assistant.Antigravity => "Antigravity is not signed in. Open a terminal, run agy and sign in.",
        _ => "Claude Code is not signed in. Open a terminal, run claude and type /login.",
    };
    public static string LimitReached(Assistant a = Assistant.Claude) => a switch
    {
        Assistant.Codex => "Your ChatGPT plan's limit is reached",
        Assistant.Antigravity => "Your Antigravity limit is reached",
        _ => "Your Claude plan's limit is reached",
    };
    public static string Stopped(Assistant a = Assistant.Claude) => a.ShortName() + " stopped without an answer";
    public static string NoAnswer(Assistant a = Assistant.Claude) => a.ShortName() + " gave no answer";
    public static string CouldNotStart(Assistant a = Assistant.Claude) => "Could not start " + a.ShortName();
    /// <summary>Windows only: a command line holds 32,767 characters, and Antigravity takes its prompt there.</summary>
    public static string TooMuch(Assistant a) => $"That is too much text for {a.ShortName()} at once";
    public static string TimedOut(int seconds) => $"No answer in {seconds} s";

    static readonly string[] SignIn = ["login", "logged in", "log in", "authenticate", "authentication", "oauth", "not signed in", "unauthorized"];

    /// <summary>"401" as a word of its own, not inside a longer run of letters or digits such as a chat id.</summary>
    [GeneratedRegex("(?<![a-z0-9])401(?![a-z0-9])")]
    private static partial Regex Word401();

    static string? Known(string text, Assistant a)
    {
        var lower = text.ToLowerInvariant();
        if (SignIn.Any(lower.Contains) || Word401().IsMatch(lower)) return NotSignedIn(a);
        return lower.Contains("limit") ? LimitReached(a) : null;
    }

    /// <summary>The message for a failed result's text.</summary>
    public static string FromText(string text, Assistant a = Assistant.Claude) => Known(text, a) ?? (text.Trim() is { Length: > 0 } t ? t : Stopped(a));

    /// <summary>The message when the assistant exited before any answer or error result: a sign-in or limit message on
    /// stderr, else stderr's last line that is not empty (cut to 120 characters), else a plain sentence.</summary>
    public static string AfterExit(string stderr, Assistant a = Assistant.Claude)
    {
        if (Known(stderr, a) is { } known) return known;
        var last = stderr.Split('\n', '\r').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? Stopped(a);
        return last.Length > 120 ? last[..120] : last;
    }
}

/// <summary>The names of the two models, and reading an npm launcher and a version (ClaudeLaunch.swift).</summary>
public static partial class ClaudeLaunch
{
    public const string Faster = "haiku", Smarter = "sonnet";

    [GeneratedRegex("\"%~?dp0%?\\\\([^\"%]+\\.(?:exe|js|cjs|mjs))\"\\s+%\\*", RegexOptions.IgnoreCase)]
    private static partial Regex Shim();

    /// <summary>The program an npm launcher (such as `claude.cmd` in `folder`) starts: an exe, or a script for node. Run
    /// directly, so the prompt rules never go through cmd.exe, which would read the quotes and % in them.</summary>
    public static string? ShimTarget(string cmd, string folder) =>
        Shim().Match(cmd) is { Success: true } m ? Path.Combine(folder, m.Groups[1].Value) : null;

    /// <summary>The first word of `claude --version` that starts with a digit: "2.1.292 (Claude Code)" gives
    /// "2.1.292", "codex-cli 0.166.0" gives "0.166.0".</summary>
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
