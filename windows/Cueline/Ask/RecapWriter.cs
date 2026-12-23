using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Cueline.Core;

namespace Cueline.Ask;

/// <summary>Writes a recap into the folder the presenter picked (RecapFile.write in RecapFile.swift).</summary>
static class RecapWriter
{
    public const string NoFolder = "The recap folder is gone. Choose it again in Settings.";
    public const string Failed = "Could not save the recap in that folder.";

    /// <summary>The new file's path, or why there is none. The text goes to a temporary file in the same folder first, which
    /// then gets its real name in one step that fails when the name is taken. So a half-written recap never has the real
    /// name, and a file that is already there is never written over. Only this user can read it.</summary>
    public static (string? Path, string? Failure) Write(string text, string title, DateTime at, string folder)
    {
        if (!Directory.Exists(folder)) return (null, NoFolder);
        var temp = Path.Combine(folder, $".cueline-recap-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileInfo(temp).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.WriteThrough, Private()))
                file.Write(Encoding.UTF8.GetBytes(text));
            HashSet<string> taken = [];
            while (taken.Count < 50)
            {
                var name = RecapFile.Name(at, title, n => taken.Contains(n) || Path.Exists(Path.Combine(folder, n)));
                var path = Path.Combine(folder, name);
                try { File.Move(temp, path, overwrite: false); return (path, null); }
                catch (IOException) when (Path.Exists(path)) { taken.Add(name); }   // it appeared meanwhile: try the next
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { Log.Write("the recap was not saved: " + e.GetType().Name); }
        finally
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return (null, Failed);
    }

    static FileSecurity Private()
    {
        var rights = new FileSecurity();
        rights.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var who in new IdentityReference[] { WindowsIdentity.GetCurrent().User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            rights.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl, AccessControlType.Allow));
        return rights;
    }
}
