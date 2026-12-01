namespace Cueline;

/// <summary>RTF to plain text with a hidden RichTextBox (ScriptFile.Read's rtfToText hook). Never shown.</summary>
static class RtfText
{
    public static string ToText(string path)
    {
        using var box = new RichTextBox();
        box.LoadFile(path, RichTextBoxStreamType.RichText);
        return box.Text;
    }
}
