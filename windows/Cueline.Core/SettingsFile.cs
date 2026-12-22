using System.Text;

namespace Cueline.Core;

/// <summary>Where the settings live on Windows (the Mac keeps them in UserDefaults): %APPDATA%\Cueline\settings.json.</summary>
public static class SettingsFile
{
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cueline", "settings.json");

    /// <summary>For the user, when the file was there but could not be used.</summary>
    public const string NotReadMessage = "Your saved settings could not be read, so Cueline started fresh. The old file is kept.";

    /// <summary>Files that were there but could not be used: the first Save keeps the old one as .bad.</summary>
    static readonly HashSet<string> unusable = [];

    /// <summary>The stored settings, clamped; the defaults when there is no file, or when it is damaged or stays
    /// locked (see Unusable). Another app, such as a backup or a virus scan, may hold it for a moment.</summary>
    public static PresenterSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            var json = Retry(() =>
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var text = new StreamReader(file, Encoding.UTF8);
                return text.ReadToEnd();
            }, tries: 20);
            if (SettingsJson.TryDecode(json, out var s))
            {
                unusable.Remove(path);
                return s.Clamped();
            }
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new PresenterSettings(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        unusable.Add(path);
        return new PresenterSettings();
    }

    /// <summary>True when the last Load found a file but could not use it, until a Save has kept that file as .bad.</summary>
    public static bool Unusable(string? path = null) => unusable.Contains(path ?? DefaultPath);

    /// <summary>Writes the whole file to a temporary file first, down to the disk, and then swaps it in, so a crash,
    /// a power cut or a full disk mid-write never leaves half a settings file behind. A file that Load could not use
    /// is kept as .bad; if it cannot be, this throws and the file stays as it is.</summary>
    public static void Save(PresenterSettings settings, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(new UTF8Encoding(false).GetBytes(settings.ToJson()));
            file.Flush(flushToDisk: true);
        }
        if (unusable.Contains(path))
        {
            if (File.Exists(path)) Move(path, path + ".bad");
            unusable.Remove(path);
        }
        Move(temp, path);
    }

    static void Move(string from, string to) => Retry(() => { File.Move(from, to, overwrite: true); return true; }, tries: 4);

    /// <summary>Tries again, 50 ms apart, while another app holds the file. A missing file is not tried again.</summary>
    static T Retry<T>(Func<T> action, int tries)
    {
        for (var left = tries - 1; ; left--)
        {
            try { return action(); }
            catch (Exception e) when (left > 0 && e is IOException or UnauthorizedAccessException && e is not (FileNotFoundException or DirectoryNotFoundException))
            {
                Thread.Sleep(50);
            }
        }
    }
}
