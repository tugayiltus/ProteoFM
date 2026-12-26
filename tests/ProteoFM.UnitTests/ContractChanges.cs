using System.Text.Json;

namespace ProteoFM.UnitTests;

/// <summary>
/// Lists what a new OpenAPI document takes away from a client that was made for the old one. Additions are not listed,
/// except those that a client has to know: a new parameter or field of a request that is required.
/// </summary>
internal sealed class ContractChanges
{
    private static readonly string[] Nested = ["items", "additionalProperties"];

    private readonly JsonElement before;
    private readonly JsonElement after;
    private readonly List<string> found = [];
    private readonly HashSet<(string Before, string After, bool IsRequest)> compared = [];

    private ContractChanges(JsonElement before, JsonElement after) => (this.before, this.after) = (before, after);

    public static IReadOnlyList<string> Find(JsonElement before, JsonElement after)
    {
        var changes = new ContractChanges(before, after);
        changes.ComparePaths();
        return changes.found;
    }

    private void ComparePaths()
    {
        var present = after.GetProperty("paths");
        foreach (var path in before.GetProperty("paths").EnumerateObject())
        {
            if (!present.TryGetProperty(path.Name, out var operations))
            {
                found.Add($"{path.Name}: the path is gone");
                continue;
            }

            foreach (var operation in path.Value.EnumerateObject())
            {
                var place = $"{operation.Name.ToUpperInvariant()} {path.Name}";
                if (operations.TryGetProperty(operation.Name, out var current))
                {
                    CompareParameters(operation.Value, current, place);
                    CompareBody(operation.Value, current, place);
                    CompareResponses(operation.Value, current, place);
                }
                else
                {
                    found.Add($"{place}: the operation is gone");
                }
            }
        }
    }

    private void CompareParameters(JsonElement old, JsonElement current, string place)
    {
        var known = ParametersOf(old);
        var present = ParametersOf(current);
        foreach (var (name, parameter) in known)
        {
            if (present.TryGetValue(name, out var now))
            {
                CompareSchemas(parameter.GetProperty("schema"), now.GetProperty("schema"), $"{place}, {name}", isRequest: true);
            }
            else
            {
                found.Add($"{place}, {name}: the parameter is gone");
            }
        }

        foreach (var (name, _) in present.Where(row => IsRequired(row.Value)))
        {
            if (!known.TryGetValue(name, out var earlier) || !IsRequired(earlier))
            {
                found.Add($"{place}, {name}: the parameter is required now");
            }
        }
    }

    private void CompareBody(JsonElement old, JsonElement current, string place)
    {
        place += ", request";
        var hadBody = old.TryGetProperty("requestBody", out var earlier);
        var hasBody = current.TryGetProperty("requestBody", out var now);
        if (hasBody && IsRequired(now) && !(hadBody && IsRequired(earlier)))
        {
            found.Add($"{place}: the body is required now");
        }

        if (hadBody && hasBody)
        {
            CompareContent(earlier, now, place, isRequest: true);
        }
        else if (hadBody)
        {
            found.Add($"{place}: the body is gone");
        }
    }

    private void CompareResponses(JsonElement old, JsonElement current, string place)
    {
        var present = current.GetProperty("responses");
        foreach (var response in old.GetProperty("responses").EnumerateObject())
        {
            if (present.TryGetProperty(response.Name, out var now))
            {
                CompareContent(response.Value, now, $"{place}, response {response.Name}", isRequest: false);
            }
            else
            {
                found.Add($"{place}, response {response.Name}: the response is gone");
            }
        }
    }

    private void CompareContent(JsonElement old, JsonElement current, string place, bool isRequest)
    {
        if (!old.TryGetProperty("content", out var known))
        {
            return;
        }

        foreach (var content in known.EnumerateObject())
        {
            if (!current.TryGetProperty("content", out var present) || !present.TryGetProperty(content.Name, out var now))
            {
                found.Add($"{place}: {content.Name} is gone");
            }
            else if (content.Value.TryGetProperty("schema", out var earlier))
            {
                CompareSchemas(earlier, now.GetProperty("schema"), place, isRequest);
            }
        }
    }

    private void CompareSchemas(JsonElement old, JsonElement current, string place, bool isRequest)
    {
        var (earlier, earlierType, earlierName) = Resolve(before, old);
        var (now, type, name) = Resolve(after, current);
        if (earlierType != type)
        {
            found.Add($"{place}: the type changed from {earlierType} to {type}");
            return;
        }

        // A named record is compared once for each direction. That also ends the records that contain themselves.
        if (earlierName is not null && name is not null)
        {
            if (!compared.Add((earlierName, name, isRequest)))
            {
                return;
            }

            place += $", {earlierName}";
        }

        CompareValues(earlier, now, place);
        CompareFields(earlier, now, place, isRequest);
        foreach (var nested in Nested)
        {
            if (earlier.TryGetProperty(nested, out var part) && part.ValueKind == JsonValueKind.Object)
            {
                if (now.TryGetProperty(nested, out var present) && present.ValueKind == JsonValueKind.Object)
                {
                    CompareSchemas(part, present, $"{place}[]", isRequest);
                }
                else
                {
                    found.Add($"{place}[]: the type is gone");
                }
            }
        }
    }

