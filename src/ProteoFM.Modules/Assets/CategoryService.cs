using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assets;

public sealed record NewCategory(string Code, string Name);

public sealed record CategoryChange(int Version, string Code, string Name);

/// <param name="Key">Names the attribute for good: small letters, digits and `_`, beginning with a letter.</param>
/// <param name="Group">Where the attribute stands on the card of an asset.</param>
/// <param name="Label">What people read.</param>
/// <param name="Type">Cannot change while assets have a value.</param>
/// <param name="Unit">Only for numbers. Cannot change while assets have a value.</param>
/// <param name="Options">Only for choices, at least one.</param>
/// <param name="IsRequired">Whether an asset needs a value.</param>
public sealed record AttributeInput(
    string Key, [property: JsonRequired] AttributeGroup Group, string Label,
    [property: JsonRequired] AttributeType Type, string? Unit = null,
    IReadOnlyList<string>? Options = null, bool IsRequired = false);

/// <param name="Version">The version of the category.</param>
/// <param name="Attributes">The complete list in its order. An attribute that is missing here is removed.</param>
public sealed record AttributeSelection(int Version, IReadOnlyList<AttributeInput> Attributes);

/// <param name="Id">The attribute.</param>
/// <param name="Key">Names the attribute for good.</param>
/// <param name="Group">Where the attribute stands on the card of an asset.</param>
/// <param name="Label">What people read.</param>
/// <param name="Type">The kind of value.</param>
/// <param name="Unit">Only for numbers.</param>
/// <param name="Options">Only for choices.</param>
/// <param name="IsRequired">Whether an asset needs a value.</param>
/// <param name="IsActive">False when it was removed while assets still have a value.</param>
public sealed record AttributeItem(
    Guid Id, string Key, AttributeGroup Group, string Label, AttributeType Type, string? Unit,
    IReadOnlyList<string> Options, bool IsRequired, bool IsActive);

/// <param name="Id">The category.</param>
/// <param name="Code">Unique in the organization.</param>
/// <param name="Name">The name.</param>
/// <param name="Attributes">The active ones in their order, then the inactive ones.</param>
/// <param name="IsActive">An inactive category takes no new assets.</param>
/// <param name="Version">Has to come back with the next change.</param>
/// <param name="IsSample">True for a record that came with the samples of a trial.</param>
public sealed record CategoryItem(
    Guid Id, string Code, string Name, IReadOnlyList<AttributeItem> Attributes, bool IsActive, int Version,
    bool IsSample);

