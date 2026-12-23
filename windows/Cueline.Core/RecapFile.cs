using System.Globalization;
using System.Text;

namespace Cueline.Core;

public sealed record RecapSections(IReadOnlyList<string> Summary, IReadOnlyList<string> Actions);

/// <summary>The Markdown file a recap can be written to, only when the presenter picked a folder (RecapFile.swift): its name
/// and its text. RecapWriter writes it.</summary>
public static class RecapFile
{
    public const int TitleLimit = 50;

    /// <summary>"Cueline recap 2026-12-18 14.05 Launch plan.md". A name that is taken gets " 2", " 3" and so on.</summary>
    public static string Name(DateTime at, string title, Func<string, bool> taken)
    {
        var safe = SafeTitle(title);
        var name = "Cueline recap " + at.ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture) + (safe.Length == 0 ? "" : " " + safe);
        if (!taken(name + ".md")) return name + ".md";
        var n = 2;
        while (taken($"{name} {n}.md")) n++;
        return $"{name} {n}.md";
    }

    /// <summary>Without what a file name cannot hold, in one line, with no dots or spaces at its ends.</summary>
    static string SafeTitle(string title)
    {
        var clean = new string([.. title.Select(c => char.IsControl(c) || "/\\:*?\"<>|".Contains(c) ? ' ' : c)]);
        var words = string.Join(' ', clean.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return Cut.Head(words.TrimStart('.', ' '), TitleLimit).Trim('.', ' ');
    }

    /// <summary>The lines under "Summary" and "Action items" (any case; a colon, # or ** is tolerated). Null when either
    /// heading is missing.</summary>
    public static RecapSections? Split(string text)
    {
        List<string>? summary = null, actions = null, current = null;
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.Trim();
            var heading = line.TrimStart('#').Replace("**", "").Trim();
            if (heading.EndsWith(':')) heading = heading[..^1];
            if (heading.Equals(RecapPrompt.SummaryHeading, StringComparison.OrdinalIgnoreCase)) current = summary ??= [];
            else if (heading.Equals(RecapPrompt.ActionHeading, StringComparison.OrdinalIgnoreCase)) current = actions ??= [];
            else if (line.Length > 0) current?.Add(line);
        }
        return summary is null || actions is null ? null : new(summary, actions);
    }

    /// <summary>The title, the date, the two sections, then the call's questions and answers. Never the words heard, but for a
    /// spoken question's own line. A recap that does not split is kept whole.</summary>
    public static string Markdown(string title, DateTime at, string recap, CallLog log)
    {
        var o = new StringBuilder("# Call recap" + (title.Trim().Length == 0 ? "" : ": " + OneLine(title.Trim())) + "\n\n");
        o.Append(at.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)).Append("\n\n");
        if (Split(recap) is { } s)
        {
            o.Append("## Summary\n\n" + (s.Summary.Count == 0 ? "None." : string.Join('\n', s.Summary.Select(l => l.StartsWith("- ") ? l : "- " + l))) + "\n\n");
            o.Append("## Action items\n\n" + (s.Actions.Count == 0 ? RecapPrompt.NoActions : string.Join('\n', s.Actions)) + "\n\n");
        }
        else o.Append("## Recap\n\n" + recap.Trim() + "\n\n");
        if (log.IsEmpty) return o.ToString();
        o.Append("## Questions and answers\n");
        if (log.Dropped > 0) o.Append($"\nThe first {log.Dropped} Asks of the call are left out, because the call was too long.\n");
        foreach (var (e, i) in log.Entries.Select((e, i) => (e, i))) o.Append($"\n### {log.Dropped + i + 1}. {OneLine(e.Question)}\n\n{e.Answer}\n");
        return o.ToString();
    }

    static string OneLine(string text) => string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
}
