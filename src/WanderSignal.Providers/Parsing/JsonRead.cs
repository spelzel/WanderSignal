using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WanderSignal.Providers.Parsing;

/// <summary>
/// Null-safe readers for provider JSON. Provider responses often omit fields or switch between
/// numbers and strings ("adults": "2" vs 2), so every reader returns null instead of throwing.
/// </summary>
internal static class JsonRead
{
    public static JsonNode? At(this JsonNode? node, params string[] path)
    {
        foreach (var p in path)
        {
            if (node is not JsonObject obj || !obj.TryGetPropertyValue(p, out node)) return null;
        }
        return node;
    }

    public static string? Str(this JsonNode? node, params string[] path) =>
        node.At(path) is JsonValue v
            ? v.GetValueKind() switch
            {
                JsonValueKind.String => v.GetValue<string>(),
                JsonValueKind.Number => v.ToJsonString(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => null,
            }
            : null;

    public static decimal? Dec(this JsonNode? node, params string[] path)
    {
        if (node.At(path) is not JsonValue v) return null;
        if (v.GetValueKind() == JsonValueKind.Number) return v.GetValue<decimal>();
        if (v.GetValueKind() == JsonValueKind.String)
        {
            // Accept "1,234" or "$1,234" only when the whole string is a number after removing $ and commas.
            var s = v.GetValue<string>().Replace("$", "").Replace(",", "").Trim();
            if (decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d)) return d;
        }
        return null;
    }

    public static int? Int(this JsonNode? node, params string[] path)
    {
        var d = node.Dec(path);
        return d is null ? null : (int)Math.Round(d.Value);
    }

    public static double? Dbl(this JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<double>() : null;

    public static bool? Bool(this JsonNode? node, params string[] path) =>
        node.At(path) is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False
            ? v.GetValue<bool>() : null;

    public static DateOnly? Date(this JsonNode? node, params string[] path) =>
        DateOnly.TryParseExact(node.Str(path), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d : null;

    public static IReadOnlyList<JsonNode> Arr(this JsonNode? node, params string[] path) =>
        node.At(path) is JsonArray a ? a.Where(x => x is not null).Select(x => x!).ToList() : [];
}

/// <summary>Thrown when a response does not have the shape an adapter expects.</summary>
public sealed class ProviderParseException(string message) : Exception(message);
