using System.Text;

namespace Cueline.Core;

/// <summary>Where the settings live on Windows (the Mac keeps them in UserDefaults): %APPDATA%\Cueline\settings.json.</summary>
public static class SettingsFile
{
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cueline", "settings.json");

    /// <summary>The stored settings, clamped; the defaults when the file is missing or cannot be read.</summary>
    public static PresenterSettings Load(string? path = null)
    {
        try { return PresenterSettings.Load(File.ReadAllText(path ?? DefaultPath, Encoding.UTF8)); }
        catch (IOException) { return new PresenterSettings(); }
        catch (UnauthorizedAccessException) { return new PresenterSettings(); }
    }

    /// <summary>Writes the whole file to a temporary file first and then swaps it in, so a crash or a full disk
    /// mid-write never leaves half a settings file behind.</summary>
    public static void Save(PresenterSettings settings, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, settings.ToJson(), new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }
}
