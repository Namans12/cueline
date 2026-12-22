using System.Runtime.InteropServices;

namespace Cueline.Speech;

/// <summary>Live audio as the recogniser takes it: 16 kHz mono 16-bit PCM. Used from one thread.</summary>
interface IAudioSource : IDisposable
{
    /// <summary>0 when it opened, else why not.</summary>
    int Open();
    int Start();
    /// <summary>Copies up to 100 ms into `into`. Returns the bytes copied, 0 when the audio stopped coming (for the
    /// microphone, after `timeoutMs`), or -1 when `stop` was set.</summary>
    int Read(byte[] into, int timeoutMs, WaitHandle stop);
}

/// <summary>
/// The default microphone through winmm's wave mapper, which converts whatever the device gives to 16 kHz mono
/// 16-bit PCM, in 100 ms buffers. Used from one thread. Disposing it closes the device, so Windows' microphone
/// indicator goes off.
/// </summary>
sealed class WaveIn : IAudioSource
{
    public const int Rate = 16000;
    /// <summary>100 ms of audio: 16 kHz, 2 bytes a sample.</summary>
    public const int ChunkBytes = Rate * 2 / 10;
    const int Buffers = 20;   // 2 s queued: a recogniser's slow first chunks never lose audio

    readonly AutoResetEvent ready = new(false);
    readonly IntPtr[] headers = new IntPtr[Buffers];
    readonly IntPtr[] data = new IntPtr[Buffers];
    IntPtr handle;
    int next;
    bool started;

    /// <summary>Microphones winmm can see.</summary>
    public static int DeviceCount => (int)waveInGetNumDevs();

    /// <summary>Opens the default microphone. Returns waveInOpen's result: 0 when it opened.</summary>
    public int Open()
    {
        var format = new WaveFormat
        {
            FormatTag = 1, Channels = 1, SamplesPerSec = Rate, AvgBytesPerSec = Rate * 2, BlockAlign = 2, BitsPerSample = 16,
        };
        var r = waveInOpen(out handle, WaveMapper, ref format, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CallbackEvent);
        if (r != 0) { handle = IntPtr.Zero; return r; }
        var size = Marshal.SizeOf<WaveHeader>();
        for (var i = 0; i < Buffers; i++)
        {
            data[i] = Marshal.AllocHGlobal(ChunkBytes);
            headers[i] = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(new WaveHeader { Data = data[i], BufferLength = ChunkBytes }, headers[i], false);
            r = waveInPrepareHeader(handle, headers[i], size);
            if (r == 0) r = waveInAddBuffer(handle, headers[i], size);
            if (r != 0) { Dispose(); return r; }
        }
        return 0;
    }

    public int Start()
    {
        var r = waveInStart(handle);
        started = r == 0;
        return r;
    }

    /// <summary>Copies the next 100 ms into `into`. Returns the bytes copied, 0 when nothing came within
    /// `timeoutMs` (the device stopped delivering), or -1 when `stop` was set.</summary>
    public int Read(byte[] into, int timeoutMs, WaitHandle stop)
    {
        var size = Marshal.SizeOf<WaveHeader>();
        var waits = new[] { stop, ready };
        while (true)
        {
            if (stop.WaitOne(0)) return -1;
            var h = Marshal.PtrToStructure<WaveHeader>(headers[next]);
            if ((h.Flags & Done) != 0)
            {
                var n = (int)Math.Min(h.BytesRecorded, (uint)into.Length);
                Marshal.Copy(h.Data, into, 0, n);
                h.Flags &= ~Done;
                h.BytesRecorded = 0;
                Marshal.StructureToPtr(h, headers[next], false);
                waveInAddBuffer(handle, headers[next], size);
                next = (next + 1) % Buffers;
                if (n > 0) return n;
                continue;
            }
            var w = WaitHandle.WaitAny(waits, timeoutMs);
            if (w == 0) return -1;
            if (w == WaitHandle.WaitTimeout) return 0;
        }
    }

    public void Dispose()
    {
        if (handle != IntPtr.Zero)
        {
            if (started) waveInStop(handle);
            waveInReset(handle);   // hands every queued buffer back
            var size = Marshal.SizeOf<WaveHeader>();
            foreach (var h in headers) if (h != IntPtr.Zero) waveInUnprepareHeader(handle, h, size);
            waveInClose(handle);
            handle = IntPtr.Zero;
        }
        for (var i = 0; i < Buffers; i++)
        {
            if (headers[i] != IntPtr.Zero) { Marshal.FreeHGlobal(headers[i]); headers[i] = IntPtr.Zero; }
            if (data[i] != IntPtr.Zero) { Marshal.FreeHGlobal(data[i]); data[i] = IntPtr.Zero; }
        }
        ready.Dispose();
    }

    const uint WaveMapper = 0xFFFFFFFF;
    const uint CallbackEvent = 0x00050000;
    const uint Done = 0x00000001;

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WaveFormat
    {
        public ushort FormatTag, Channels;
        public uint SamplesPerSec, AvgBytesPerSec;
        public ushort BlockAlign, BitsPerSample, Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveHeader
    {
        public IntPtr Data;
        public uint BufferLength, BytesRecorded;
        public IntPtr User;
        public uint Flags, Loops;
        public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr handle, uint device, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr handle);
    [DllImport("winmm.dll")] static extern int waveInStop(IntPtr handle);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr handle);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr handle);
}
