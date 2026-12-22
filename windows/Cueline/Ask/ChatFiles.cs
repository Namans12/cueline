using System.Runtime.InteropServices;
using System.Text;
using Cueline.Core;

namespace Cueline.Ask;

/// <summary>
/// The chats the user's assistants keep on this PC (ChatFinder.swift and ClaudeChatFolder.swift): the recent ones for
/// Settings, where a Claude chat ran, and its recent text for a copy of it. Only ever reads. A store that is missing or
/// cannot be read is an empty list. Blocks: not on the UI thread.
/// </summary>
static class ChatFiles
{
    const int End = 64 * 1024, ExcerptBytes = 4 * 1024 * 1024;

    static string Home(string variable, string folder) => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } set ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folder);

    /// <summary>Claude Code and Codex keep their files elsewhere when these are set, and Ask runs them with the same.</summary>
    static string ClaudeProjects => Path.Combine(Home("CLAUDE_CONFIG_DIR", ".claude"), "projects");
    static string CodexIndex => Path.Combine(Home("CODEX_HOME", ".codex"), "session_index.jsonl");
    static string AntigravityDb => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".gemini\antigravity-cli\conversation_summaries.db");

    public static IReadOnlyList<ChatRef> Recent(Assistant a)
    {
        try
        {
            return a switch
            {
                Assistant.Codex => File.Exists(CodexIndex) ? ChatLists.Codex(Lines(CodexIndex)) : [],
                Assistant.Antigravity => File.Exists(AntigravityDb) ? ChatLists.Antigravity(Sqlite.Rows(AntigravityDb)) : [],
                _ => Claude(),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException)
        {
            Log.Write($"chats: {a.ShortName()}'s list cannot be read: {e.GetType().Name}");
            return [];
        }
    }

    /// <summary>Open as the assistant may be writing to it.</summary>
    static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    static List<string> Lines(string path)
    {
        using var r = new StreamReader(Open(path), Encoding.UTF8);
        var all = new List<string>();
        while (r.ReadLine() is { } line) all.Add(line);
        return all;
    }

    static string Read(FileStream f, long from, int count)
    {
        f.Position = from;
        var bytes = new byte[Math.Min(count, Math.Max(0, f.Length - from))];
        return Encoding.UTF8.GetString(bytes, 0, f.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false));
    }

    /// <summary>Newest files first, until 25 are chats, looking at no more than 150.</summary>
    static IReadOnlyList<ChatRef> Claude()
    {
        var root = new DirectoryInfo(ClaudeProjects);
        if (!root.Exists) return [];
        var chats = new List<ChatRef>();
        foreach (var file in root.EnumerateDirectories().SelectMany(d => d.EnumerateFiles("*.jsonl")).OrderByDescending(f => f.LastWriteTimeUtc).Take(150))
        {
            try
            {
                using var f = Open(file.FullName);
                var tailFrom = Math.Max(End, f.Length - End);
                if (ChatLists.Claude(Path.GetFileNameWithoutExtension(file.Name), file.LastWriteTimeUtc, Read(f, 0, End), Read(f, tailFrom, End)) is { } chat &&
                    !ChatLists.IsCuelineCheck(chat, AssistantCli.Folder)) chats.Add(chat);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the others still list
            if (chats.Count == ChatLists.Limit) break;
        }
        return chats;
    }

    static string? ClaudeFile(string id)
    {
        if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !Directory.Exists(ClaudeProjects)) return null;
        return Directory.EnumerateDirectories(ClaudeProjects).Select(d => Path.Combine(d, id + ".jsonl")).FirstOrDefault(File.Exists);
    }

    /// <summary>Where a Claude chat ran, if that folder is still there.</summary>
    public static string? Folder(string id)
    {
        try
        {
            if (ClaudeFile(id) is not { } path) return null;
            using var f = Open(path);
            return ChatLists.Folder(Read(f, 0, End)) is { } folder && Directory.Exists(folder) ? folder : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A Claude chat's recent conversation, from at most the last 4 MB of its file. No text: nothing was said, or
    /// (not `Exists`) there is no such chat; the Ask still runs.</summary>
    public static (bool Exists, string? Text) Excerpt(string id)
    {
        try
        {
            if (ClaudeFile(id) is not { } path) return (false, null);
            using var f = Open(path);
            // The byte before the tail tells whether the tail starts on a line; a line cut short there is not an entry.
            return (true, ClaudeChatExcerpt.Make(Read(f, Math.Max(0, f.Length - ExcerptBytes - 1), ExcerptBytes + 1)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (false, null); }
    }

    /// <summary>Antigravity's database, read through the SQLite that comes with Windows.</summary>
    static class Sqlite
    {
        const int ReadOnly = 1, Uri = 0x40, Row = 100, Finished = 101;
        const string Query = "SELECT conversation_id, substr(title, 1, 200), substr(preview, 1, 200), last_modified_time, parent_conversation_id, nesting_depth FROM conversation_summaries";

        /// <summary>Read only first. If that cannot be read (its write-ahead log is not ours to open), as a file that does
        /// not change, which touches nothing.</summary>
        public static IReadOnlyList<ChatLists.AntigravityRow> Rows(string path) =>
            Read(path, ReadOnly) ?? Read(new Uri(path).AbsoluteUri + "?immutable=1", ReadOnly | Uri) ?? [];

        static List<ChatLists.AntigravityRow>? Read(string target, int flags)
        {
            var db = IntPtr.Zero;
            var query = IntPtr.Zero;
            try
            {
                if (sqlite3_open_v2(target, out db, flags, IntPtr.Zero) != 0) return null;
                sqlite3_busy_timeout(db, 500);
                if (sqlite3_prepare_v2(db, Query, -1, out query, IntPtr.Zero) != 0) return null;
                string Text(int column) => Marshal.PtrToStringUTF8(sqlite3_column_text(query, column)) ?? "";
                var rows = new List<ChatLists.AntigravityRow>();
                int step;
                while ((step = sqlite3_step(query)) == Row) rows.Add(new(Text(0), Text(1), Text(2), Text(3), Text(4), sqlite3_column_int(query, 5)));
                return step == Finished ? rows : null;
            }
            finally
            {
                sqlite3_finalize(query);
                sqlite3_close(db);
            }
        }

        const string Dll = "winsqlite3.dll";
        [DllImport(Dll)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Dll)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Dll)] static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out IntPtr query, IntPtr rest);
        [DllImport(Dll)] static extern int sqlite3_step(IntPtr query);
        [DllImport(Dll)] static extern int sqlite3_finalize(IntPtr query);
        [DllImport(Dll)] static extern IntPtr sqlite3_column_text(IntPtr query, int column);
        [DllImport(Dll)] static extern int sqlite3_column_int(IntPtr query, int column);
    }
}
