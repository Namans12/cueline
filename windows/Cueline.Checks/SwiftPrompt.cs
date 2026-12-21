using System.Globalization;
using System.Text;

namespace Cueline.Checks;

/// <summary>
/// Rebuilds the text ScriptPrompt.build() returns on the Mac from mac/Sources/PresenterCore/ScriptPrompt.swift, so
/// the Windows prompt is compared with the Mac's real source. It understands only what that file uses: `static let`
/// string literals (single-line and multi-line), escapes, `\(name)` interpolation of those constants, and one array
/// of literals joined with a literal separator.
/// </summary>
static class SwiftPrompt
{
    public static string Build(string swift)
    {
        var constants = new Dictionary<string, string>();
        var at = 0;
        while ((at = swift.IndexOf("static let ", at, StringComparison.Ordinal)) >= 0)
        {
            at += "static let ".Length;
            var eq = swift.IndexOf('=', at);
            var name = swift[at..eq].Trim();
            var pos = SkipSpace(swift, eq + 1);
            if (swift[pos] != '"') continue;
            constants[name] = Literal(swift, ref pos, constants);
            at = pos;
        }

        var build = swift.IndexOf("func build()", StringComparison.Ordinal);
        if (build < 0) throw new FormatException("no build() in ScriptPrompt.swift");
        var p = swift.IndexOf('[', build) + 1;
        var parts = new List<string>();
        while (true)
        {
            p = SkipSpace(swift, p);
            if (swift[p] == ']') break;
            parts.Add(Literal(swift, ref p, constants));
            p = SkipSpace(swift, p);
            if (swift[p] == ',') p++;
        }
        const string joined = "].joined(separator:";
        if (string.CompareOrdinal(swift, p, joined, 0, joined.Length) != 0) throw new FormatException("build() no longer joins an array");
        p = SkipSpace(swift, p + joined.Length);
        var separator = Literal(swift, ref p, constants);
        return string.Join(separator, parts);
    }

    static int SkipSpace(string s, int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i;
    }

    /// <summary>Reads the string literal starting at `pos` and leaves `pos` just after it.</summary>
    static string Literal(string s, ref int pos, Dictionary<string, string> constants)
    {
        if (string.CompareOrdinal(s, pos, "\"\"\"", 0, 3) == 0) return Multiline(s, ref pos, constants);
        if (s[pos] != '"') throw new FormatException($"expected a string literal at {pos}");
        var end = pos + 1;
        while (s[end] != '"') end += s[end] == '\\' ? 2 : 1;
        var raw = s[(pos + 1)..end];
        pos = end + 1;
        return Unescape(raw, constants);
    }

    /// <summary>Swift's rules: the text starts on the line after the opening quotes and ends before the line of the
    /// closing quotes, whose indentation is removed from every line.</summary>
    static string Multiline(string s, ref int pos, Dictionary<string, string> constants)
    {
        var start = s.IndexOf('\n', pos) + 1;
        var close = s.IndexOf("\"\"\"", start, StringComparison.Ordinal);
        var lineStart = s.LastIndexOf('\n', close - 1) + 1;
        var indent = s[lineStart..close];
        if (indent.Trim().Length != 0) throw new FormatException("closing quotes must be on their own line");
        var body = start >= lineStart ? "" : s[start..(lineStart - 1)];
        var lines = body.Split('\n').Select(l =>
        {
            if (l.Trim().Length == 0) return "";
            if (!l.StartsWith(indent, StringComparison.Ordinal)) throw new FormatException("a line is less indented than the closing quotes");
            return l[indent.Length..];
        });
        pos = close + 3;
        return Unescape(string.Join("\n", lines), constants);
    }

    static string Unescape(string raw, Dictionary<string, string> constants)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] != '\\') { sb.Append(raw[i]); continue; }
            var c = raw[++i];
            switch (c)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case '0': sb.Append('\0'); break;
                case '\\': case '"': case '\'': sb.Append(c); break;
                case '(':
                    var close = raw.IndexOf(')', i);
                    var name = raw[(i + 1)..close];
                    sb.Append(constants.TryGetValue(name, out var v) ? v : throw new FormatException($"unknown interpolation {name}"));
                    i = close;
                    break;
                case 'u':
                    var end = raw.IndexOf('}', i);
                    sb.Append(char.ConvertFromUtf32(int.Parse(raw[(i + 2)..end], NumberStyles.HexNumber)));
                    i = end;
                    break;
                default: throw new FormatException($"unknown escape \\{c}");
            }
        }
        return sb.ToString();
    }
}
