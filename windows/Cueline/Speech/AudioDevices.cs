using System.Runtime.InteropServices;
using Cueline.Core;
using Microsoft.Win32;

namespace Cueline.Speech;

/// <summary>
/// The default microphone as Windows sees it (Core Audio): its name, and a watch on it so the voice mode can listen
/// again when a headset is plugged in or removed. Also reads the microphone privacy switches.
/// </summary>
static class AudioDevices
{
    const int Render = 0, Capture = 1, Console = 0;   // eRender, eCapture, eConsole: the "Default device" the wave mapper records from

    /// <summary>The default microphone's name, or null when there is none.</summary>
    public static string? DefaultMicrophoneName()
    {
        try
        {
            var e = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            try
            {
                if (e.GetDefaultAudioEndpoint(Capture, Console, out var device) != 0 || device is null) return null;
                if (device.OpenPropertyStore(0, out var store) != 0) return null;
                var key = FriendlyName;
                if (store.GetValue(ref key, out var v) != 0) return null;
                try { return v.Type == 31 ? Marshal.PtrToStringUni(v.Pointer) : null; }   // VT_LPWSTR
                finally { PropVariantClear(ref v); }
            }
            finally { Marshal.ReleaseComObject(e); }
        }
        catch (COMException) { return null; }
    }

    /// <summary>Windows Settings, Privacy &amp; security, Microphone.</summary>
    public static MicrophoneAccess Access()
    {
        const string store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
        static string? Read(RegistryKey root, string path)
        {
            try { using var k = root.OpenSubKey(path); return k?.GetValue("Value") as string; }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
        }
        return MicrophoneProblem.Access(Read(Registry.LocalMachine, store), Read(Registry.CurrentUser, store),
            Read(Registry.CurrentUser, store + @"\NonPackaged"));
    }

    /// <summary>The default output device's audio client, for plain loopback; null when there is no device.</summary>
    public static object? ActivateDefaultOutput(Guid iid)
    {
        var e = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        try
        {
            if (e.GetDefaultAudioEndpoint(Render, Console, out var device) != 0 || device is null) return null;
            return device.Activate(ref iid, 23, IntPtr.Zero, out var client) == 0 ? client : null;   // CLSCTX_ALL
        }
        finally { Marshal.ReleaseComObject(e); }
    }

    /// <summary>Calls `changed` (on a Core Audio thread) when the default microphone (or, with `output`, the default
    /// output device) changes or goes. Dispose to stop.</summary>
    public static IDisposable Watch(Action changed, bool output = false) => new Watcher(changed, output ? Render : Capture);

    sealed class Watcher : IDisposable
    {
        readonly IMMDeviceEnumerator enumerator;
        readonly Client client;

        public Watcher(Action changed, int flow)
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            string? id = null;
            if (enumerator.GetDefaultAudioEndpoint(flow, Console, out var device) == 0 && device is not null) device.GetId(out id);
            client = new Client(changed, flow) { Current = id };
            Marshal.ThrowExceptionForHR(enumerator.RegisterEndpointNotificationCallback(client));
        }

        public void Dispose()
        {
            enumerator.UnregisterEndpointNotificationCallback(client);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComVisible(true)]
    sealed class Client(Action changed, int watched) : IMMNotificationClient
    {
        /// <summary>The default device's id: only its own changes matter (for the microphone, speakers coming and going do
        /// not).</summary>
        public volatile string? Current;

        public void OnDeviceStateChanged(string id, int state) { if (id == Current) changed(); }
        public void OnDeviceAdded(string id) { }
        public void OnDeviceRemoved(string id) { if (id == Current) changed(); }
        public void OnDefaultDeviceChanged(int flow, int role, string? id)
        {
            if (flow != watched || role != Console || id == Current) return;
            Current = id;
            changed();
        }
        public void OnPropertyValueChanged(string id, PropertyKey key) { }
    }

    static readonly PropertyKey FriendlyName = new() { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey { public Guid Format; public int Id; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort Type, R1, R2, R3; public IntPtr Pointer, Pointer2; }

    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMNotificationClient
    {
        void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
        void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? id);
        void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
    }
}
