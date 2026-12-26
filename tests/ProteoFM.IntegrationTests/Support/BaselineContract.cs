using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// What a client reads that was made for the contract in <c>tests/openapi-baseline.json</c>: the fields that were always
/// there, with their types and the values that were known. Whatever came later is ignored, as such a client does.
/// </summary>
internal sealed class BaselineContract(JsonElement document)
{
    public static async Task<BaselineContract> ReadAsync(CancellationToken token) => new(
        JsonSerializer.Deserialize<JsonElement>(
            await File.ReadAllTextAsync(RepositoryFile.Locate("tests/openapi-baseline.json"), token)));

    /// <param name="method">The method in lower case.</param>
    /// <param name="path">The path below the organization, as the contract writes it.</param>
    /// <param name="answer">What the server says today.</param>
    public void AssertUnderstands(string method, string path, Answer answer)
    {
        var place = $"{method} {path}";
        var responses = document.GetProperty("paths").GetProperty($"/api/v1/orgs/{{orgId}}/{path}").GetProperty(method)
            .GetProperty("responses");
        Assert.True(
            responses.TryGetProperty($"{(int)answer.Status}", out var response),
            $"{place}: {answer.Status} was not expected. {answer.Body}");
        AssertFits(
            response.GetProperty("content").GetProperty("application/json").GetProperty("schema"), answer.Body, place);
    }

    /// <summary>
    /// The contract may get new permissions. A client asks this list for a permission that it knows and passes over the
    /// others, so the ones that were always there have to be there still.
    /// </summary>
    /// <param name="answer">The access of an administrator, who has every permission.</param>
    public void AssertUnderstandsAccess(Answer answer)
    {
        var known = document.GetProperty("components").GetProperty("schemas").GetProperty("Permission").GetProperty("enum")
            .EnumerateArray().Select(name => name.GetString()).ToHashSet();
        var entries = answer.Body.EnumerateArray()
            .Where(entry => known.Contains(entry.GetProperty("permission").GetString())).ToArray();
        Assert.Equal(known.Order(), entries.Select(entry => entry.GetProperty("permission").GetString()).Order());
        AssertUnderstands("get", "access", answer with { Body = JsonSerializer.SerializeToElement(entries) });
    }

    private void AssertFits(JsonElement schema, JsonElement value, string place)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var name = reference.GetString()!.Split('/')[^1];
            AssertFits(document.GetProperty("components").GetProperty("schemas").GetProperty(name), value, place);
            return;
        }

        if (schema.TryGetProperty("oneOf", out var choices))
        {
            // The contract uses a choice only for "nothing, or this record".
            if (value.ValueKind != JsonValueKind.Null)
            {
                AssertFits(choices.EnumerateArray().Last(), value, place);
            }

            return;
        }

        if (schema.TryGetProperty("enum", out var known))
        {
            Assert.True(
                known.EnumerateArray().Any(item => item.GetRawText() == value.GetRawText()), $"{place}: {value} is unknown.");
            return;
        }

        var types = schema.GetProperty("type");
        var names = types.ValueKind == JsonValueKind.Array
            ? types.EnumerateArray().Select(type => type.GetString()!).ToArray()
            : [types.GetString()!];
        Assert.True(names.Any(name => Has(name, value.ValueKind)), $"{place}: {value.ValueKind} instead of {string.Join(" or ", names)}.");
        if (value.ValueKind == JsonValueKind.Object)
        {
            AssertHasFields(schema, value, place);
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                AssertFits(schema.GetProperty("items"), item, $"{place}[]");
            }
        }
    }

    private void AssertHasFields(JsonElement schema, JsonElement value, string place)
    {
        if (schema.TryGetProperty("required", out var required))
        {
            var missing = required.EnumerateArray().Select(name => name.GetString()!)
                .Where(name => !value.TryGetProperty(name, out _)).ToList();
            Assert.True(missing.Count == 0, $"{place}: without {string.Join(", ", missing)}.");
        }

        foreach (var field in schema.GetProperty("properties").EnumerateObject())
        {
            if (value.TryGetProperty(field.Name, out var present))
            {
                AssertFits(field.Value, present, $"{place}.{field.Name}");
            }
        }
    }

    private static bool Has(string type, JsonValueKind kind) => type switch
    {
        "null" => kind == JsonValueKind.Null,
        "string" => kind == JsonValueKind.String,
        "integer" or "number" => kind == JsonValueKind.Number,
        "boolean" => kind is JsonValueKind.True or JsonValueKind.False,
        "array" => kind == JsonValueKind.Array,
        "object" => kind == JsonValueKind.Object,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a type of JSON."),
    };
}
