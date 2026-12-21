using System.Text;
using Cueline.Core;

namespace Cueline;

/// <summary>RTF to plain text with a hidden RichTextBox (ScriptFile.Read's rtfToText hook). Never shown. Objects,
/// pictures and fields that include or link another file are taken out first (RtfSanitizer), so loading a script
/// can never open another file or a network path.</summary>
static class RtfText
{
    public static string ToText(string path)
    {
        var rtf = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        using var data = new MemoryStream(Encoding.Latin1.GetBytes(RtfSanitizer.Strip(rtf)));
        using var box = new RichTextBox();
        box.LoadFile(data, RichTextBoxStreamType.RichText);
        return box.Text;
    }
}
