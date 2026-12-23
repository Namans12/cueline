using System.Diagnostics;
using Cueline.Core;

namespace Cueline.Ask;

/// <summary>`Cueline.exe --ask-check "question" [file] [--model sonnet] [--assistant claude|codex|antigravity] [--save]
/// [--twice] [--second "question"] [--chat id] [--in-place]
/// [--recap] [--picture file]`: asks the user's own assistant one question, or two as one
/// call, as Ask would (`--recap`: then a recap of them; `--picture`: as a screen Ask with that
/// picture, never the real screen), and prints the plan, the chat, the answer and the times. Exits 0 when all were answered.</summary>
static class AskCheck
{
    public static int Run(string question, string[] args, string? outFile)
    {
        string? Value(string flag) => Array.IndexOf(args, flag) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        var name = Value("--assistant");
        var lines = new List<string>();
        int Report(bool ok) { SelfCheck.Report(lines, outFile); return ok ? 0 : 1; }
        if ((name is null ? Assistant.Claude : Assistants.Parse(name)) is not { } a)
        {
            lines.Add("FAIL --assistant is claude, codex or antigravity");
            return Report(false);
        }
        lines.Add($"Cueline ask check (the question goes through your own {a.ShortName()})");
        if (AssistantCli.Find(a) is not { } what)
        {
            lines.Add("FAIL " + AskFailure.NotInstalled(a));
            return Report(false);
        }
        lines.Add($"ok   {a.ShortName()}: " + string.Join(" ", what.Command));
        lines.Add("ok   version: " + (AssistantCli.Version(what) ?? "not given"));

        var settings = new PresenterSettings
        {
            AskAssistant = a, AskSaveChats = args.Contains("--save"), AskChatInPlace = args.Contains("--in-place"),
            AskModel = Value("--model") == ClaudeLaunch.Smarter ? ClaudeLaunch.Smarter : ClaudeLaunch.Faster,
        };
        if (Value("--chat") is { } chat) settings.AskChats[a] = new(chat, "", DateTimeOffset.Now, a == Assistant.Claude ? ChatFiles.Folder(chat) : null);
        var chats = new AskChats(() => settings, Directory.Exists);
        var memory = new AskMemory();
        var log = new CallLog();
        ScreenShot? shot = null;
        if (Value("--picture") is { } picture)
        {
            using var image = new Bitmap(picture);
            shot = ScreenCapture.Encode(image);
            lines.Add($"     picture: {shot?.Width} x {shot?.Height}, {shot?.Jpeg.Length} bytes");
        }
        var all = true;
        string[] questions = args.Contains("--twice") || args.Contains("--second") ? [question, Value("--second") ?? question] : [question];
        foreach (var q in questions) all &= One(q, settings, chats, memory, log, shot, lines);
        if (all && args.Contains("--recap")) all = Recap(settings, chats, log, lines);
        if (chats.Current is { } kept) lines.Add("     open later: " + kept.OpenLater(AssistantCli.Folder));
        return Report(all);
    }

    static bool One(string question, PresenterSettings settings, AskChats chats, AskMemory memory, CallLog log, ScreenShot? shot, List<string> lines)
    {
        var plan = shot is null ? chats.Begin() : chats.BeginForScreen();
        string? excerpt = null;
        var about = plan.ContinueId is { } id ? (plan.Fork ? "copy of " : "continue ") + id : "new chat";
        if (plan.ExcerptOf is { } picked)
        {
            (var there, excerpt) = ChatFiles.Excerpt(picked);
            about = $"copy of {picked} as text ({(excerpt is not null ? excerpt.Length + " characters" : there ? "no conversation" : "chat not found")})";
        }
        lines.Add($"     plan: {about}, {(plan.Save ? "saved" : "not saved")}{(plan.Name is { } n ? $", named \"{n}\"" : "")}{(plan.Folder is { } f ? ", in " + f : "")}");
        var clock = Stopwatch.StartNew();
        double? first = null;
        var answer = new AskAnswer();
        var ask = answer.Begin();
        AskOutcome last = default;
        ChildProcess? child = null;
        var prompt = AskPrompt.User("Them: " + question, ScriptContext.None, plan.IncludeEarlier ? memory.Exchanges : [], excerpt, screen: shot is not null);
        AssistantCli.Run(new(chats.Assistant, prompt, settings.AskModel, plan, AskPrompt.RulesFor(AskMode.General, "", shot is not null), Screen: shot), c => child = c, e =>
        {
            if (e is ClaudeEvent.Text) first ??= clock.Elapsed.TotalSeconds;
            if (e is ClaudeEvent.Session s && shot is null) { chats.Reported(s.Id); lines.Add("     chat: " + s.Id); }
            if (answer.Take(e, ask, chats.Assistant) is not { Kind: not AskOutcomeKind.Ignore } o) return;
            last = o;
            if (answer.StoppedToolCall) child?.Kill();
        });
        memory.Record(question, last);
        log.Record(question, "Them: " + question, last, DateTime.Now);
        if (shot is null) chats.Finished(last);
        var ok = last.Kind == AskOutcomeKind.Done;
        lines.Add($"{(ok ? "ok  " : "FAIL")} {(settings.AskModel == ClaudeLaunch.Smarter ? "Smarter" : "Faster")}: {last.Text}{(answer.StoppedToolCall ? " (tool call stopped)" : "")}");
        lines.Add($"     first word {(first is { } t ? $"{t:0.0} s" : "never")}, all of it {clock.Elapsed.TotalSeconds:0.0} s");
        return ok;
    }

    static bool Recap(PresenterSettings settings, AskChats chats, CallLog log, List<string> lines)
    {
        var plan = RecapPrompt.Plan(chats.Begin());
        var clock = Stopwatch.StartNew();
        var answer = new AskAnswer();
        var ask = answer.Begin();
        AskOutcome last = default;
        AssistantCli.Run(new(chats.Assistant, RecapPrompt.User(log, "Kettle launch"), settings.AskModel, plan, RecapPrompt.RulesFor(settings.AskMode, ""), RecapPrompt.TimeoutSeconds),
            _ => { }, e => { if (answer.Take(e, ask, chats.Assistant) is { Kind: not AskOutcomeKind.Ignore } o) last = o; });
        var ok = last.Kind == AskOutcomeKind.Done && RecapFile.Split(last.Text) is not null;
        lines.Add($"{(ok ? "ok  " : "FAIL")} recap ({(plan.ContinueId is null ? "a chat of its own, not saved" : "in the call's chat")}), {clock.Elapsed.TotalSeconds:0.0} s:\n{last.Text}");
        return ok;
    }

    /// <summary>`--chat-list-check [file]`: how many chats each assistant lists for Settings. Counts, never titles.</summary>
    public static int Chats(string? outFile)
    {
        var lines = new List<string> { "Cueline chat list check (reads only)" };
        foreach (var a in Assistants.All)
        {
            var clock = Stopwatch.StartNew();
            var list = ChatFiles.Recent(a);
            var sorted = list.Zip(list.Skip(1)).All(p => p.First.Updated >= p.Second.Updated);
            lines.Add($"{a.Name()}: {list.Count} chats, {list.Count(c => c.Folder is not null)} with a folder, {list.Count(c => c.Title == "Untitled chat")} untitled, "
                + $"newest first {sorted}, {clock.ElapsedMilliseconds} ms");
        }
        SelfCheck.Report(lines, outFile);
        return 0;
    }
}
