using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Cueline.Core;
using Vosk;

namespace Cueline.Speech;

/// <summary>
/// One Vosk recogniser: one transcript, from the moment it is made. Feed it 16 kHz mono 16-bit PCM in 100 ms
/// chunks from one thread. Free dictation (a grammar of script words is not safe: presenters ad-lib), no word times
/// on partials (they lag about 1 s), one best text. Measured in windows/tools/README.md; the speech harness runs
/// this same file (`--engine app`).
/// </summary>
public sealed class VoskSession : IDisposable
{
    public const int Rate = 16000;

    readonly VoskRecognizer recogniser;
    readonly VoskResults results = new();
    long fed;

    public VoskSession(Model model)
    {
        recogniser = new VoskRecognizer(model, Rate);
        if (Handle(recogniser).Handle == IntPtr.Zero)   // checked before the first call: see LoadModel
        {
            recogniser.Dispose();
            throw new InvalidDataException("libvosk could not make a recogniser from the speech model");
        }
        recogniser.SetPartialWords(false);
        recogniser.SetMaxAlternatives(0);
    }

    /// <summary>Seconds of audio fed so far.</summary>
    public double AudioSeconds => fed / (Rate * 2.0);

    /// <summary>A chunk of audio. Returns what the strip can use, or null when nothing new was heard.</summary>
    public Heard? Feed(byte[] chunk, int length)
    {
        fed += length;
        return recogniser.AcceptWaveform(chunk, length)
            ? results.Endpoint(recogniser.Result(), AudioSeconds)
            : results.Partial(recogniser.PartialResult(), AudioSeconds);
    }

    /// <summary>The audio stopped: whatever is left becomes a final.</summary>
    public Heard? Finish() => results.Endpoint(recogniser.FinalResult(), AudioSeconds);

    /// <summary>Forget what was heard: a new transcript from the next chunk.</summary>
    public void Reset()
    {
        recogniser.Reset();
        results.Reset();
    }

    public void Dispose() => recogniser.Dispose();

    /// <summary>Loads the model (about 0.6 s and 114 MB; keep it for the app's life). Calls into libvosk, so a
    /// missing or broken libvosk.dll throws here (DllNotFoundException or BadImageFormatException). A model that
    /// cannot be loaded throws InvalidDataException: Vosk itself gives back an object with no native model, and any
    /// use of that ends the whole process.</summary>
    public static Model LoadModel(string folder)
    {
        Vosk.Vosk.SetLogLevel(-1);   // Kaldi's own log lines off
        var model = Ascii.IsValid(folder) ? new Model(folder) : FromInside(folder);
        if (Handle(model).Handle != IntPtr.Zero) return model;
        model.Dispose();
        throw new InvalidDataException("libvosk could not load the speech model");
    }

    /// <summary>libvosk opens files by 8-bit names in Windows' ANSI code page, so it cannot find a folder with other
    /// characters in its path (a user name in another alphabet). From inside the folder every name it needs is plain
    /// ASCII. Cueline itself uses full paths only, so the current folder matters to nothing else.</summary>
    static Model FromInside(string folder)
    {
        var before = Environment.CurrentDirectory;
        Environment.CurrentDirectory = folder;
        try { return new Model("."); }
        finally
        {
            try { Environment.CurrentDirectory = before; }
            catch (IOException) { Environment.CurrentDirectory = Path.GetTempPath(); }
        }
    }

    // Vosk's wrapper keeps its native pointer private (Vosk 0.3.38, pinned in Cueline.csproj).
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "handle")]
    static extern ref HandleRef Handle(Model model);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "handle")]
    static extern ref HandleRef Handle(VoskRecognizer recogniser);
}
