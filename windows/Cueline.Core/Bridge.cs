using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cueline.Core;

/// <summary>
/// Builds the one-line JavaScript calls native code sends to the strip page (`presenter.load("a.md","text")`), for
/// WebView2's ExecuteScriptAsync. Port of Bridge.swift.
/// </summary>
public static class Bridge
{
    // JSON has no NaN or Infinity, and one bad number must not lose the whole call: they become null, anywhere in
    // the arguments. The default encoder also escapes <, >, & and every non-ASCII character, so no string can close
    // a script tag or break the line.
    static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new FiniteDouble(), new FiniteFloat() },
    };

    /// <summary>`presenter.fn(arg1,arg2)`, each argument as JSON. Strings, numbers, booleans, null, lists,
    /// dictionaries with string keys and plain objects (anonymous types included) can be passed.</summary>
    public static string Call(string fn, params object?[] args)
    {
        var parts = args.Select(a =>
        {
            try { return JsonSerializer.Serialize(a, a?.GetType() ?? typeof(object), Options); }
            catch (NotSupportedException) { return "null"; }
        });
        var js = $"presenter.{fn}({string.Join(",", parts)})";
        // Already escaped by the encoder; kept so the guarantee does not depend on its defaults.
        return js.Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029");
    }

    sealed class FiniteDouble : JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) => reader.GetDouble();
        public override void Write(Utf8JsonWriter w, double v, JsonSerializerOptions o)
        {
            if (double.IsFinite(v)) w.WriteNumberValue(v); else w.WriteNullValue();
        }
    }

    sealed class FiniteFloat : JsonConverter<float>
    {
        public override float Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) => reader.GetSingle();
        public override void Write(Utf8JsonWriter w, float v, JsonSerializerOptions o)
        {
            if (float.IsFinite(v)) w.WriteNumberValue(v); else w.WriteNullValue();
        }
    }
}
