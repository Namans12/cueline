namespace Cueline.Windows;

/// <summary>
/// An invisible topmost owner for Open and the alerts, so they open above the strip (a window owned by a topmost
/// window is kept above it) and centred on the monitor the mouse is on. It is never in the taskbar or Alt-Tab.
/// </summary>
sealed class TopOwner : Form
{
    public TopOwner()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Opacity = 0;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Bounds = new Rectangle(area.X + area.Width / 2, area.Y + area.Height / 3, 1, 1);
        Show();
        Activate();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.Win32.WS_EX_TOOLWINDOW;
            return cp;
        }
    }
}
