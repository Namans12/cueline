using System.Diagnostics;
using System.Speech.AudioFormat;

namespace SpeechHarness;

/// A WAV file's samples served no faster than real time, like a microphone: a read for audio not yet "spoken"
/// waits until the wall clock reaches it. Elapsed is therefore the audio time the recogniser could have heard.
public sealed class PacedWave : Stream
{
    readonly byte[] data;
    readonly int byteRate, block;
    readonly Stopwatch clock = new();
    long pos;

    public SpeechAudioFormatInfo Format { get; }
    /// Read sizes the recogniser asked for (to see how much it buffers).
    public List<int> Reads { get; } = new();

    public PacedWave(string wav)
    {
        var bytes = File.ReadAllBytes(wav);
        int hz = 0, bits = 0, ch = 0, at = 12;
        while (at + 8 <= bytes.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes, at, 4);
            int size = BitConverter.ToInt32(bytes, at + 4);
            if (id == "fmt ")
            {
                ch = BitConverter.ToInt16(bytes, at + 10);
                hz = BitConverter.ToInt32(bytes, at + 12);
                bits = BitConverter.ToInt16(bytes, at + 22);
            }
            else if (id == "data")
            {
                data = bytes.AsSpan(at + 8, Math.Min(size, bytes.Length - at - 8)).ToArray();
                break;
            }
            at += 8 + size + (size & 1);
        }
        if (data == null || hz == 0) throw new InvalidDataException("Not a PCM WAV file: " + wav);
        if (bits != 16 || ch != 1) throw new InvalidDataException("Expected 16-bit mono: " + wav);
        block = 2;
        byteRate = hz * 2;
        Format = new SpeechAudioFormatInfo(hz, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
    }

    /// Seconds of audio time since the first read.
    public double Elapsed => clock.Elapsed.TotalSeconds;

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (!clock.IsRunning) clock.Start();
        lock (Reads) Reads.Add(count);
        count -= count % block;
        int n = (int)Math.Min(count, data.Length - pos);
        if (n <= 0) return 0;
        // Full reads only (a short read can look like the end of the stream), each served once its audio is due.
        double due = (pos + n) / (double)byteRate;
        double wait = due - Elapsed;
        if (wait > 0) Thread.Sleep(TimeSpan.FromSeconds(wait));
        Array.Copy(data, pos, buffer, offset, n);
        pos += n;
        return n;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => data.Length;
    public override long Position { get => pos; set => Seek(value, SeekOrigin.Begin); }
    public override void Flush() { }
    /// SAPI asks where the stream is (a seek by 0 from the current place). Anything else is logged and honoured.
    public override long Seek(long offset, SeekOrigin origin)
    {
        long to = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => pos + offset, _ => data.Length + offset };
        if (to != pos) lock (Seeks) Seeks.Add($"{pos}->{to}");
        pos = Math.Clamp(to, 0, data.Length);
        return pos;
    }
    public List<string> Seeks { get; } = new();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
