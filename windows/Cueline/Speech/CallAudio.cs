using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Cueline.Speech;

/// <summary>
/// The call's audio for Ask (CallAudioTap.swift): everything the PC plays except Cueline's own sound, through Windows'
/// process loopback (Windows 10 2004 and later), whichever device it plays on. Where that is not there, plain loopback
/// of the default output device, which carries Cueline's own sound too. The user still hears the call. Nothing is
/// recorded or kept. Used from one thread.
/// </summary>
sealed class CallAudio : IAudioSource
{
    const int QuietMs = 150;   // with nothing playing Windows sends nothing: silence is given instead

    readonly AutoResetEvent ready = new(false);
    readonly byte[] pending = new byte[WaveIn.Rate * 2 * 2];   // 2 s
    int filled;
    IAudioClient? client;
    IAudioCaptureClient? capture;

    /// <summary>--hear-check --plain: only the fallback, to test it on a PC that has process loopback.</summary>
    internal static bool PlainOnly;

    /// <summary>The fallback listens to one output device, so it must open again when the default changes.</summary>
    public bool FollowsDevice { get; private set; }
    /// <summary>How it hears the call, and how much sound came (for --hear-check).</summary>
    public string Mode { get; private set; } = "off";
    public double SecondsHeard { get; private set; }

    public int Open()
    {
        var r = PlainOnly ? NotFound : Open(ActivateProcessLoopback, "process loopback, without Cueline's own sound");
        if (r == 0) return 0;
        Log.Write($"call audio: process loopback did not open (0x{r:X8}); using the default output device");
        FollowsDevice = true;
        return Open(() => AudioDevices.ActivateDefaultOutput(typeof(IAudioClient).GUID) as IAudioClient, "default output device loopback");
    }

    int Open(Func<IAudioClient?> activate, string mode)
    {
        try
        {
            client = activate();
            if (client is null) return NotFound;
            var format = new WaveFormat
            {
                FormatTag = 1, Channels = 1, SamplesPerSec = WaveIn.Rate, AvgBytesPerSec = WaveIn.Rate * 2, BlockAlign = 2, BitsPerSample = 16,
            };
            Check(client.Initialize(0, Loopback | EventCallback | AutoConvert | GoodQuality, 10_000_000, 0, ref format, IntPtr.Zero));   // 1 s
            Check(client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle()));
            var iid = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref iid, out var service));
            capture = (IAudioCaptureClient)service;
            Mode = mode;
            return 0;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or EntryPointNotFoundException or DllNotFoundException or NotImplementedException
            or ArgumentException or UnauthorizedAccessException or TimeoutException)
        {
            Release();
            return e.HResult;
        }
    }

    public int Start() => client!.Start();

    public int Read(byte[] into, int timeoutMs, WaitHandle stop)
    {
        var waits = new[] { stop, ready };
        var since = Stopwatch.StartNew();
        while (true)
        {
            if (stop.WaitOne(0)) return -1;
            if (!Drain()) return 0;
            var left = QuietMs - (int)since.ElapsedMilliseconds;
            if (filled < into.Length && left > 0)
            {
                if (WaitHandle.WaitAny(waits, left) == 0) return -1;
                continue;
            }
            var n = Math.Min(filled, into.Length);
            Array.Copy(pending, into, n);
            Array.Clear(into, n, into.Length - n);
            filled -= n;
            Array.Copy(pending, n, pending, 0, filled);
            return into.Length;
        }
    }

    /// <summary>Takes every packet Windows has. False when the audio stopped for good (its device went away).</summary>
    bool Drain()
    {
        while (true)
        {
            if (capture!.GetNextPacketSize(out var frames) != 0) return false;
            if (frames == 0) return true;
            if (capture.GetBuffer(out var data, out frames, out var flags, out _, out _) < 0) return false;
            var n = Math.Min((int)frames * 2, pending.Length - filled);   // never full: the reader keeps up with 2 s
            if ((flags & Silent) != 0) Array.Clear(pending, filled, n);
            else
            {
                Marshal.Copy(data, pending, filled, n);
                SecondsHeard += n / (WaveIn.Rate * 2.0);
            }
            filled += n;
            capture.ReleaseBuffer(frames);
        }
    }

    void Release()
    {
        if (capture is not null) Marshal.ReleaseComObject(capture);
        if (client is not null) Marshal.ReleaseComObject(client);
        capture = null;
        client = null;
    }

    public void Dispose()
    {
        client?.Stop();
        Release();
        ready.Dispose();
    }

    static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

    // ---- process loopback ----

    static IAudioClient? ActivateProcessLoopback()
    {
        var size = Marshal.SizeOf<ActivationParams>();
        var blob = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(new ActivationParams { Type = 1, ProcessId = Environment.ProcessId, Mode = ExcludeProcessTree }, blob, false);
            var variant = new BlobVariant { Type = 65, Size = size, Data = blob };   // VT_BLOB
            var iid = typeof(IAudioClient).GUID;
            using var done = new Completed();
            Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, ref variant, done, out var operation));
            if (!done.Event.WaitOne(3000)) throw new TimeoutException();
            Check(operation.GetActivateResult(out var hr, out var client));
            Check(hr);
            return (IAudioClient)client;
        }
        finally { Marshal.FreeHGlobal(blob); }
    }

    [ComVisible(true)]
    sealed class Completed : IActivateCompletionHandler, IDisposable
    {
        public readonly ManualResetEvent Event = new(false);
        public void ActivateCompleted(IActivateOperation operation)
        {
            try { Event.Set(); } catch (ObjectDisposedException) { }   // it came after the 3 s were up
        }
        public void Dispose() => Event.Dispose();
    }

    const int ExcludeProcessTree = 1;
    const int NotFound = unchecked((int)0x80070490);
    const uint Loopback = 0x00020000, EventCallback = 0x00040000, AutoConvert = 0x80000000, GoodQuality = 0x08000000;
    const uint Silent = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    struct ActivationParams { public int Type, ProcessId, Mode; }

    [StructLayout(LayoutKind.Sequential)]
    struct BlobVariant { public ushort Type, R1, R2, R3; public int Size; public IntPtr Data; }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WaveFormat
    {
        public ushort FormatTag, Channels;
        public int SamplesPerSec, AvgBytesPerSec;
        public ushort BlockAlign, BitsPerSample, Size;
    }

    [DllImport("mmdevapi.dll", ExactSpelling = true)]
    static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid iid, ref BlobVariant parameters,
        IActivateCompletionHandler handler, out IActivateOperation operation);

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateCompletionHandler { void ActivateCompleted(IActivateOperation operation); }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateOperation
    {
        [PreserveSig] int GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object client);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long duration, long period, ref WaveFormat format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, ref WaveFormat format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long normal, out long minimum);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong position, out ulong time);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}
