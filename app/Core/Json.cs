using System.Text.Json;
using System.Text.Json.Nodes;

namespace BillCraft;

/// Reading replies that leave out what doesn't apply.
static class Json
{
    static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static JsonNode Parse(string text) => JsonNode.Parse(text) ?? throw new InvalidDataException("the reply was empty.");
    public static string Write(object value) => JsonSerializer.Serialize(value, Plain);

    public static string Text(this JsonNode from, string key) => from[key] is JsonValue v && v.TryGetValue(out string s) && s != "" ? s : null;
    public static long Number(this JsonNode from, string key) => from[key] is JsonValue v && v.TryGetValue(out double n) ? (long)n : 0;
    public static bool Flag(this JsonNode from, string key) => from[key] is JsonValue v && v.TryGetValue(out bool b) && b;
    public static IEnumerable<JsonNode> Items(this JsonNode from) => from is JsonArray a ? a.Where(i => i != null) : [];
    public static IEnumerable<JsonNode> Items(this JsonNode from, string key) => from[key].Items();

    public static DateTime? Time(this JsonNode from, string key)
    {
        var ms = from.Number(key);
        return ms == 0 ? null : DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
    }
}
