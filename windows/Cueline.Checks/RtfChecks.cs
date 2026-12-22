using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>RTF scripts: nothing in them can make the reader open another file or a network path.</summary>
static class RtfChecks
{
    public static void Run()
    {
        Check("an INCLUDEPICTURE, INCLUDETEXT or LINK field is replaced by its result text", () =>
        {
            var rtf = """{\rtf1 Before {\field{\*\fldinst { INCLUDEPICTURE "\\\\127.0.0.1\\cueline-test\\x.png" \\d }}{\fldrslt {picture result}}} after.\par}""";
            Equal("""{\rtf1 Before {{picture result}} after.\par}""", RtfSanitizer.Strip(rtf));
            var text = """{\rtf1 {\field{\*\fldinst {\rtlch includetext} { "\\\\host\\share\\a.doc" }}{\fldrslt kept}}}""";
            Equal("""{\rtf1 {kept}}""", RtfSanitizer.Strip(text), "lower case, and the keyword in a group of its own");
            var link = """{\rtf1 {\field{\*\fldinst LINK Excel.Sheet.8 "\\\\host\\b.xls" "" \\a}{\fldrslt {\b 42}}}}""";
            Equal("""{\rtf1 {{\b 42}}}""", RtfSanitizer.Strip(link), "the result keeps its formatting");
        });

        Check("other fields, such as a hyperlink or a page number, are left as they are", () =>
        {
            var rtf = """{\rtf1 {\field{\*\fldinst { HYPERLINK "https://example.com" }}{\fldrslt {site}}} {\field{\*\fldinst PAGE}{\fldrslt 1}}}""";
            Equal(rtf, RtfSanitizer.Strip(rtf));
        });

        Check("objects, embedded or linked, keep only their result, without pictures", () =>
        {
            var rtf = """{\rtf1 A {\object\objautlink\objw200{\*\objclass Package}{\*\objdata 0105000001000000}{\result {object result}{\pict\pngblip 89504e47}}} B}""";
            Equal("""{\rtf1 A {{object result}} B}""", RtfSanitizer.Strip(rtf));
            Equal("""{\rtf1 A  B}""", RtfSanitizer.Strip("""{\rtf1 A {\object\objemb{\*\objdata 01}} B}"""), "no result: nothing");
            Equal("""{\rtf1 x}""", RtfSanitizer.Strip("""{\rtf1 {\*\objdata 0105}x}"""));
        });

        Check("pictures are dropped, also binary ones with braces in their data", () =>
        {
            Equal("""{\rtf1 a{\*\shppict}b}""", RtfSanitizer.Strip("""{\rtf1 a{\*\shppict{\pict\pngblip 89504e47}}b}"""));
            Equal("""{\rtf1 ab}""", RtfSanitizer.Strip("{\\rtf1 a{\\pict\\bin4 }}{{}b}"), "\\bin4 skips 4 bytes, braces or not");
        });

        Check("text, escapes and 8-bit characters pass through unchanged", () =>
        {
            var rtf = "{\\rtf1\\ansi {\\b Bold} \\{braces\\} \\\\back \\'e9t\u00e9 {\\*\\generator Word;}\\par\r\n}";
            Equal(rtf, RtfSanitizer.Strip(rtf));
        });

        Check("RTF nested far deeper than any real document is refused, not a crash", () =>
        {
            var deep = "{\\rtf1 " + string.Concat(Enumerable.Repeat("{\\b ", 200_000)) + "x" + new string('}', 200_001);
            var refused = false;
            try { RtfSanitizer.Strip(deep); } catch (InvalidDataException) { refused = true; }
            Expect(refused);
            var fine = "{\\rtf1 " + string.Concat(Enumerable.Repeat("{\\b ", 60)) + "x" + new string('}', 61);
            Equal(fine, RtfSanitizer.Strip(fine), "60 levels are read");
        });

        Check("broken RTF does not throw and still loses its objects", () =>
        {
            Equal("{\\rtf1 a ", RtfSanitizer.Strip("{\\rtf1 a {\\object{\\*\\objdata 01"));
            Equal("{\\rtf1 a}}}", RtfSanitizer.Strip("{\\rtf1 a}}}"));
            Equal("\\", RtfSanitizer.Strip("\\"));
            Equal("", RtfSanitizer.Strip(""));
        });
    }
}
