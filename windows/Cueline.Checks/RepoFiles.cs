namespace Cueline.Checks;

/// <summary>
/// Finds files of the repository the checks were built from, so Windows text that must match the Mac (the AI
/// prompt, the page's refusal message) is compared with the real sources rather than a copy that could drift.
/// </summary>
static class RepoFiles
{
    /// <summary>The repository root: the first folder above the exe that has a `mac` folder; null when the exe was
    /// published somewhere else.</summary>
    public static string? Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "mac"))) return dir.FullName;
        return null;
    }

    /// <summary>A repository file's text with Windows line endings undone (git may check files out with CRLF, and
    /// Swift and JavaScript read them as LF). Skips the check when it is not there.</summary>
    public static string Read(string relative)
    {
        var root = Root() ?? throw new SkipCheck("the repository's mac folder was not found above " + AppContext.BaseDirectory);
        var path = Path.Combine(root, relative);
        if (!File.Exists(path)) throw new SkipCheck(relative + " was not found");
        return File.ReadAllText(path).Replace("\r\n", "\n");
    }
}
