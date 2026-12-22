using System.IO.Compression;
using System.Text;
using Cueline.Core;
using static Cueline.Checks.Checks;

namespace Cueline.Checks;

/// <summary>The .docx reader, on small Word files built here in memory.</summary>
static class DocxChecks
{
    const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    static string Run(string text) => $"<w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r>";
    static string Para(params string[] runs) => "<w:p>" + string.Concat(runs) + "</w:p>";

    /// <summary>A minimal .docx: the package files Word needs and a body made of `body`.</summary>
    static byte[] Docx(string body, string ns = W, string partName = "word/document.xml", bool withRels = true)
    {
        var xml = $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                  $"<w:document xmlns:w=\"{ns}\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\">" +
                  $"<w:body>{body}<w:sectPr/></w:body></w:document>";
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string content)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                w.Write(content);
            }
            Add("[Content_Types].xml", "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
            if (withRels)
                Add("_rels/.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    $"<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"/{partName}\"/>" +
                    "</Relationships>");
            Add(partName, xml);
        }
        return ms.ToArray();
    }

    /// <summary>A Word file with one paragraph.</summary>
    public static byte[] Simple(string text) => Docx(Para(Run(text)));

    /// <summary>A small Word file whose document unpacks to about `mb` megabytes (a zip bomb).</summary>
    public static byte[] Bomb(int mb, string? text = null)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        using (var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open(), new UTF8Encoding(false)))
        {
            w.Write($"<w:document xmlns:w=\"{W}\"><w:body>");
            var para = Para(Run(text ?? new string('a', 1000)));
            for (var n = 0L; n < mb * 1_000_000L; n += para.Length) w.Write(para);
            w.Write("</w:body></w:document>");
        }
        return ms.ToArray();
    }

    static string Read(byte[] docx) => DocxReader.Read(new MemoryStream(docx));

    public static void Run()
    {
        Check("word files are read as text, one paragraph per line", () =>
        {
            var body = Para(Run("# Intro")) + Para(Run("Hello there, "), Run("caf\u00E9.")) + Para(Run("Second line.")) +
                       Para() + Para(Run("Third {say: three}."));
            var r = ScriptFile.Read(TempFile("talk.docx", Docx(body)));
            Equal("talk.docx", r.Name);
            Equal(new[] { "# Intro", "Hello there, caf\u00E9.", "Second line.", "", "Third {say: three}." }, r.Text.Split('\n'));
            Expect(!r.Text.Contains('\r') && !r.Text.Contains('\u2028') && !r.Text.Contains('\u2029'));
        });

        Check("docx tabs, line breaks and page breaks", () =>
        {
            var body = Para("<w:r><w:t>a</w:t><w:tab/><w:t>b</w:t><w:br/><w:t>c</w:t></w:r>") +
                       Para("<w:r><w:t>d</w:t><w:br w:type=\"page\"/></w:r>") + Para(Run("e")) +
                       Para("<w:r><w:t>f</w:t><w:cr/><w:t>g</w:t><w:noBreakHyphen/><w:t>h</w:t><w:softHyphen/><w:t>i</w:t></w:r>");
            Equal("a\tb\nc\nd\n\ne\nf\ng-hi", Read(Docx(body)));
        });

        Check("docx leaves out deleted text, field codes and duplicate fallbacks", () =>
        {
            var body = Para(Run("kept "), "<w:del w:id=\"1\"><w:r><w:delText>gone </w:delText></w:r></w:del>",
                            "<w:ins w:id=\"2\"><w:r><w:t>added</w:t></w:r></w:ins>") +
                       Para("<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText> PAGE </w:instrText></w:r>" +
                            "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r><w:r><w:t>7</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>") +
                       Para("<mc:AlternateContent><mc:Choice Requires=\"wps\"><w:r><w:t>box</w:t></w:r></mc:Choice>" +
                            "<mc:Fallback><w:r><w:t>box</w:t></w:r></mc:Fallback></mc:AlternateContent>");
            Equal("kept added\n7\nbox", Read(Docx(body)));
        });

        Check("text moved with tracked changes is read once, where it was moved to", () =>
        {
            // The shape Word itself writes for a moved paragraph: the paragraph mark is marked as moved too.
            var body = "<w:p><w:pPr><w:rPr><w:moveFrom w:id=\"0\"/></w:rPr></w:pPr><w:moveFromRangeStart w:id=\"1\" w:name=\"m\"/>" +
                       $"<w:moveFrom w:id=\"2\">{Run("Alpha.")}</w:moveFrom></w:p><w:moveFromRangeEnd w:id=\"1\"/>" +
                       Para(Run("Bravo.")) +
                       "<w:p><w:pPr><w:rPr><w:moveTo w:id=\"4\"/></w:rPr></w:pPr><w:moveToRangeStart w:id=\"5\" w:name=\"m\"/>" +
                       $"<w:moveTo w:id=\"6\">{Run("Alpha.")}</w:moveTo></w:p><w:moveToRangeEnd w:id=\"5\"/>" + Para(Run("Charlie."));
            Equal("Bravo.\nAlpha.\nCharlie.", Read(Docx(body)));
            Equal("one three\ntwo ", Read(Docx(Para(Run("one "), $"<w:moveFrom w:id=\"1\">{Run("two ")}</w:moveFrom>", Run("three")) +
                                               Para($"<w:moveTo w:id=\"2\">{Run("two ")}</w:moveTo>"))), "part of a line");
        });

        Check("docx tables give one line per cell paragraph", () =>
        {
            var body = Para(Run("Before")) +
                       "<w:tbl><w:tr><w:tc>" + Para(Run("one")) + "</w:tc><w:tc>" + Para(Run("two")) + "</w:tc></w:tr></w:tbl>" +
                       Para(Run("After"));
            Equal("Before\none\ntwo\nAfter", Read(Docx(body)));
        });

        Check("docx in strict Open XML, or with its body under another name, is read too", () =>
        {
            Equal("strict", Read(Docx(Para(Run("strict")), ns: "http://purl.oclc.org/ooxml/wordprocessingml/main")));
            Equal("moved", Read(Docx(Para(Run("moved")), partName: "word/document2.xml")));
            Equal("no rels", Read(Docx(Para(Run("no rels")), withRels: false)));
        });

        Check("docx text keeps markdown and special characters as typed", () =>
        {
            Equal("> note & <tag> \"q\" {pause: 1}", Read(Docx(Para(Run("&gt; note &amp; &lt;tag&gt; &quot;q&quot; {pause: 1}")))));
        });

        Check("a docx that is not a Word file is refused", () =>
        {
            Expect(Fails(() => Read([1, 2, 3])), "not a zip");
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true)) zip.CreateEntry("hello.txt");
            Expect(Fails(() => Read(ms.ToArray())), "a zip without a document");
            Expect(Fails(() => Read(Docx("<w:p><w:r><w:t>broken"))), "broken XML");
            var dtd = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY a \"aaaa\">]><x>&a;</x>");
            using var ms2 = new MemoryStream();
            using (var zip = new ZipArchive(ms2, ZipArchiveMode.Create, leaveOpen: true))
                using (var s = zip.CreateEntry("word/document.xml").Open()) s.Write(dtd);
            Expect(Fails(() => Read(ms2.ToArray())), "a DTD is never processed");
        });
    }

    static bool Fails(Action a)
    {
        try { a(); return false; }
        catch (InvalidDataException) { return true; }
    }
}
