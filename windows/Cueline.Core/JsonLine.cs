using System.Text.Json;

namespace Cueline.Core;

/// <summary>Reading lines of JSON that other programs wrote: anything unexpected is null, never an error.</summary>
static class JsonLine
{
    /// <summary>The object on a line; null for anything else, such as a line cut short.</summary>
    public static JsonElement? Object(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
        }
        catch (JsonException) { return null; }
    }

    public static JsonElement? Get(this JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) ? v : null;

    public static string? Str(this JsonElement o, string name)
    {
        try { return o.Get(name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null; }
        catch (InvalidOperationException) { return null; }   // half a surrogate pair
    }

    public static bool Is(this JsonElement o, string name) => o.Get(name) is { ValueKind: JsonValueKind.True };
}
