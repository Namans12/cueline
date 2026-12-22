using System.Text;
using Cueline.Core;

namespace Cueline;

/// <summary>RTF to plain text with a hidden RichTextBox (ScriptFile.Read's rtfToText hook). Never shown. Objects,
/// pictures and fields that include or link another file are taken out first (RtfSanitizer), so loading a script
/// can never open another file or a network path.</summary>
static class RtfText
{
    /// <summary>Without pictures, 1 million characters of RTF is well under this; the box is slow with more.</summary>
    const int MaxCleanChars = 20_000_000;

    public static string ToText(byte[] file)
    {
        var rtf = RtfSanitizer.Strip(Encoding.Latin1.GetString(file));
        if (rtf.Length > MaxCleanChars) throw new ScriptFileException(ScriptFile.TooBigMessage);
        using var data = new MemoryStream(Encoding.Latin1.GetBytes(rtf));
        using var box = new RichTextBox();
        box.LoadFile(data, RichTextBoxStreamType.RichText);
        return box.Text;
    }
}
