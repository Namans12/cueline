using System.Text;

namespace Cueline.Core;

/// <summary>
/// Takes out of an RTF document everything that could make the reader open something else: OLE objects, embedded
/// or linked ({\object ...} and any {\*\objdata ...}), pictures ({\pict ...}) and fields that pull in or link to
/// another file (INCLUDEPICTURE, INCLUDETEXT, LINK, IMPORT, DDE, DDEAUTO). A field keeps its result text
/// ({\fldrslt ...}), an object keeps its result ({\result ...}) without pictures, and everything else is left as
/// it is. Works on the file's bytes read as Latin-1 (one char per byte), so \bin data and 8-bit text pass through.
/// Groups nested more than MaxDepth deep (real documents have under 20) are refused with InvalidDataException: each
/// level is a call here and in the reader after it, so a crafted file could otherwise overflow the stack.
/// </summary>
public static class RtfSanitizer
{
    static readonly string[] Dropped = ["pict", "objdata"];
    static readonly string[] Fetching = ["INCLUDEPICTURE", "INCLUDETEXT", "LINK", "IMPORT", "DDE", "DDEAUTO"];

    public const int MaxDepth = 100;

    public static string Strip(string rtf)
    {
        if (TooDeep(rtf)) throw new InvalidDataException("RTF groups nested too deep");
        var sb = new StringBuilder(rtf.Length);
        Copy(rtf, 0, rtf.Length, sb);
        return sb.ToString();
    }

    static bool TooDeep(string s)
    {
        var depth = 0;
        for (var i = 0; i < s.Length;)
        {
            if (s[i] == '\\') { i = ControlEnd(s, i, s.Length, out _, out _); continue; }
            if (s[i] == '{' && ++depth > MaxDepth) return true;
            if (s[i] == '}' && depth > 0) depth--;
            i++;
        }
        return false;
    }

    /// <summary>Copies s[from..to) with every group in it cleaned.</summary>
    static void Copy(string s, int from, int to, StringBuilder sb)
    {
        var i = from;
        while (i < to)
        {
            if (s[i] == '{')
            {
                var (end, closed) = GroupEnd(s, i, to);
                Group(s, i, end, closed, sb);
                i = closed ? end + 1 : to;
            }
            else if (s[i] == '\\')
            {
                var n = ControlEnd(s, i, to, out _, out _);
                sb.Append(s, i, n - i);
                i = n;
            }
            else sb.Append(s[i++]);
        }
    }

    /// <summary>The group starting at s[start] ('{') and ending at s[end] ('}', when closed).</summary>
    static void Group(string s, int start, int end, bool closed, StringBuilder sb)
    {
        var (word, body) = Head(s, start, end);
        if (Dropped.Contains(word)) return;
        if (word == "object")
        {
            if (Child(s, body, end, "result") is { } r) Inner(s, r, sb);
            return;
        }
        if (word == "field" && Child(s, body, end, "fldinst") is { } inst &&
            Fetching.Contains(FirstWord(PlainText(s, inst.Body, inst.End))))
        {
            if (Child(s, body, end, "fldrslt") is { } rslt) Inner(s, rslt, sb);
            return;
        }
        sb.Append('{');
        Copy(s, start + 1, end, sb);
        if (closed) sb.Append('}');
    }

    /// <summary>A child group's content after its first control word, cleaned, as a group of its own.</summary>
    static void Inner(string s, (int Body, int End) g, StringBuilder sb)
    {
        sb.Append('{');
        Copy(s, g.Body, g.End, sb);
        sb.Append('}');
    }

    /// <summary>The group's first control word (after an optional \*) and where the rest of it starts.</summary>
    static (string Word, int Body) Head(string s, int start, int end)
    {
        var k = SkipNewlines(s, start + 1, end);
        if (k + 1 < end && s[k] == '\\' && s[k + 1] == '*') k = SkipNewlines(s, k + 2, end);
        if (k < end && s[k] == '\\')
        {
            var n = ControlEnd(s, k, end, out var word, out _);
            if (word.Length > 0) return (word, n);
        }
        return ("", start + 1);
    }

    static int SkipNewlines(string s, int k, int end)
    {
        while (k < end && s[k] is '\r' or '\n') k++;
        return k;
    }

    /// <summary>The first direct child group of s[from..end) whose first control word is `word`.</summary>
    static (int Body, int End)? Child(string s, int from, int end, string word)
    {
        var i = from;
        while (i < end)
        {
            if (s[i] == '{')
            {
                var (e, closed) = GroupEnd(s, i, end);
                var (w, body) = Head(s, i, e);
                if (w == word) return (body, e);
                i = closed ? e + 1 : end;
            }
            else if (s[i] == '\\') i = ControlEnd(s, i, end, out _, out _);
            else i++;
        }
        return null;
    }

    /// <summary>The '}' that closes the group opening at s[start], or `to` and false when it never closes.</summary>
    static (int End, bool Closed) GroupEnd(string s, int start, int to)
    {
        var depth = 0;
        var i = start;
        while (i < to)
        {
            switch (s[i])
            {
                case '\\':
                    i = ControlEnd(s, i, to, out _, out _);
                    continue;
                case '{':
                    depth++;
                    break;
                case '}':
                    if (--depth == 0) return (i, true);
                    break;
            }
            i++;
        }
        return (to, false);
    }

    /// <summary>The end of the control word or symbol at s[i] ('\'): its parameter, the space that ends it, and for
    /// \binN the N bytes of data after it.</summary>
    static int ControlEnd(string s, int i, int to, out string word, out long? param)
    {
        word = "";
        param = null;
        var j = i + 1;
        if (j >= to) return to;
        if (!char.IsAsciiLetter(s[j])) return Math.Min(s[j] == '\'' ? j + 3 : j + 1, to);
        var w = j;
        while (j < to && j - w < 32 && char.IsAsciiLetter(s[j])) j++;
        word = s[w..j];
        var p = j;
        if (j < to && s[j] == '-') j++;
        var digits = j;
        while (j < to && j - digits < 10 && char.IsAsciiDigit(s[j])) j++;
        if (j > digits) param = long.Parse(s[p..j]);
        else j = p;
        if (j < to && s[j] == ' ') j++;
        if (word == "bin" && param is > 0) j = (int)Math.Min(to, j + param.Value);
        return j;
    }

    /// <summary>The text of s[from..end) without control words or braces (a field's instruction).</summary>
    static string PlainText(string s, int from, int end)
    {
        var sb = new StringBuilder();
        var i = from;
        while (i < end)
        {
            var c = s[i];
            if (c == '\\' && i + 1 < end && s[i + 1] is '\\' or '{' or '}') { sb.Append(s[i + 1]); i += 2; }
            else if (c == '\\') { i = ControlEnd(s, i, end, out var w, out _); if (w.Length > 0) sb.Append(' '); }
            else { if (c is not ('{' or '}')) sb.Append(c); i++; }
        }
        return sb.ToString();
    }

    static string FirstWord(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToUpperInvariant() ?? "";
}
