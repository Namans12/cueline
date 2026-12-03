using System.Text;

namespace Cueline.Core;

/// <summary>A script file could not be used; the message is for the user (the strip's pill).</summary>
public sealed class ScriptFileException(string message) : Exception(message);

/// <summary>A script's file name and its text.</summary>
public sealed record ScriptText(string Name, string Text);

/// <summary>
/// Reads the script files Open and drops accept, as plain text. Port of ScriptFile.swift: text files fall back from
/// UTF-8 to UTF-16 (with a byte order mark) to Latin-1; Word files are read by DocxReader; RTF is converted by the
/// app (a hidden RichTextBox, which Core cannot use) through the hook passed to Read.
/// </summary>
public static class ScriptFile
{
    /// <summary>What Open and drops accept (the page's dropCheck in mac/web/strip.js lists the same).</summary>
    public static IReadOnlyList<string> Allowed { get; } = ["md", "markdown", "txt", "docx", "doc", "rtf", "srt", "vtt", "json"];

    /// <summary>Word for word the page's TYPES_MESSAGE.</summary>
    public const string TypesMessage = "Cueline opens .md, .txt, .docx, .doc, .rtf, .srt, .vtt and .json scripts.";
    public const string UnreadableMessage = "That file could not be read. Try saving it as .docx or .txt.";
    public const string NotTextMessage = "That file could not be read as text.";
    public const string OpenFailedMessage = "That file could not be opened.";
    /// <summary>Windows has no built-in reader for old binary Word files (the Mac has one in AppKit).</summary>
    public const string DocMessage = "Cueline can't open old Word .doc files. Open it in Word, save it as .docx, then open that.";
    /// <summary>The pill's message when a drop gives no readable file (StripController.dropUnreadable on the Mac).</summary>
    public const string DropUnreadableMessage = "Could not read the dropped file. Use Open Script in the menu.";

    /// <summary>Like the page's dropCheck: null when the name can be loaded, else the message to show.</summary>
    public static string? Refusal(string fileName) => Allowed.Contains(Extension(fileName)) ? null : TypesMessage;

    /// <summary>The script in the file at `path`. Throws ScriptFileException with a message for the user.</summary>
    /// <param name="rtfToText">Converts an RTF file (given its path) to plain text; the app passes a RichTextBox
    /// based converter. Without it, RTF files cannot be read.</param>
    public static ScriptText Read(string path, Func<string, string>? rtfToText = null)
    {
        var name = Path.GetFileName(path);
        var ext = Extension(name);
        if (!Allowed.Contains(ext)) throw new ScriptFileException(TypesMessage);
        switch (ext)
        {
            case "doc":
                throw new ScriptFileException(DocMessage);
            case "docx":
                return new ScriptText(name, Document(() => DocxReader.Read(path)));
            case "rtf":
                if (rtfToText is null) throw new ScriptFileException(UnreadableMessage);
                return new ScriptText(name, Document(() => rtfToText(path)));
        }
        byte[] data;
        try { data = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ScriptFileException(OpenFailedMessage); }
        return new ScriptText(name, DecodeText(data));
    }

    /// <summary>UTF-8 if the bytes are valid UTF-8, else UTF-16 when they start with its byte order mark, else
    /// Latin-1 (which reads any bytes). A leading byte order mark is dropped.</summary>
    public static string DecodeText(byte[] data)
    {
        string? text = null;
        try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(data); }
        catch (DecoderFallbackException) { }
        var littleEndian = data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE;
        var bigEndian = data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF;
        if (text is null && (littleEndian || bigEndian))
        {
            try { text = new UnicodeEncoding(bigEndian, false, throwOnInvalidBytes: true).GetString(data, 2, data.Length - 2); }
            catch (DecoderFallbackException) { }
        }
        text ??= Encoding.Latin1.GetString(data);
        return text.StartsWith('\uFEFF') ? text[1..] : text;
    }

    /// <summary>A converted document's text with one paragraph per line: line and paragraph separators, form feeds
    /// and carriage returns become newlines, and object placeholders (pictures) are dropped.</summary>
    public static string NormalizeDocument(string s) => s
        .Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u2028', '\n').Replace('\u2029', '\n').Replace('\f', '\n')
        .Replace("\uFFFC", "");

    static string Document(Func<string> read)
    {
        try { return NormalizeDocument(read()); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw new ScriptFileException(UnreadableMessage); }
    }

    /// <summary>The extension as the page's ext() finds it: after the last dot of the last path part, lowercase.</summary>
    static string Extension(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot < 0 || name.IndexOf('/', dot) >= 0 || dot == name.Length - 1 ? "" : name[(dot + 1)..].ToLowerInvariant();
    }
}
