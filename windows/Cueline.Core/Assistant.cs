using System.Text.Encodings.Web;
using System.Text.Json;

namespace Cueline.Core;

/// <summary>Which AI command line answers Ask (Assistant.swift). Always the user's own login, never an API key.</summary>
public enum Assistant { Claude, Codex, Antigravity }

/// <summary>What differs between the assistants: names, models, time limits, where to look and how to start each.</summary>
public static class Assistants
{
    public static IReadOnlyList<Assistant> All { get; } = [Assistant.Claude, Assistant.Codex, Assistant.Antigravity];

    /// <summary>The name in the settings file and on the command line, as on the Mac.</summary>
    public static string Name(this Assistant a) => a switch { Assistant.Codex => "codex", Assistant.Antigravity => "antigravity", _ => "claude" };
    public static Assistant? Parse(string? name) => All.Where(a => a.Name() == name).Select(a => (Assistant?)a).FirstOrDefault();

    public static string DisplayName(this Assistant a) => a switch
    {
        Assistant.Codex => "Codex (ChatGPT)", Assistant.Antigravity => "Antigravity (Gemini)", _ => "Claude Code",
    };

    /// <summary>The short name used in sentences.</summary>
    public static string ShortName(this Assistant a) => a switch { Assistant.Codex => "Codex", Assistant.Antigravity => "Antigravity", _ => "Claude Code" };

    /// <summary>The command's file name, without .exe or .cmd.</summary>
    public static string Command(this Assistant a) => a switch { Assistant.Codex => "codex", Assistant.Antigravity => "agy", _ => "claude" };

    /// <summary>Seconds to wait for an answer before failing with "No answer in N s".</summary>
    public static int TimeoutSeconds(this Assistant a) => a switch { Assistant.Codex => 45, Assistant.Antigravity => 60, _ => 30 };

    /// <summary>The model flags for Faster or Smarter; anything unknown means Faster.</summary>
    public static IReadOnlyList<string> ModelArguments(this Assistant a, string askModel)
    {
        var smarter = askModel == ClaudeLaunch.Smarter;
        return a switch
        {
            Assistant.Codex => ["-m", "gpt-6-luna", "-c", $"model_reasoning_effort=\"{(smarter ? "medium" : "low")}\""],
            Assistant.Antigravity => ["--model", smarter ? "gemini-4-hydrogen-medium" : "gemini-4-hydrogen-low"],
            _ => ["--model", smarter ? ClaudeLaunch.Smarter : ClaudeLaunch.Faster],
        };
    }

    /// <summary>Where to look, in order: the user's own install folders, npm's, then every full path in `paths` (PATH as
    /// Cueline got it, and as Windows has it now, in case it was installed since Cueline started).</summary>
    public static IReadOnlyList<string> Candidates(this Assistant a, string home, string appData, string localAppData, IEnumerable<string?> paths)
    {
        var folders = paths.SelectMany(p => (p ?? "").Split(';')).Select(f => f.Trim().Trim('"')).Where(Path.IsPathFullyQualified);
        string[] own = a == Assistant.Antigravity ? [Path.Combine(localAppData, @"agy\bin")] : [];
        return own.Concat([Path.Combine(home, @".local\bin"), Path.Combine(appData, "npm")]).Concat(folders).Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(f => new[] { Path.Combine(f, a.Command() + ".exe"), Path.Combine(f, a.Command() + ".cmd") }).ToList();
    }

    static readonly string[] Dropped =
    [
        "ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX",
        "OPENAI_API_KEY", "OPENAI_BASE_URL", "GEMINI_API_KEY", "GOOGLE_API_KEY", "GOOGLE_GENAI_USE_VERTEXAI",
    ];

