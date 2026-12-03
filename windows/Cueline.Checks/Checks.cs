using System.Runtime.CompilerServices;

namespace Cueline.Checks;

/// <summary>Thrown by a check that cannot run here (for example the Mac sources are not next to a published exe).</summary>
sealed class SkipCheck(string why) : Exception(why);

sealed class CheckFailed(string why) : Exception(why);

/// <summary>
/// The runner: one line per check (`ok name`, `FAIL name: why` or `skip name: why`) and a summary. A failing check
/// does not stop the others, so one run shows everything that is wrong.
/// </summary>
static class Checks
{
    static int ok, failed, skipped;

    public static void Check(string name, Action body)
    {
        try
        {
            body();
            Console.WriteLine($"ok {name}");
            ok++;
        }
        catch (SkipCheck s)
        {
            Console.WriteLine($"skip {name}: {s.Message}");
            skipped++;
        }
        catch (Exception e)
        {
            var why = e is CheckFailed ? e.Message : $"{e.GetType().Name}: {e.Message}";
            Console.WriteLine($"FAIL {name}: {why}");
            failed++;
        }
    }

    /// <summary>The expression itself is the message when no reason is given, so a failure says what was false.</summary>
    public static void Expect(bool condition, string? why = null, [CallerArgumentExpression(nameof(condition))] string expr = "")
    {
        if (!condition) throw new CheckFailed(why is null ? expr : $"{why} ({expr})");
    }

    public static void Equal<T>(T expected, T actual, string? why = null)
    {
        if (!Same(expected, actual))
            throw new CheckFailed($"{(why is null ? "" : why + ": ")}expected {Show(expected)}, got {Show(actual)}");
    }

    /// <summary>Sequences (other than strings) are equal when their items are, so arrays can be compared.</summary>
    static bool Same(object? a, object? b)
    {
        if (a is System.Collections.IEnumerable x && b is System.Collections.IEnumerable y && a is not string && b is not string)
            return x.Cast<object?>().SequenceEqual(y.Cast<object?>());
        return Equals(a, b);
    }

    public static void Throws(Action body, string expectedMessage)
    {
        try { body(); }
        catch (Exception e)
        {
            Equal(expectedMessage, e.Message, "error message");
            return;
        }
        throw new CheckFailed("should have thrown");
    }

    static string Show<T>(T v) => v switch
    {
        null => "null",
        string s => "\"" + s.Replace("\n", "\\n") + "\"",
        System.Collections.IEnumerable e => "[" + string.Join(", ", e.Cast<object?>().Select(x => Show(x))) + "]",
        _ => v.ToString() ?? "",
    };

    public static int Summary()
    {
        try { Directory.Delete(TempRoot, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        Console.WriteLine($"checks: {ok} ok, {failed} failed, {skipped} skipped");
        return failed == 0 ? 0 : 1;
    }

    // One folder per run, removed at the end, so runs never see each other's files.
    static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "cueline-checks-" + Environment.ProcessId);

    /// <summary>A fresh file in its own temporary folder.</summary>
    public static string TempFile(string name, byte[] data)
    {
        var dir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    public static readonly string[] Dashes = ["\u2014", "\u2013"];

    public static void NoDashes(string text)
    {
        foreach (var d in Dashes) Expect(!text.Contains(d), $"an em or en dash in \"{text}\"");
    }
}
