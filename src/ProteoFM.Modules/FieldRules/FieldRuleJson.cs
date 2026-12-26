using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace ProteoFM.Modules.FieldRules;

/// <summary>How conditions stand in the database.</summary>
public static class FieldRuleJson
{
    private const int Format = 1;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Strict)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Write(IReadOnlyList<FieldCondition> conditions) =>
        JsonSerializer.Serialize(new Stored(Format, conditions), Options);

    public static IReadOnlyList<FieldCondition> Read(string json)
    {
        var stored = JsonSerializer.Deserialize<Stored>(json, Options);
        return stored is { Format: Format }
            ? stored.Conditions
            : throw new JsonException("The stored conditions have an unknown format.");
    }

    private sealed record Stored(int Format, IReadOnlyList<FieldCondition> Conditions);
}