/// <summary>The categories of an organization. No change here ever deletes a value of an asset.</summary>
public sealed partial class CategoryService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const int MostAttributes = 100;
    private const int MostOptions = 100;
    private const string Subject = "asset_category";
    private const string CodeTaken = "category.code_taken";

    public Task<Page<CategoryItem>> ListAsync(
        ActiveSession active, string? search, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (_, token) =>
        {
            var rows = context.AssetCategories.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(row.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<CategoryItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<CategoryItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (_, token) =>
        {
            var category = await context.AssetCategories.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw NotFound();
            return (await DescribeAsync([category], token))[0];
        }, cancellationToken);

    public Task<CategoryItem> CreateAsync(
        ActiveSession active, NewCategory request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Code, request.Name);
        return WriteAsync(active, key, collection, _ =>
        {
            var category = new AssetCategory
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Code = request.Code.Trim(),
                Name = request.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(category);
            events.Audit("asset_category.created", Subject, category.Id, active.UserId);
            return Task.FromResult(category);
        }, cancellationToken);
    }

    public Task<CategoryItem> UpdateAsync(
        ActiveSession active, Guid id, CategoryChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Code, change.Name);
        return WriteAsync(active, key, collection, async token =>
        {
            var category = await FindAsync(id, change.Version, token);
            category.Code = change.Code.Trim();
            category.Name = change.Name.Trim();
            category.Version++;
            events.Audit("asset_category.updated", Subject, id, active.UserId);
            return category;
        }, cancellationToken);
    }

    public Task<CategoryItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var category = await FindAsync(id, version, token);
            if (category.IsActive != isActive)
            {
                category.IsActive = isActive;
                category.Version++;
                events.Audit(
                    isActive ? "asset_category.activated" : "asset_category.deactivated", Subject, id, active.UserId);
            }

            return category;
        }, cancellationToken);
    }

    /// <summary>
    /// Compares the attributes by their keys. One that is missing is deleted, or becomes inactive when assets have a
    /// value. One that comes back is the same attribute again, with its values.
    /// </summary>
    public Task<CategoryItem> ReplaceAttributesAsync(
        ActiveSession active, Guid id, AttributeSelection selection, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(selection);
        var wanted = Read(selection.Attributes);
        return WriteAsync(active, key, collection, async token =>
        {
            var category = await FindAsync(id, selection.Version, token);
            var present = await context.AttributeDefinitions.Where(row => row.CategoryId == id)
                .ToDictionaryAsync(row => row.Key, token);
            var used = await context.AttributeDefinitions
                .Where(row => row.CategoryId == id && context.AssetAttributeValues.Any(value => value.DefinitionId == row.Id))
                .Select(row => row.Id).ToHashSetAsync(token);
            foreach (var (input, position) in wanted.Select((input, position) => (input, position)))
            {
                if (!present.Remove(input.Key, out var definition))
                {
                    definition = new AttributeDefinition
                    {
                        Id = Guid.CreateVersion7(),
                        TenantId = active.TenantId,
                        CategoryId = id,
                        Key = input.Key,
                    };
                    context.Add(definition);
                }
                else if (used.Contains(definition.Id) && (definition.Type != input.Type || definition.Unit != input.Unit))
                {
                    throw new RejectedException(RejectionKind.Conflict, "category.attribute_in_use");
                }

                Apply(definition, input, position);
            }

            foreach (var removed in present.Values)
            {
                if (used.Contains(removed.Id))
                {
                    removed.IsActive = false;
                }
                else
                {
                    context.Remove(removed);
                }
            }

            category.Version++;
            events.Audit(
                "asset_category.attributes_changed", Subject, id, active.UserId,
                new { Attributes = wanted.Select(input => input.Key), Removed = present.Keys });
            return category;
        }, cancellationToken);
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static void Validate(string? code, string? name)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("code", code, Lengths.Code);
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>Checks the attributes and returns them without spaces around the texts.</summary>
    private static List<AttributeInput> Read(IReadOnlyList<AttributeInput>? attributes)
    {
        if (attributes is null || attributes.Count > MostAttributes || attributes.Any(input => input is null))
        {
            throw FieldChecks.NotSupported("attributes");
        }

        var errors = new Dictionary<string, string[]>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var read = new List<AttributeInput>();
        foreach (var (input, index) in attributes.Select((input, index) => (input, index)))
        {
            var clean = input with
            {
                Label = input.Label?.Trim() ?? string.Empty,
                Unit = string.IsNullOrWhiteSpace(input.Unit) ? null : input.Unit.Trim(),
                Options = [.. (input.Options ?? []).Select(option => option?.Trim() ?? string.Empty)],
            };
            read.Add(clean);
            var field = $"attributes[{index}]";
            errors.CheckText($"{field}.key", clean.Key, Lengths.Code);
            errors.CheckText($"{field}.label", clean.Label, Lengths.Name);
            if (!string.IsNullOrWhiteSpace(clean.Key) && (!KeyPattern().IsMatch(clean.Key) || !seen.Add(clean.Key)))
            {
                errors[$"{field}.key"] = ["not_supported"];
            }

            if (clean.Unit is { } unit && (clean.Type != AttributeType.Number || unit.Length > Lengths.Code || !FieldChecks.CanBeStored(unit)))
            {
                errors[$"{field}.unit"] = ["not_supported"];
            }

            if (!AreOptionsUsable(clean.Type, clean.Options))
            {
                errors[$"{field}.options"] = ["not_supported"];
            }
        }

        RejectedException.ThrowIfAny(errors);
        return read;
    }

    private static bool AreOptionsUsable(AttributeType type, IReadOnlyList<string> options) =>
        type != AttributeType.Choice
            ? options.Count == 0
            : options.Count is > 0 and <= MostOptions
                && options.All(option => option.Length is > 0 and <= Lengths.Name && FieldChecks.CanBeStored(option))
                && options.Distinct(StringComparer.Ordinal).Count() == options.Count;

    private static void Apply(AttributeDefinition definition, AttributeInput input, int position)
    {
        definition.Group = input.Group;
        definition.Label = input.Label;
        definition.Type = input.Type;
        definition.Unit = input.Unit;
        definition.Options = input.Options ?? [];
        definition.IsRequired = input.IsRequired;
        definition.Position = position;
        definition.IsActive = true;
    }

    /// <summary>
    /// Every change waits for the lock of the organization and checks the right again. Changes of assets take the same
    /// lock, so no value appears while its attribute is being removed.
    /// </summary>
    private Task<CategoryItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<AssetCategory>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageCategories, token);
            var category = await change(token);
            idempotency.Complete(key, $"{collection}/{category.Id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return (await DescribeAsync([category], token))[0];
        }, cancellationToken);

    private async Task<AssetCategory> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var category = await context.AssetCategories.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw NotFound();
        return category.Version == version
            ? category
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }

    private async Task<List<CategoryItem>> DescribeAsync(List<AssetCategory> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var attributes = (await context.AttributeDefinitions.AsNoTracking().Where(row => ids.Contains(row.CategoryId))
                .OrderByDescending(row => row.IsActive).ThenBy(row => row.Position).ThenBy(row => row.Id)
                .ToListAsync(cancellationToken))
            .ToLookup(row => row.CategoryId);
        return [.. rows.Select(row => new CategoryItem(
            row.Id, row.Code, row.Name,
            [.. attributes[row.Id].Select(item => new AttributeItem(
                item.Id, item.Key, item.Group, item.Label, item.Type, item.Unit, item.Options, item.IsRequired,
                item.IsActive))],
            row.IsActive, row.Version, row.SampleSetId != null))];
    }
}
