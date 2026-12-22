using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Cueline.Core;

/// <summary>
/// The text of a Word .docx file, one paragraph per line, read straight from its main XML part so nothing needs
/// installing. Throws InvalidDataException for anything that is not a readable Word file.
/// </summary>
public static class DocxReader
{
    // Transitional (what Word writes) and Strict Open XML.
    static readonly string[] WordNamespaces =
    [
        "http://schemas.openxmlformats.org/wordprocessingml/2006/main",
        "http://purl.oclc.org/ooxml/wordprocessingml/main",
    ];
    const string MarkupCompatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    const string RelationshipsNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>The most a part may unpack to. Word writes up to about 60 bytes of XML a character; a small file that
    /// unpacks to more (a zip bomb) is refused with ScriptFile.TooBigMessage.</summary>
    const long MaxPartBytes = 100_000_000;

    public static string Read(Stream stream)
    {
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var part = MainPart(zip) ?? throw new InvalidDataException("no Word document in the file");
            using var xml = new LimitedStream(part.Open(), MaxPartBytes);
            return Text(xml);
        }
        catch (Exception e) when (e is XmlException or IOException)
        {
            throw new InvalidDataException("not a readable Word file", e);
        }
    }

    /// <summary>The main document part: word/document.xml, or wherever the package's relationships point.</summary>
    static ZipArchiveEntry? MainPart(ZipArchive zip)
    {
        if (zip.GetEntry("word/document.xml") is { } usual) return usual;
        if (zip.GetEntry("_rels/.rels") is not { } rels) return null;
        using var s = new LimitedStream(rels.Open(), MaxPartBytes);
        using var r = XmlReader.Create(s, Settings);
        while (r.Read())
        {
            if (r.NodeType != XmlNodeType.Element || r.LocalName != "Relationship" || r.NamespaceURI != RelationshipsNs) continue;
            if (r.GetAttribute("Type")?.EndsWith("/officeDocument", StringComparison.Ordinal) == true && r.GetAttribute("Target") is { } target)
                return zip.GetEntry(target.TrimStart('/'));
        }
        return null;
    }

    // No DTDs, so a crafted file cannot expand entities or reach out for anything.
    static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    /// <summary>Walks the body: w:t is text, w:tab a tab, w:br and w:cr new lines (a page break too, as the Mac's
    /// reader gives a form feed that becomes a new line), and each paragraph ends its line. Deleted text (w:delText),
    /// text moved away with tracked changes (w:moveFrom; it is also where it was moved to), field codes
    /// (w:instrText) and the fallback copy of alternate content are not part of what is read aloud. A paragraph whose
    /// mark was deleted or moved away does not end its line, as when the changes are accepted.</summary>
    static string Text(Stream xml)
    {
        var sb = new StringBuilder();
        var paragraphs = 0;
        var markGone = new Stack<bool>();   // one for each open paragraph (a text box holds paragraphs in a paragraph)
        var inMark = false;                 // in w:pPr, where w:del and w:moveFrom are about the paragraph's mark
        using var r = XmlReader.Create(xml, Settings);
        r.Read();
        while (!r.EOF)
        {
            var element = r.NodeType == XmlNodeType.Element;
            if (element && r.LocalName == "Fallback" && r.NamespaceURI == MarkupCompatibility)
            {
                r.Skip();
                continue;
            }
            var word = WordNamespaces.Contains(r.NamespaceURI);
            if (word && element && r.LocalName == "moveFrom" && !r.IsEmptyElement)
            {
                r.Skip();
                continue;
            }
            if (sb.Length > ScriptFile.MaxTextChars) throw new ScriptFileException(ScriptFile.TooBigMessage);
            if (word && r.LocalName == "pPr" && !r.IsEmptyElement) inMark = element;
            else if (word && element && inMark && r.LocalName is "moveFrom" or "del" && markGone.Count > 0)
            {
                markGone.Pop();
                markGone.Push(true);
            }
            else if (word && element && r.LocalName == "p" && !r.IsEmptyElement) markGone.Push(false);
            if (word && element && r.LocalName == "t" && !r.IsEmptyElement)
            {
                sb.Append(r.ReadElementContentAsString());   // leaves the reader on the next node
                continue;
            }
            if (word && (r.NodeType == XmlNodeType.EndElement || r.IsEmptyElement) && r.LocalName == "p")
            {
                var gone = r.NodeType == XmlNodeType.EndElement && markGone.TryPop(out var g) && g;
                if (!gone) sb.Append('\n');
                paragraphs++;
            }
            else if (word && element)
            {
                switch (r.LocalName)
                {
                    case "tab": sb.Append('\t'); break;
                    case "br" or "cr": sb.Append('\n'); break;
                    case "noBreakHyphen": sb.Append('-'); break;
                }
            }
            r.Read();
        }
        // Every paragraph ends with a new line; the script's last line does not need one.
        if (paragraphs > 0 && sb.Length > 0 && sb[^1] == '\n') sb.Length--;
        return sb.ToString();
    }
}
