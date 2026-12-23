using System.Globalization;

namespace Cueline.Core;

/// <summary>The running transcript the strip's follower reads. Port of Transcript.swift.</summary>
public static class Transcript
{
    public const int Limit = 200;

    /// <summary>Final text plus the current partial text, trimmed to its last `limit` characters.</summary>
    public static string Running(string final, string partial, int limit = Limit)
    {
        var a = final.Trim();
        var b = partial.Trim();
        var joined = a.Length == 0 ? b : b.Length == 0 ? a : a + " " + b;
        return Tail(joined, limit);
    }

    /// <summary>The last `limit` characters, starting at a whole word when the cut falls inside one (unless that
    /// would leave nothing, as with one very long word). Characters are counted as the reader sees them (Swift's
    /// Characters), so an emoji or an accented letter is never split.</summary>
    public static string Tail(string text, int limit = Limit)
    {
        var starts = StringInfo.ParseCombiningCharacters(text);
        if (starts.Length <= limit) return text;
        var cut = starts[starts.Length - limit];
        var kept = text[cut..];
        if (!char.IsWhiteSpace(text[starts[starts.Length - limit - 1]]))
        {
            var space = IndexOfWhiteSpace(kept);
            if (space >= 0) kept = kept[space..];
        }
        var trimmed = kept.TrimStart();
        return trimmed.Length == 0 ? text[cut..] : trimmed;
    }

    static int IndexOfWhiteSpace(string s)
    {
        for (var i = 0; i < s.Length; i++) if (char.IsWhiteSpace(s[i])) return i;
        return -1;
    }
}

/// <summary>
/// Final text plus the latest partial result, as the recogniser revises it. A final result often covers only the
/// front of what the last partial result covered: the partial words after it stay until the next partial result
/// replaces them, so the transcript never loses its last words (which could step the follower back).
/// Port of RunningTranscript in Transcript.swift (Swift calls partial results "volatile").
/// </summary>
/// <param name="limit">The most characters Text keeps (the strip's follower reads only the last 200; Ask keeps all).</param>
public sealed class RunningTranscript(int limit = Transcript.Limit)
{
    /// <summary>Part of a partial result: its text (with any leading space) and when its audio starts, in seconds.</summary>
    public readonly record struct Piece(string Text, double? Start);

    string finalText = "";
    IReadOnlyList<Piece> pieces = [];
    double partialEnd;

    public string Text => Transcript.Running(finalText, string.Concat(pieces.Select(p => p.Text)), limit);

    /// <summary>A partial result replaces the previous one. `end`: where its audio ends.</summary>
    public void Partial(IReadOnlyList<Piece> pieces, double end)
    {
        this.pieces = pieces;
        partialEnd = end;
    }

    /// <summary>A final result is added. Partial words starting at or after its end stay; when the partial result
    /// ends at or before it, all of it goes. Without word times, a longer partial result stays whole until replaced.</summary>
    public void Final(string text, double end)
    {
        finalText = Transcript.Running(finalText, text, Math.Max(1000, limit));
        if (partialEnd <= end) { pieces = []; return; }
        if (pieces.All(p => p.Start is not null))
            pieces = pieces.Where(p => p.Start!.Value >= end - 1e-6).ToList();
    }

    public void Clear()
    {
        finalText = "";
        pieces = [];
        partialEnd = 0;
    }
}
