using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WanderSignal.Poc.Infrastructure;

/// <summary>Small helpers for reading loosely-known JSON shapes during the POC.</summary>
public static partial class Json
{
    public static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    public static JsonNode? At(this JsonNode? node, params string[] path)
    {
        foreach (var p in path)
        {
            if (node is JsonObject o && o.TryGetPropertyValue(p, out var next)) node = next;
            else return null;
        }
        return node;
    }

    public static string? Str(this JsonNode? node, params string[] path)
    {
        var n = node.At(path);
        return n is JsonValue v ? v.ToString() : null;
    }

    public static JsonArray Arr(this JsonNode? node, params string[] path) =>
        node.At(path) as JsonArray ?? new JsonArray();

    /// <summary>Parses numbers or money strings like "$1,234" into a decimal.</summary>
    public static decimal? Money(this JsonNode? node, params string[] path)
    {
        var n = node.At(path);
        if (n is not JsonValue v) return null;
        if (v.TryGetValue<decimal>(out var d)) return d;
        if (v.TryGetValue<double>(out var f)) return (decimal)f;
        if (v.TryGetValue<string>(out var s))
        {
            var cleaned = NonNumeric().Replace(s, "");
            if (decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var m)) return m;
        }
        return null;
    }

    public static void Save(string path, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(value, Pretty));
    }

    [GeneratedRegex(@"[^0-9.\-]")]
    private static partial Regex NonNumeric();
}
