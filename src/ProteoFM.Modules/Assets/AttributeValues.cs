using System.Globalization;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assets;

/// <param name="DefinitionId">The attribute.</param>
/// <param name="Value">Numbers with a point, dates as `yyyy-MM-dd`, and `true` or `false`.</param>
/// <param name="Unit">The unit that the person saw. It has to be the unit of the attribute.</param>
public sealed record AttributeValue(Guid DefinitionId, string? Value, string? Unit = null);

public sealed record AttributeError(Guid DefinitionId, string Code);

/// <summary>Checks the values of an asset against the attributes of its category.</summary>
public static class AttributeValues
{
    public const int LongestText = 2000;
    private const string NotSupported = "not_supported";

    /// <param name="definitions">The active attributes of the category.</param>
    /// <param name="values">What a person entered.</param>
    public static IReadOnlyList<AttributeError> Validate(
        IReadOnlyCollection<AttributeDefinition> definitions, IReadOnlyCollection<AttributeValue> values)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(values);
        var entered = values.ToLookup(value => value.DefinitionId);
        var errors = definitions
            .Select(definition => (definition.Id, Code: Check(definition, [.. entered[definition.Id]])))
            .Where(result => result.Code is not null)
            .Select(result => new AttributeError(result.Id, result.Code!));
        var known = definitions.Select(definition => definition.Id).ToHashSet();
        return
        [
            .. errors,
            .. entered.Where(group => !known.Contains(group.Key)).Select(group => new AttributeError(group.Key, NotSupported)),
        ];
    }

    private static string? Check(AttributeDefinition definition, AttributeValue[] entered)
    {
        if (entered.Length > 1)
        {
            return NotSupported;
        }

        var value = entered.SingleOrDefault();
        if (string.IsNullOrWhiteSpace(value?.Value))
        {
            return definition.IsRequired ? "required" : null;
        }

        if (value.Unit != definition.Unit)
        {
            return "attribute.unit";
        }

        if (value.Value.Length > LongestText)
        {
            return "too_long";
        }

        return Fits(definition, value.Value) ? null : NotSupported;
    }

    private static bool Fits(AttributeDefinition definition, string value) => definition.Type switch
    {
        AttributeType.Text => FieldChecks.CanBeStored(value),
        AttributeType.Number => decimal.TryParse(
            value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _),
        AttributeType.Boolean => value is "true" or "false",
        AttributeType.Date => DateOnly.TryParseExact(
            value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        AttributeType.Choice => definition.Options.Contains(value, StringComparer.Ordinal),
        _ => false,
    };
}
