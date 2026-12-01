using System.Diagnostics;

namespace Cueline;

/// <summary>
/// The app's log: %LOCALAPPDATA%\Cueline\cueline.log, started afresh each run, plus the debugger output. It holds
/// what happened (page errors, restarts, refusals), never script text.
/// </summary>
static class Log
{
    static readonly object Gate = new();
    static string? path;

    public static string Path => path ??= System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cueline", "cueline.log");

    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Write(string text)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {text}";
        Debug.WriteLine("Cueline: " + line);
        lock (Gate)
        {
            try { File.AppendAllText(Path, line + Environment.NewLine); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
