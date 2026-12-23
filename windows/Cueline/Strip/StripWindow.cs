using Cueline.Native;

namespace Cueline.Strip;

/// <summary>
/// The strip's window (StripPanel.swift): borderless, never activated (WS_EX_NOACTIVATE, MA_NOACTIVATE), never in
/// the taskbar or Alt-Tab (WS_EX_TOOLWINDOW), above everything (WS_EX_TOPMOST, kept there by TopmostKeeper), and
/// without a redirection bitmap, so the page's see-through corners show the screen behind (the WebView2 visual is
/// composed by DirectComposition with its alpha). The page never gets real mouse input: this window takes every
/// mouse event (StripInput decides click, drag or resize).
/// </summary>
sealed class StripWindow : Form
{
    /// <summary>The monitor's DPI changed under the window (moved to another monitor, or display settings).</summary>
    public event Action? ScaleChanged;
    /// <summary>The client area's size changed (in physical pixels).</summary>
    public event Action? SizeChangedPx;

    /// <summary>The strip stopped being the active window (it only ever is one while the follow-up field is open).</summary>
    public event Action? Deactivated;

    public StripWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        Text = "Cueline";
        AllowDrop = true;
        MinimumSize = new Size(1, 1);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style = Win32.WS_POPUP;
            cp.ExStyle = Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST | Win32.WS_EX_NOREDIRECTIONBITMAP;
            return cp;
        }
    }

    /// <summary>DPI / 96 of the monitor the window is on.</summary>
    public double DpiScale => IsHandleCreated ? Win32.GetDpiForWindow(Handle) / 96.0 : 1;

    /// <summary>Shows the strip without activating it and puts it at the top of the topmost band.</summary>
    public void ShowStrip()
    {
        Win32.ShowWindow(Handle, Win32.SW_SHOWNOACTIVATE);
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    public void HideStrip() => Win32.ShowWindow(Handle, Win32.SW_HIDE);

    public bool IsShown => IsHandleCreated && Win32.IsWindowVisible(Handle);

    /// <summary>Moves and sizes the window in physical screen pixels, never activating it or changing its z-order.</summary>
    /// The frame is kept as given even when it lands on a monitor with another DPI (WM_DPICHANGED is not applied).
    public void SetFrame(Rectangle r)
    {
        placing = true;
        try { Win32.SetWindowPos(Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER); }
        finally { placing = false; }
    }

    bool placing;
    const int WM_GETDPISCALEDSIZE = 0x02E4, WM_ACTIVATE = 0x0006, WM_CLOSE = 0x0010;

    /// <summary>Moves the window without changing its size, activation or z-order.</summary>
    public void MoveTo(Point p) =>
        Win32.SetWindowPos(Handle, IntPtr.Zero, p.X, p.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER);

    /// <summary>The extended styles as Windows reports them.</summary>
    public long ExStyle => Win32.GetWindowLongPtr(Handle, Win32.GWL_EXSTYLE).ToInt64();

    /// <summary>A file is dragged over the strip (true) or has left it (false).</summary>
    public event Action<bool>? DropStarted;
    /// <summary>A file was dropped: its path (the first one), or null when the drop had no file path.</summary>
    public event Action<string?>? FileDropped;

    static bool HasFile(DragEventArgs e) => e.Data?.GetDataPresent(DataFormats.FileDrop) ?? false;

    protected override void OnDragEnter(DragEventArgs e)
    {
        e.Effect = HasFile(e) ? DragDropEffects.Copy : DragDropEffects.None;
        if (HasFile(e)) DropStarted?.Invoke(true);
    }

    protected override void OnDragOver(DragEventArgs e) => e.Effect = HasFile(e) ? DragDropEffects.Copy : DragDropEffects.None;

    protected override void OnDragLeave(EventArgs e) => DropStarted?.Invoke(false);

    protected override void OnDragDrop(DragEventArgs e)
    {
        var files = e.Data?.GetData(DataFormats.FileDrop) as string[];
        FileDropped?.Invoke(files is { Length: > 0 } ? files[0] : null);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        SizeChangedPx?.Invoke();
    }

    // Nothing is painted: the window has no redirection bitmap, and the page draws the whole strip.
    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Win32.WM_MOUSEACTIVATE:
                m.Result = Win32.MA_NOACTIVATE;
                return;
            case WM_ACTIVATE when (m.WParam.ToInt64() & 0xFFFF) == 0:
                base.WndProc(ref m);
                Deactivated?.Invoke();
                return;
            case WM_CLOSE when Win32.GetForegroundWindow() == Handle:
                return;   // Alt+F4 while typing: the strip is never closed by a key
            case WM_GETDPISCALEDSIZE:
                // Not handled here, so Windows scales the size linearly with the DPI (WinForms would keep the old
                // size, since AutoScaleMode is None): the strip keeps its size in DIPs on every monitor.
                m.Result = IntPtr.Zero;
                return;
            case Win32.WM_DPICHANGED:
                // Dragged to a monitor with another DPI: take the size Windows suggests (the same size in DIPs). A frame
                // set by SetFrame stays as given. Either way the page re-rasterises at the new scale.
                var r = System.Runtime.InteropServices.Marshal.PtrToStructure<Win32.RECT>(m.LParam);
                if (!placing)
                    Win32.SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top,
                    Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER);
                ScaleChanged?.Invoke();
                m.Result = IntPtr.Zero;
                return;
        }
        base.WndProc(ref m);
    }
}