    private void CompareValues(JsonElement old, JsonElement current, string place)
    {
        var present = ValuesOf(current);
        if (present.Count == 0)
        {
            return;
        }

        var known = ValuesOf(old);
        if (known.Count == 0)
        {
            found.Add($"{place}: only {string.Join(", ", present)} are allowed now");
        }

        found.AddRange(known.Except(present).Select(value => $"{place}: the value {value} is gone"));
    }

    private void CompareFields(JsonElement old, JsonElement current, string place, bool isRequest)
    {
        var known = FieldsOf(old);
        var present = FieldsOf(current);
        var (wasRequired, isRequired) = (RequiredOf(old), RequiredOf(current));
        foreach (var (name, field) in known)
        {
            if (!present.TryGetValue(name, out var now))
            {
                found.Add($"{place}.{name}: the field is gone");
                continue;
            }

            CompareSchemas(field, now, $"{place}.{name}", isRequest);
            if (!isRequest && wasRequired.Contains(name) && !isRequired.Contains(name))
            {
                found.Add($"{place}.{name}: the field can be missing now");
            }
        }

        if (isRequest)
        {
            found.AddRange(isRequired.Except(wasRequired).Select(name => $"{place}.{name}: the field is required now"));
        }
    }

    /// <summary>Follows the references and the choice between nothing and a record, and names the type that is left.</summary>
    private static (JsonElement Schema, string Type, string? Name) Resolve(JsonElement document, JsonElement schema)
    {
        var isNullable = false;
        string? name = null;
        while (true)
        {
            if (schema.TryGetProperty("$ref", out var reference))
            {
                name = reference.GetString()!.Split('/')[^1];
                schema = document.GetProperty("components").GetProperty("schemas").GetProperty(name);
                continue;
            }

            if (schema.TryGetProperty("oneOf", out var choices))
            {
                var records = choices.EnumerateArray().Where(choice => !IsNull(choice)).ToList();
                if (records.Count == 1)
                {
                    isNullable |= records.Count < choices.GetArrayLength();
                    schema = records[0];
                    continue;
                }
            }

            return (schema, TypeOf(schema, isNullable), name);
        }
    }

    private static string TypeOf(JsonElement schema, bool isNullable)
    {
        // The contract has none of these today. Until it does, any difference counts as another type.
        foreach (var combined in new[] { "oneOf", "anyOf", "allOf" })
        {
            if (schema.TryGetProperty(combined, out var parts))
            {
                return $"{combined} {parts.GetRawText()}";
            }
        }

        var names = !schema.TryGetProperty("type", out var type) ? [schema.TryGetProperty("enum", out _) ? "enum" : "any"]
            : type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(name => name.GetString()!)
            : [type.GetString()!];
        var all = isNullable ? names.Append("null") : names;
        var text = string.Join(" or ", all.Distinct().Order(StringComparer.Ordinal));
        return schema.TryGetProperty("format", out var format) ? $"{text} ({format.GetString()})" : text;
    }

    private static bool IsNull(JsonElement schema) =>
        schema.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "null";

    private static bool IsRequired(JsonElement element) =>
        element.TryGetProperty("required", out var required) && required.GetBoolean();

    private static Dictionary<string, JsonElement> ParametersOf(JsonElement operation) =>
        operation.TryGetProperty("parameters", out var parameters)
            ? parameters.EnumerateArray().ToDictionary(
                row => $"{row.GetProperty("in").GetString()} parameter {row.GetProperty("name").GetString()}")
            : [];

    private static Dictionary<string, JsonElement> FieldsOf(JsonElement schema) =>
        schema.TryGetProperty("properties", out var fields)
            ? fields.EnumerateObject().ToDictionary(field => field.Name, field => field.Value)
            : [];

    private static HashSet<string> RequiredOf(JsonElement schema) => schema.TryGetProperty("required", out var names)
        ? [.. names.EnumerateArray().Select(name => name.GetString()!)]
        : [];

    private static List<string> ValuesOf(JsonElement schema) => schema.TryGetProperty("enum", out var values)
        ? [.. values.EnumerateArray().Select(value => value.ToString() is { Length: > 0 } text ? text : "null")]
        : [];
}
