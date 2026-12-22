using System.Diagnostics;
using Cueline.Core;

namespace Cueline.Ask;

/// <summary>`Cueline.exe --ask-check "question" [--model sonnet] [file]`: asks the user's own Claude Code one question,
/// as Ask would, and prints where it is, its version, the answer and the times. Exits 0 when it answered.</summary>
static class AskCheck
{
    public static int Run(string question, string model, string? outFile)
    {
        var lines = new List<string> { "Cueline ask check (the question goes to Claude through your own Claude Code)" };
        if (ClaudeCode.Find() is not { } command)
        {
            lines.Add("FAIL " + AskFailure.NotInstalled);
            SelfCheck.Report(lines, outFile);
            return 1;
        }
        lines.Add("ok   Claude Code: " + string.Join(" ", command));
        lines.Add("ok   version: " + (ClaudeCode.Version(command) ?? "not given"));
        var clock = Stopwatch.StartNew();
        double? first = null;
        var answer = new AskAnswer();
        var id = answer.Begin();
        AskOutcome last = default;
        ClaudeCode.Run(AskPrompt.User("Them: " + question, ScriptContext.None), model, AskPrompt.Rules, _ => { }, e =>
        {
            if (e is ClaudeEvent.Text) first ??= clock.Elapsed.TotalSeconds;
            if (answer.Take(e, id) is { Kind: not AskOutcomeKind.Ignore } o) last = o;
        }, ClaudeLaunch.TimeoutSeconds);
        var ok = last.Kind == AskOutcomeKind.Done;
        lines.Add($"{(ok ? "ok  " : "FAIL")} {(model == ClaudeLaunch.Smarter ? "Smarter" : "Faster")} ({model}): {last.Text}");
        lines.Add($"     first word {(first is { } f ? $"{f:0.0} s" : "never")}, all of it {clock.Elapsed.TotalSeconds:0.0} s");
        SelfCheck.Report(lines, outFile);
        return ok ? 0 : 1;
    }
}
