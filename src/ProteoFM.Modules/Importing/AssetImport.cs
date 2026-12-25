using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Importing;

/// <summary>Imports assets with the values of their attributes.</summary>
internal sealed class AssetImport(ProteoDbContext context, AssetService assets) : IImportRules
{
    private const string DateFormat = "yyyy-MM-dd";

    public async Task<ImportPlan> CheckAsync(
        ActiveSession active, Facility site, IReadOnlyList<CheckedRow> rows, CancellationToken cancellationToken)
    {
        CheckedRow.RefuseRepeats(rows, ImportFields.Code, code => code);
        var codes = ValuesOf(rows, ImportFields.Code);
        var taken = await context.Assets.Where(row => codes.Contains(row.Code)).Select(row => row.Code)
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken);
        foreach (var row in rows.Where(row => row.Status == ImportRowStatus.New))
        {
            if (row[ImportFields.Code] is { } code && taken.Contains(code))
            {
                row.Skip(ImportFields.Code, "asset.code_taken");
            }
        }

        // A skipped row keeps only its code until the confirmation, so nothing else of it may count.
        var open = rows.Where(row => row.Status == ImportRowStatus.New).ToList();
        var locationCodes = ValuesOf(open, ImportFields.LocationCode);
        var places = await context.Locations.AsNoTracking()
            .Where(row => row.FacilityId == site.Id && locationCodes.Contains(row.Code))
            .ToDictionaryAsync(row => row.Code, StringComparer.Ordinal, cancellationToken);
        var categoryCodes = ValuesOf(open, ImportFields.CategoryCode);
        var categories = await context.AssetCategories.AsNoTracking()
            .Where(row => categoryCodes.Contains(row.Code) && row.IsActive)
            .ToDictionaryAsync(row => row.Code, StringComparer.Ordinal, cancellationToken);
        var categoryIds = categories.Values.Select(row => row.Id).ToArray();
        var definitions = (await context.AttributeDefinitions.AsNoTracking()
            .Where(row => categoryIds.Contains(row.CategoryId) && row.IsActive).ToListAsync(cancellationToken))
            .ToLookup(row => row.CategoryId);

        var sources = new List<string> { ImportPlan.Source(site) };
        var added = new List<(int Position, Guid Id, NewAsset Input)>();
        foreach (var row in open)
        {
            Guid? locationId = null;
            if (row[ImportFields.LocationCode] is not { } locationCode)
            {
                row.Refuse(ImportFields.LocationCode, "required");
            }
            else if (places.TryGetValue(locationCode, out var place))
            {
                locationId = place.Id;
                sources.Add(ImportPlan.Source("location", place.Id, place.Version));
                if (!place.IsActive)
                {
                    row.Refuse(ImportFields.LocationCode, "location.inactive");
                }
            }
            else if (locationCode != site.Code)
            {
                row.Refuse(ImportFields.LocationCode, "import.location_missing");
            }

            AssetCategory? category = null;
            if (row[ImportFields.CategoryCode] is not { } categoryCode)
            {
                row.Refuse(ImportFields.CategoryCode, "required");
            }
            else if (categories.TryGetValue(categoryCode, out category))
            {
                sources.Add(ImportPlan.Source("category", category.Id, category.Version));
            }
            else
            {
                row.Refuse(ImportFields.CategoryCode, "import.category_missing");
            }

            var input = new NewAsset
            {
                Code = row[ImportFields.Code] ?? string.Empty,
                Name = row[ImportFields.Name] ?? string.Empty,
                FacilityId = site.Id,
                LocationId = locationId,
                CategoryId = category?.Id ?? Guid.Empty,
                Criticality = row.ReadName<Criticality>(ImportFields.Criticality) ?? default,
                SerialNumber = row[ImportFields.SerialNumber],
                Brand = row[ImportFields.Brand],
                Model = row[ImportFields.Model],
                InstalledOn = ReadDate(row, ImportFields.InstalledOn),
                WarrantyStartsOn = ReadDate(row, ImportFields.WarrantyStartsOn),
                WarrantyEndsOn = ReadDate(row, ImportFields.WarrantyEndsOn),
                Attributes = category is null ? [] : ReadAttributes(row, [.. definitions[category.Id]]),
            };
            row.Refuse(AssetService.Check(input));
            added.Add((row.Position, Guid.CreateVersion7(), input));
        }

        // The file has no units and shows no types, so a change of one of them needs another look.
        sources.AddRange(definitions.SelectMany(group => group)
            .Select(definition => $"attribute:{definition.Id}:{definition.Type}:{definition.Unit}"));
        return new ImportPlan(sources, async token =>
        {
            await assets.AddAsync(active, [.. added.Select(asset => (asset.Id, asset.Input))], token);
            return added.ToDictionary(asset => asset.Position, asset => asset.Id);
        });
    }

    private static string[] ValuesOf(IEnumerable<CheckedRow> rows, string field) =>
        [.. rows.Select(row => row[field]).OfType<string>().Distinct()];

    private static DateOnly? ReadDate(CheckedRow row, string field)
    {
        if (row[field] is not { } text)
        {
            return null;
        }

        if (DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        row.Refuse(field, "import.wrong_date");
        return null;
    }

    /// <summary>A file has no units, so a value stands for the unit of its attribute.</summary>
    private static List<AttributeValue> ReadAttributes(CheckedRow row, List<AttributeDefinition> definitions)
    {
        var values = new List<AttributeValue>();
        var columns = definitions.ToDictionary(
            definition => definition.Id, definition => ImportFields.AttributePrefix + definition.Key);
        foreach (var (field, value) in row.Data.Where(
            cell => cell.Field.StartsWith(ImportFields.AttributePrefix, StringComparison.Ordinal)))
        {
            if (definitions.Find(definition => columns[definition.Id] == field) is { } found)
            {
                values.Add(new AttributeValue(found.Id, value, found.Unit));
            }
            else
            {
                row.Refuse(field, "not_supported");
            }
        }

        foreach (var error in AttributeValues.Validate(definitions, values))
        {
            row.Refuse(columns[error.DefinitionId], error.Code);
        }

        return values;
    }
}
