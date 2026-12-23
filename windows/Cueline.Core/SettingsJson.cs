using System.Text;
using System.Text.Json;

namespace Cueline.Core;

/// <summary>
/// The settings file's JSON, with the Mac's field names (Settings.swift's CodingKeys). Decoding is field by field:
/// a missing or broken field takes its default and the rest are kept, so an old, partial or hand-edited file never
/// loses everything. Clamps are applied by PresenterSettings.Load, not here, as on the Mac.
/// </summary>
public static class SettingsJson
{
    public static PresenterSettings Decode(string json) => TryDecode(json, out var s) ? s : new PresenterSettings();

    /// <summary>False, with the defaults, when the text is not a JSON object at all (a damaged file).</summary>
    public static bool TryDecode(string json, out PresenterSettings s)
    {
        s = new PresenterSettings();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException) { return false; }
        using (doc)
        {
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return false;
            if (Int(r, "visible") is { } visible) s.Visible = visible;
            if (Str(r, "theme") is { } theme) s.Theme = theme;
            if (Num(r, "textSize") is { } textSize) s.TextSize = textSize;
            if (Num(r, "opacity") is { } opacity) s.Opacity = opacity;
            if (Num(r, "paperOpacity") is { } paper) s.PaperOpacity = paper;
            if (Int(r, "defaultWpm") is { } wpm) s.DefaultWpm = wpm;
            if (Num(r, "factor") is { } factor) s.Factor = factor;
            if (Get(r, "keys", JsonValueKind.Object) is { } keys)
                foreach (var p in keys.EnumerateObject())   // unknown actions and non-string values are ignored
                    if (KeyActions.Parse(p.Name) is { } a && Text(p.Value) is { } k) s.Keys[a] = k;
            s.SpeechLocale = Str(r, "speechLocale");
            if (Hearings.Parse(Str(r, "askHearing")) is { } hearing) s.AskHearing = hearing;
            if (Str(r, "askModel") is { } model) s.AskModel = model;
            if (AskModes.Parse(Str(r, "askMode")) is { } mode) s.AskMode = mode;
            if (Str(r, "askInstructions") is { } own) s.AskInstructions = own;
            if (Assistants.Parse(Str(r, "askAssistant")) is { } assistant) s.AskAssistant = assistant;
            s.AskSaveChats = Get(r, "askSaveChats", JsonValueKind.True) is not null;
            s.AskChatInPlace = Get(r, "askChatInPlace", JsonValueKind.True) is not null;
            if (Get(r, "askChats", JsonValueKind.Object) is { } chats)   // a broken entry is dropped, the rest stays
                foreach (var p in chats.EnumerateObject())
                    if (Assistants.Parse(p.Name) is { } a && Chat(p.Value) is { } chat) s.AskChats[a] = chat;
            s.AskKeepListening = Get(r, "askKeepListening", JsonValueKind.True) is not null;
            s.AskIncludeScreen = Get(r, "askIncludeScreen", JsonValueKind.True) is not null;
            if (Str(r, "askRecapFolder") is { Length: > 0 } folder) s.AskRecapFolder = folder;
            s.Frame = Frame(r);
            s.FrameScale = Num(r, "frameScale");
            if (Get(r, "lastScript", JsonValueKind.Object) is { } last) s.LastScript = Script(last);
            if (Get(r, "recents", JsonValueKind.Array) is { } recents)   // bad entries are dropped, good ones kept
                s.Recents = recents.EnumerateArray().Select(Script).OfType<LastScript>().Take(PresenterSettings.MaxRecents).ToList();
        }
        return true;
    }

    public static string Encode(PresenterSettings s)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("visible", s.Visible);
            w.WriteString("theme", s.Theme);
            Number(w, "textSize", s.TextSize);
            Number(w, "opacity", s.Opacity);
            Number(w, "paperOpacity", s.PaperOpacity);
            w.WriteNumber("defaultWpm", s.DefaultWpm);
            Number(w, "factor", s.Factor);
            w.WriteStartObject("keys");
            foreach (var a in KeyActions.All)
                if (s.Keys.TryGetValue(a, out var k)) w.WriteString(KeyActions.Name(a), k);
            w.WriteEndObject();
            if (s.SpeechLocale is not null) w.WriteString("speechLocale", s.SpeechLocale);
            w.WriteString("askHearing", s.AskHearing.Name());
            w.WriteString("askModel", s.AskModel);
            w.WriteString("askMode", s.AskMode.Name());
            w.WriteString("askInstructions", s.AskInstructions);
            w.WriteString("askAssistant", s.AskAssistant.Name());
            w.WriteBoolean("askSaveChats", s.AskSaveChats);
            w.WriteBoolean("askChatInPlace", s.AskChatInPlace);
            w.WriteStartObject("askChats");
            foreach (var a in Assistants.All)
                if (s.AskChats.TryGetValue(a, out var chat)) { w.WritePropertyName(a.Name()); Chat(w, chat); }
            w.WriteEndObject();
            w.WriteBoolean("askIncludeScreen", s.AskIncludeScreen);
            w.WriteBoolean("askKeepListening", s.AskKeepListening);
            if (s.AskRecapFolder is not null) w.WriteString("askRecapFolder", s.AskRecapFolder);
            if (s.Frame is not null)
            {
                w.WriteStartArray("frame");
                foreach (var v in s.Frame) if (double.IsFinite(v)) w.WriteNumberValue(v); else w.WriteNullValue();
                w.WriteEndArray();
            }
            if (s.FrameScale is { } scale) Number(w, "frameScale", scale);
            if (s.LastScript is not null) { w.WritePropertyName("lastScript"); Script(w, s.LastScript); }
            w.WriteStartArray("recents");
            foreach (var r in s.Recents) Script(w, r);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    // A non-finite number cannot be written as JSON; it is left out and so comes back as the default.
    static void Number(Utf8JsonWriter w, string name, double v)
    {
        if (double.IsFinite(v)) w.WriteNumber(name, v);
    }

    static void Script(Utf8JsonWriter w, LastScript s)
    {
        w.WriteStartObject();
        w.WriteString("name", s.Name);
        w.WriteString("text", s.Text);
        w.WriteNumber("line", s.Line);
        w.WriteEndObject();
    }

    /// <summary>The Mac writes a date as the seconds since 2001 began.</summary>
    static readonly DateTimeOffset Since = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static void Chat(Utf8JsonWriter w, ChatRef c)
    {
        w.WriteStartObject();
        w.WriteString("id", c.Id);
        w.WriteString("title", c.Title);
        w.WriteNumber("updated", (c.Updated - Since).TotalSeconds);
        if (c.Folder is not null) w.WriteString("folder", c.Folder);
        w.WriteEndObject();
    }

    static ChatRef? Chat(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || Str(e, "id") is not { } id || Str(e, "title") is not { } title || Num(e, "updated") is not { } at) return null;
        try { return new(id, title, Since.AddSeconds(at), Str(e, "folder")); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    static LastScript? Script(JsonElement e) =>
        e.ValueKind == JsonValueKind.Object && Str(e, "name") is { } name && Str(e, "text") is { } text && Int(e, "line") is { } line
            ? new LastScript(name, text, line) : null;

    /// <summary>A frame is 4 numbers or nothing (Geometry.ValidFrame checks the values).</summary>
    static double[]? Frame(JsonElement r)
    {
        if (Get(r, "frame", JsonValueKind.Array) is not { } a) return null;
        var values = new List<double>();
        foreach (var v in a.EnumerateArray())
        {
            if (v.ValueKind != JsonValueKind.Number) return null;
            values.Add(v.GetDouble());
        }
        return values.ToArray();
    }

    static JsonElement? Get(JsonElement r, string name, JsonValueKind kind) =>
        r.TryGetProperty(name, out var v) && v.ValueKind == kind ? v : null;

    static string? Str(JsonElement r, string name) => Get(r, name, JsonValueKind.String) is { } v ? Text(v) : null;

    /// <summary>A string value; null for anything else, and for a broken escape (half a surrogate pair).</summary>
    static string? Text(JsonElement v)
    {
        try { return v.ValueKind == JsonValueKind.String ? v.GetString() : null; }
        catch (InvalidOperationException) { return null; }
    }

    static double? Num(JsonElement r, string name) =>
        Get(r, name, JsonValueKind.Number) is { } v && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;

    /// <summary>Whole numbers only, as Swift's Int decoding: 120 and 120.0 are, 120.5 is not.</summary>
    static int? Int(JsonElement r, string name) =>
        Get(r, name, JsonValueKind.Number) is { } v && v.TryGetDouble(out var d) && d == Math.Floor(d) && d is >= int.MinValue and <= int.MaxValue
            ? (int)d : null;
}
