using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Importing;

/// <summary>The fields that a column can stand for. The templates use the same names as headers.</summary>
public static class ImportFields
{
    public const string Email = "email";
    public const string DisplayName = "displayName";
    public const string FacilityCode = "facilityCode";
    public const string Role = "role";
    public const string Code = "code";
    public const string Name = "name";
    public const string Type = "type";
    public const string ParentCode = "parentCode";
    public const string LocationCode = "locationCode";
    public const string CategoryCode = "categoryCode";
    public const string Criticality = "criticality";
    public const string SerialNumber = "serialNumber";
    public const string Brand = "brand";
    public const string Model = "model";
    public const string InstalledOn = "installedOn";
    public const string WarrantyStartsOn = "warrantyStartsOn";
    public const string WarrantyEndsOn = "warrantyEndsOn";

    /// <summary>Stands before the key of an attribute of the category.</summary>
    public const string AttributePrefix = "attribute.";

    private static readonly string[] People = [Email, DisplayName, FacilityCode, Role];
    private static readonly string[] Locations = [Code, Name, Type, ParentCode];
    private static readonly string[] Assets =
    [
        Code, Name, LocationCode, CategoryCode, Criticality, SerialNumber, Brand, Model, InstalledOn, WarrantyStartsOn,
        WarrantyEndsOn,
    ];

    public static IReadOnlyList<string> Of(ImportKind kind) => kind switch
    {
        ImportKind.People => People,
        ImportKind.Locations => Locations,
        ImportKind.Assets => Assets,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The fields that a file cannot do without. A value can still be missing in a row.</summary>
    public static IReadOnlyList<string> RequiredOf(ImportKind kind) => kind switch
    {
        ImportKind.People => [Email, Role],
        ImportKind.Locations => [Code, Name, Type],
        ImportKind.Assets => [Code, Name, LocationCode, CategoryCode, Criticality],
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The field that tells whether a record exists already.</summary>
    public static string KeyOf(ImportKind kind) => kind == ImportKind.People ? Email : Code;

    /// <summary>The proper spelling of a field, or null when there is none with this name.</summary>
    public static string? Find(ImportKind kind, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Of(kind).FirstOrDefault(field => field.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? (kind == ImportKind.Assets && name.StartsWith(AttributePrefix, StringComparison.OrdinalIgnoreCase)
                && IsKey(name[AttributePrefix.Length..])
                ? AttributePrefix + name[AttributePrefix.Length..]
                : null);
    }

    /// <summary>The name of a field goes into reports, so it holds no other text of the file and is short.</summary>
    private static bool IsKey(string text) =>
        text.Length is > 0 and <= Lengths.Code
        && text.All(sign => char.IsAsciiLetterLower(sign) || char.IsAsciiDigit(sign) || sign == '_');
}
