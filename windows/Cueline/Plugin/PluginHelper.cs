using Cueline.Core;

namespace Cueline.Plugin;

/// <summary>Keeps the helper Claude Code runs, cueline-mcp.exe, at %LOCALAPPDATA%\Cueline, so the plugin finds it in one
/// place whether Cueline is installed or unzipped anywhere (PluginSocket.installHelper).</summary>
static class PluginHelper
{
    public static string Folder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cueline");
    public static string Path => System.IO.Path.Combine(Folder, PluginWire.HelperName);
    static string Bundled => System.IO.Path.Combine(AppContext.BaseDirectory, PluginWire.HelperName);

    public static void InstallInBackground() => Task.Run(() => Install(Bundled, Folder));

    /// <summary>Copies the helper that came with this Cueline when it differs in size or date. Copied beside it first,
    /// then moved into place. Windows does not replace a program that is running, but lets it be renamed, so one that
    /// Claude Code is using is moved aside and deleted at a later start. True when the right helper is there.</summary>
    internal static bool Install(string bundled, string folder)
    {
        var to = System.IO.Path.Combine(folder, PluginWire.HelperName);
        var temp = System.IO.Path.Combine(folder, $".{PluginWire.HelperName}-{Guid.NewGuid():N}");
        try
        {
            if (!File.Exists(bundled)) { Log.Write("plugin: this copy of Cueline came without its helper"); return File.Exists(to); }
            Directory.CreateDirectory(folder);
            foreach (var old in Directory.EnumerateFiles(folder, $".{PluginWire.HelperName}-*"))
                try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // still in use
            FileInfo from = new(bundled), have = new(to);
            if (have.Exists && have.Length == from.Length && Math.Abs((have.LastWriteTimeUtc - from.LastWriteTimeUtc).TotalSeconds) < 2) return true;
            File.Copy(bundled, temp);
            try { File.Move(temp, to, overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                File.Move(to, System.IO.Path.Combine(folder, $".{PluginWire.HelperName}-{Guid.NewGuid():N}"));
                File.Move(temp, to);
            }
            Log.Write("plugin: installed the helper");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            Log.Write("plugin: could not install the helper: " + e.Message);
            return false;
        }
    }
}