    /// <summary>The app's environment without any API key or provider switch, so only the user's own login is used, with
    /// the found command's folder first on PATH. Names are the same in any case, as Windows has them.</summary>
    public static Dictionary<string, string> Environment(IEnumerable<KeyValuePair<string, string>> env, string? folder)
    {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in env) all[k] = v;
        foreach (var k in Dropped) all.Remove(k);
        if (string.IsNullOrEmpty(folder)) return all;
        var rest = all.GetValueOrDefault("PATH", "").Split(';', StringSplitOptions.RemoveEmptyEntries).Where(f => !f.Equals(folder, StringComparison.OrdinalIgnoreCase));
        all["PATH"] = string.Join(';', rest.Prepend(folder));
        return all;
    }

    /// <summary>It can be given a picture of the screen.</summary>
    public static bool AcceptsImage(this Assistant a) => a != Assistant.Antigravity;

    /// <summary>What goes on stdin. Codex and Antigravity have no flag for rules, so the rules lead the prompt;
    /// Antigravity does not read stdin, so its prompt is an argument. Claude Code with
    /// a picture gets one JSON line with the picture and then the text.</summary>
    public static string Input(this Assistant a, string rules, string user, ScreenShot? screen = null) =>
        a switch { Assistant.Claude when screen is not null => ImageLine(user, screen), Assistant.Codex => WithRules(rules, user), Assistant.Antigravity => "", _ => user };

    static string ImageLine(string user, ScreenShot screen) => JsonSerializer.Serialize(new
    {
        type = "user",
        message = new
        {
            role = "user",
            content = new object[]
            {
                new { type = "image", source = new { type = "base64", media_type = "image/jpeg", data = Convert.ToBase64String(screen.Jpeg) } },
                new { type = "text", text = user },
            },
        },
    }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";

    static string WithRules(string rules, string user) => $"Instructions:\n{rules}\n\n{user}";

    /// <summary>Codex answers only, as Claude does with no tools: the user's own config.toml (MCP servers, notify hooks)
    /// and rules are not read (the login still works), and every feature that lets the model run something is off.</summary>
    static readonly string[] CodexLockdown =
    [
        "--ignore-user-config", "--ignore-rules",
        .. new[]
        {
            "shell_tool", "unified_exec", "code_mode_host", "multi_agent", "multi_agent_v2", "sleep_tool", "apps", "browser_use",
            "computer_use", "image_generation", "view_image", "skill_search", "tool_suggest", "plugins", "hooks", "goals",
        }.SelectMany(f => new[] { "--disable", f }),
        "-c", "web_search=\"disabled\"",
    ];

    /// <summary>Antigravity for this run only (`--settings` is never saved): strict tool permission, no reach outside the
    /// workspace, the terminal sandbox on, and every command, file, web page and MCP permission denied. Its own
    /// server-side web search cannot be switched off.</summary>
    const string AntigravitySettings =
        """{"agentMode":"","toolPermission":"strict","allowNonWorkspaceAccess":false,"enableTerminalSandbox":true""" +
        ""","permissions":{"deny":["command(*)","read_file(*)","write_file(*)","read_url(*)","execute_url(*)","download_url(*)","mcp(*)"]}}""";

    /// <summary>The whole argument list, every flag its own argument. `prompt` is used by Antigravity only. `timeout`: the
    /// seconds this run may take, when not the usual (only Antigravity has a flag for it). `screen`: a
    /// picture goes along; `screenFile`: where it is, for Codex.</summary>
    public static IReadOnlyList<string> Arguments(this Assistant a, ChatPlan plan, string askModel, string rules, string prompt, int? timeout = null,
        bool screen = false, string? screenFile = null)
    {
        var model = a.ModelArguments(askModel);
        switch (a)
        {
            case Assistant.Codex:
                string[] keep = plan.Save ? [] : ["--ephemeral"];
                string[] chat = plan.ContinueId is { } c ? [plan.Fork ? "fork" : "resume", c] : [];
                string[] image = screenFile is null ? [] : ["--image=" + screenFile];
                return ["exec", "--json", "--skip-git-repo-check", "-s", "read-only", .. CodexLockdown, .. model, .. keep, .. chat, .. image, "-"];
            case Assistant.Antigravity:
                string[] adds = plan.ContinueId is { } g ? ["--conversation", g] : [];   // it adds to that chat: there is no fork
                return ["-p", WithRules(rules, prompt), "--output-format", "stream-json", .. model, "--print-timeout", $"{timeout ?? a.TimeoutSeconds()}s",
                    "--disable-slash-commands", "--settings", AntigravitySettings, .. adds];
            default:
                List<string> about = plan.Save ? [] : ["--no-session-persistence"];
                if (plan.ContinueId is { } id) about.AddRange(["--resume", id]);
                if (plan.ContinueId is not null && plan.Fork) about.Add("--fork-session");
                if (plan.Name is { } name) about.AddRange(["-n", name]);
                string[] input = screen ? ["--input-format", "stream-json"] : [];
                return ["-p", .. input, "--output-format", "stream-json", "--include-partial-messages", "--verbose", .. about, "--tools", "", "--setting-sources", "",
                    "--strict-mcp-config", "--settings", """{"alwaysThinkingEnabled":false}""", .. model, "--append-system-prompt", rules];
        }
    }
}

/// <summary>One question for an assistant: who answers, the prompt, "haiku" (Faster) or "sonnet" (Smarter), what to do
/// about chats, the rules, and the seconds it may take when not the assistant's usual, and
/// a picture of the screen.</summary>
public sealed record AssistantAsk(Assistant Assistant, string User, string Model, ChatPlan Plan, string Rules, int? Timeout = null,
    ScreenShot? Screen = null);
