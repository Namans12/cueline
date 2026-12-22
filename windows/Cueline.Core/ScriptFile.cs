using System.Text;

namespace Cueline.Core;

/// <summary>A script file could not be used; the message is for the user (the strip's pill).</summary>
public sealed class ScriptFileException(string message) : Exception(message);

/// <summary>A script's file name and its text.</summary>
public sealed record ScriptText(string Name, string Text);

/// <summary>
/// Reads the script files Open and drops accept, as plain text. Port of ScriptFile.swift: text files fall back from
/// UTF-8 to UTF-16 (with a byte order mark) to Windows-1252; Word files are read by DocxReader; RTF is converted by
/// the app (a hidden RichTextBox, which Core cannot use) through the hook passed to Read. Files are opened shared,
/// so a script that is open in Word can be read, and every size is limited, so no file can freeze the strip.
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
    // The strip cuts a message at its width, about 60 characters at the usual size: the ones below fit.
    public const string InUseMessage = "That file is locked. Close it in Word, then try again.";
    /// <summary>A Word or RTF file with nothing in it: new, and not saved since something was typed.</summary>
    public const string EmptyMessage = "That file is still empty. Save it in Word, then try again.";
    public const string TooBigMessage = "Too big for a script. The limit is 1 million characters.";


    /// <summary>The longest script, about 18 hours of speech. The page takes about a quarter of a second to load
    /// this much, but 7 seconds for 5 million.</summary>
    public const int MaxTextChars = 1_000_000;
    /// <summary>A text file has at most 4 bytes a character. Word and RTF files may also hold pictures.</summary>
    public const int MaxTextBytes = 4 * MaxTextChars, MaxDocumentBytes = 100_000_000, MaxRtfBytes = 50_000_000;

    /// <summary>Windows has no built-in reader for old binary Word files (the Mac has one in AppKit).</summary>
    public const string DocMessage = "Cueline can't open old Word .doc files. Open it in Word, save it as .docx, then open that.";
    /// <summary>The pill's message when a drop gives no readable file (StripController.dropUnreadable on the Mac).</summary>
    public const string DropUnreadableMessage = "Could not read the dropped file. Use Open Script in the menu.";

    /// <summary>Like the page's dropCheck: null when the name can be loaded, else the message to show.</summary>
    public static string? Refusal(string fileName) => Allowed.Contains(Extension(fileName)) ? null : TypesMessage;

    /// <summary>The script in the file at `path`. Throws ScriptFileException with a message for the user.</summary>
    /// <param name="rtfToText">Converts an RTF file (given its bytes) to plain text; the app passes a RichTextBox
    /// based converter. Without it, RTF files cannot be read.</param>
    public static ScriptText Read(string path, Func<byte[], string>? rtfToText = null)
    {
        var name = Path.GetFileName(path);
        var ext = Extension(name);
        if (!Allowed.Contains(ext)) throw new ScriptFileException(TypesMessage);
        switch (ext)
        {
            case "doc":
                throw new ScriptFileException(DocMessage);
            case "docx":
                return new ScriptText(name, Document(ReadBytes(path, MaxDocumentBytes), data => DocxReader.Read(new MemoryStream(data))));
            case "rtf":
                if (rtfToText is null) throw new ScriptFileException(UnreadableMessage);
                return new ScriptText(name, Document(ReadBytes(path, MaxRtfBytes), rtfToText));
        }
        return new ScriptText(name, Checked(DecodeText(ReadBytes(path, MaxTextBytes))));
    }

    /// <summary>The text, when it is not too long for a script.</summary>
    static string Checked(string text) =>
        text.Length <= MaxTextChars ? text : throw new ScriptFileException(TooBigMessage);

    /// <summary>The whole file, opened so that an app that has it open (Word, an editor) does not stop it being read.</summary>
    static byte[] ReadBytes(string path, int limit)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > limit) throw new ScriptFileException(TooBigMessage);
            using var data = new MemoryStream((int)file.Length);
            new LimitedStream(file, limit).CopyTo(data);   // it may still grow while it is read
            return data.ToArray();
        }
        catch (IOException e) when ((e.HResult & 0xFFFF) is SharingViolation or LockViolation) { throw new ScriptFileException(InUseMessage); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ScriptFileException(OpenFailedMessage); }
    }

    const int SharingViolation = 32, LockViolation = 33;

    /// <summary>UTF-8 if the bytes are valid UTF-8, else UTF-16 when they start with its byte order mark, else
    /// Windows-1252 (what older Windows apps save as "ANSI"; it reads any bytes). A leading byte order mark is dropped.</summary>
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
        text ??= CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(data);
        return text.StartsWith('\uFEFF') ? text[1..] : text;
    }

    /// <summary>A converted document's text with one paragraph per line: line and paragraph separators, form feeds
    /// and carriage returns become newlines, and object placeholders (pictures) are dropped.</summary>
    public static string NormalizeDocument(string s) => s
        .Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u2028', '\n').Replace('\u2029', '\n').Replace('\f', '\n')
        .Replace("\uFFFC", "");

    static string Document(byte[] data, Func<byte[], string> read)
    {
        if (data.Length == 0) throw new ScriptFileException(EmptyMessage);
        try
        {
            var text = Checked(NormalizeDocument(read(data)));
            return string.IsNullOrWhiteSpace(text) ? throw new ScriptFileException(EmptyMessage) : text;
        }
        catch (Exception e) when (e is not (OutOfMemoryException or ScriptFileException)) { throw new ScriptFileException(UnreadableMessage); }
    }

    /// <summary>The extension as the page's ext() finds it: after the last dot of the last path part, lowercase.</summary>
    static string Extension(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot < 0 || name.IndexOf('/', dot) >= 0 || dot == name.Length - 1 ? "" : name[(dot + 1)..].ToLowerInvariant();
    }
}
