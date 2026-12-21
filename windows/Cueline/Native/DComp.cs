using System.Runtime.InteropServices;

namespace Cueline.Native;

/// <summary>
/// The few DirectComposition calls that put WebView2's visual on the strip window (visual hosting, as in the
/// WebView2 sample's DCompTargetImpl). Only the vtable slots up to the ones used are declared, in dcomp.h order.
/// </summary>
static class DComp
{
    [DllImport("dcomp.dll", PreserveSig = false)]
    static extern void DCompositionCreateDevice2(IntPtr renderingDevice, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object device);

    /// <summary>A device, a target on `hwnd` and a root visual set on it. Keep all three alive with the window.</summary>
    public static (IDCompositionDevice Device, IDCompositionTarget Target, IDCompositionVisual Root) Attach(IntPtr hwnd)
    {
        var iid = typeof(IDCompositionDevice).GUID;
        DCompositionCreateDevice2(IntPtr.Zero, ref iid, out var o);
        var device = (IDCompositionDevice)o;
        device.CreateTargetForHwnd(hwnd, true, out var target);
        device.CreateVisual(out var root);
        target.SetRoot(root);
        device.Commit();
        return (device, target, root);
    }
}

[ComImport, Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDCompositionDevice
{
    void Commit();
    void WaitForCommitCompletion();
    void GetFrameStatistics(IntPtr statistics);
    void CreateTargetForHwnd(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IDCompositionTarget target);
    void CreateVisual(out IDCompositionVisual visual);
}

[ComImport, Guid("eacdd04c-117e-4e17-88f4-d1b12b0e3d89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDCompositionTarget
{
    void SetRoot(IDCompositionVisual visual);
}

/// <summary>Passed to WebView2 as its RootVisualTarget; no methods are called on it here.</summary>
[ComImport, Guid("4d93059d-097b-4651-9a60-f0f25116e2f3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDCompositionVisual
{
}
