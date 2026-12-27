using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assets;

/// <summary>What a person enters for an asset.</summary>
public abstract record AssetInput
{
    /// <summary>Unique in the organization.</summary>
    public required string Code { get; init; }

    public required string Name { get; init; }

    public required Guid CategoryId { get; init; }

    public string? Brand { get; init; }

    public string? Model { get; init; }

    public string? SerialNumber { get; init; }

    /// <summary>A building, floor or area of the facility. Null means directly in the facility.</summary>
    public Guid? LocationId { get; init; }

    /// <summary>The asset of the same facility that this one is a part of.</summary>
    public Guid? ParentId { get; init; }

    public required Criticality Criticality { get; init; }

    public DateOnly? InstalledOn { get; init; }

    public DateOnly? WarrantyStartsOn { get; init; }

    /// <summary>Not before the start.</summary>
    public DateOnly? WarrantyEndsOn { get; init; }

    public Guid? DepartmentId { get; init; }

    /// <summary>A membership with a role at the facility, like the maintainer and the inspector.</summary>
    public Guid? ResponsibleId { get; init; }

    public Guid? MaintainerId { get; init; }

    public Guid? InspectorId { get; init; }

    /// <summary>The values for the category. An attribute that is missing here loses its value.</summary>
    public IReadOnlyList<AttributeValue> Attributes { get; init; } = [];
}

public sealed record NewAsset : AssetInput
{
    /// <summary>Cannot change later.</summary>
    public required Guid FacilityId { get; init; }

    /// <summary>The asset whose card was the template. It only goes into the history.</summary>
    public Guid? CopyOf { get; init; }
}

public sealed record AssetChange : AssetInput
{
    public required int Version { get; init; }
}

public sealed record OperatingStatusChange
{
    public required int Version { get; init; }

    public required OperatingStatus Status { get; init; }

    /// <summary>When it began. Without it a new state begins now.</summary>
    public DateTimeOffset? Since { get; init; }

    /// <summary>How the person knows it.</summary>
    public OperatingStatusSource? Source { get; init; }

    public string? Reason { get; init; }
}

/// <summary>Changes assets. Writes in one organization wait for each other, so the tree stays a tree.</summary>
public sealed class AssetService(
    ProteoDbContext context, OrganizationAccess access, AssetReader reader, AssetLife life,
    PersonDirectory people, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const string CodeTaken = "asset.code_taken";

    public Task<AssetDetails> CreateAsync(
        ActiveSession active, NewAsset request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            if (!scope.Includes(request.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            if (!await context.Facilities.AnyAsync(row => row.Id == request.FacilityId && row.IsActive, token))
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            var original = request.CopyOf is { } copyOf
                ? await FindVisibleAsync(scope, copyOf, token) ?? throw FieldChecks.NotSupported("copyOf")
                : null;

            var asset = new Asset
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                CreatedAt = clock.GetUtcNow(),
            };
            await ApplyAsync(active, asset, original, request, token);
            context.Add(asset);
            life.RecordCard(asset, AssetLife.Card.Empty, active.UserId);
            events.Audit("asset.created", AssetReader.Subject, asset.Id, active.UserId, new { request.CopyOf });
            return asset;
        }, cancellationToken);
    }

    /// <summary>
    /// Adds assets with the rules of a single one, inside the work of the caller, who also saves. They have no people,
    /// no department and no asset above them.
    /// </summary>
    internal async Task AddAsync(
        ActiveSession active, IReadOnlyList<(Guid Id, NewAsset Input)> items, CancellationToken cancellationToken)
    {
        var scope = await access.LockAsync(active, Permission.ManageAssets, cancellationToken);
        var facilityIds = items.Select(item => item.Input.FacilityId).Distinct().ToArray();
        if (!facilityIds.All(scope.Includes))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }

        var facilities = await context.Facilities.Where(row => facilityIds.Contains(row.Id) && row.IsActive)
            .Select(row => row.Id).ToHashSetAsync(cancellationToken);
        var categoryIds = items.Select(item => item.Input.CategoryId).Distinct().ToArray();
        var categories = await context.AssetCategories.Where(row => categoryIds.Contains(row.Id) && row.IsActive)
            .Select(row => row.Id).ToHashSetAsync(cancellationToken);
        var definitions = (await context.AttributeDefinitions.AsNoTracking()
            .Where(row => categoryIds.Contains(row.CategoryId) && row.IsActive).ToListAsync(cancellationToken))
            .ToLookup(row => row.CategoryId);
        var locationIds = items.Select(item => item.Input.LocationId).OfType<Guid>().Distinct().ToArray();
        var places = await context.Locations.Where(row => locationIds.Contains(row.Id) && row.IsActive)
            .ToDictionaryAsync(row => row.Id, row => row.FacilityId, cancellationToken);
        var now = clock.GetUtcNow();
        foreach (var (id, input) in items)
        {
            Validate(input);
            if (input is not
                {
                    ParentId: null, DepartmentId: null, ResponsibleId: null, MaintainerId: null,
                    InspectorId: null, CopyOf: null
                })
            {
                throw new ArgumentException("These assets stand alone.", nameof(items));
            }

            if (!facilities.Contains(input.FacilityId))
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            if (!categories.Contains(input.CategoryId))
            {
                throw FieldChecks.NotSupported("categoryId");
            }

            if (input.LocationId is { } locationId && places.GetValueOrDefault(locationId) != input.FacilityId)
            {
                throw FieldChecks.NotSupported("locationId");
            }

            CheckValues([.. definitions[input.CategoryId]], input);
            var asset = new Asset
            {
                Id = id,
                TenantId = active.TenantId,
                FacilityId = input.FacilityId,
                CreatedAt = now,
            };
            Copy(input, asset);
            context.Add(asset);
            life.RecordCard(asset, AssetLife.Card.Empty, active.UserId);
            context.AddRange(Entered(input).Select(value => NewValue(asset, value)));
            events.Audit("asset.created", AssetReader.Subject, id, active.UserId, new { input.CopyOf });
        }
    }

    /// <summary>Replaces the card. Values that do not belong to the category stay as they are.</summary>
    public Task<AssetDetails> UpdateAsync(
        ActiveSession active, Guid id, AssetChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            var asset = await FindAsync(scope, id, change.Version, token);
            var oldCategoryId = asset.CategoryId;
            var before = AssetLife.Card.Of(asset);
            await ApplyAsync(active, asset, asset, change, token);
            life.RecordCard(asset, before, active.UserId);
            asset.Version++;
            events.Audit(
                "asset.updated", AssetReader.Subject, id, active.UserId,
                new { OldCategoryId = oldCategoryId, change.CategoryId, asset.Version });
            return asset;
        }, cancellationToken);
    }

    public Task<AssetDetails> SetOperatingStatusAsync(
        ActiveSession active, Guid id, OperatingStatusChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            var asset = await FindAsync(scope, id, change.Version, token);
            if (!asset.IsActive)
            {
                throw new RejectedException(RejectionKind.Conflict, "asset.inactive");
            }

            var present = StateOf(asset);
            var next = StateAfter(present, change);
            if (next != present)
            {
                events.Audit(
                    "asset.status_changed", AssetReader.Subject, id, active.UserId,
                    new
                    {
                        Old = present.Status.ToString(),
                        New = next.Status.ToString(),
                        next.Since,
                        Source = next.Source?.ToString(),
                    });
                (asset.OperatingStatus, asset.OperatingStatusSince, asset.OperatingStatusSource,
                    asset.OperatingStatusReason) = (next.Status, next.Since, next.Source, next.Reason);
                asset.Version++;
            }

            return asset;
        }, cancellationToken);
    }

    /// <summary>Takes an asset out of use. Its active parts have to go first.</summary>
    public Task<AssetDetails> DeactivateAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            var asset = await FindAsync(scope, id, version, token);
            if (await context.Assets.AnyAsync(row => row.ParentId == id && row.IsActive, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "asset.has_children");
            }

            if (asset.IsActive)
            {
                asset.IsActive = false;
                asset.Version++;
                await life.RecordNowAsync(asset, AssetEventKind.Retirement, active.UserId, null, token);
                events.Audit(AssetReader.Deactivated, AssetReader.Subject, id, active.UserId);
            }

            return asset;
        }, cancellationToken);
    }

    private static OperatingState StateOf(Asset asset) => new(
        asset.OperatingStatus, asset.OperatingStatusSince, asset.OperatingStatusSource, asset.OperatingStatusReason);

    /// <summary>
    /// A new state says everything new. The same state keeps what the request leaves out. A state that nobody follows
    /// has no beginning, no source and no reason.
    /// </summary>
    private OperatingState StateAfter(OperatingState present, OperatingStatusChange change)
    {
        if (change.Status == OperatingStatus.NotTracked)
        {
            return new OperatingState(OperatingStatus.NotTracked, null, null, null);
        }

        var since = change.Since is { } moment ? DatabaseClock.ToStored(moment) : (DateTimeOffset?)null;
        var reason = string.IsNullOrWhiteSpace(change.Reason) ? null : change.Reason.Trim();
        return change.Status == present.Status
            ? present with
            {
                Since = since ?? present.Since,
                Source = change.Source ?? present.Source,
                Reason = reason ?? present.Reason,
            }
            : new OperatingState(change.Status, since ?? clock.GetUtcNow(), change.Source, reason);
    }

    private void Validate(OperatingStatusChange change)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("reason", change.Reason, Lengths.Reason);
        if (change.Since > clock.GetUtcNow())
        {
            errors["since"] = ["invalid"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static void Validate(AssetInput input) => RejectedException.ThrowIfAny(Check(input));

    /// <summary>The fields that nobody can store, whatever else is in the organization.</summary>
    internal static Dictionary<string, string[]> Check(AssetInput input)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("code", input.Code, Lengths.Code);
        errors.CheckText("name", input.Name, Lengths.Name);
        foreach (var (field, text) in new[]
        {
            ("brand", input.Brand), ("model", input.Model), ("serialNumber", input.SerialNumber),
        })
        {
            errors.CheckOptionalText(field, text, Lengths.Name);
        }

        if (input.WarrantyEndsOn < input.WarrantyStartsOn)
        {
            errors["warrantyEndsOn"] = ["asset.warranty_range"];
        }

        if (input.Attributes is null || input.Attributes.Any(value => value is null))
        {
            errors["attributes"] = ["not_supported"];
        }

        return errors;
    }

    private static void CheckValues(IReadOnlyCollection<AttributeDefinition> definitions, AssetInput input) =>
        RejectedException.ThrowIfAny(AttributeValues.Validate(definitions, input.Attributes)
            .ToDictionary(error => $"attributes.{error.DefinitionId}", error => new[] { error.Code }));

    private static IEnumerable<AttributeValue> Entered(AssetInput input) =>
        input.Attributes.Where(value => !string.IsNullOrWhiteSpace(value.Value));

    private static AssetAttributeValue NewValue(Asset asset, AttributeValue value) => new()
    {
        TenantId = asset.TenantId,
        AssetId = asset.Id,
        DefinitionId = value.DefinitionId,
        Value = value.Value!,
    };

    private static void Copy(AssetInput input, Asset asset)
    {
        asset.Code = input.Code.Trim();
        asset.Name = input.Name.Trim();
        asset.CategoryId = input.CategoryId;
        asset.Brand = Clean(input.Brand);
        asset.Model = Clean(input.Model);
        asset.SerialNumber = Clean(input.SerialNumber);
        asset.LocationId = input.LocationId;
        asset.ParentId = input.ParentId;
        asset.Criticality = input.Criticality;
        asset.InstalledOn = input.InstalledOn;
        asset.WarrantyStartsOn = input.WarrantyStartsOn;
        asset.WarrantyEndsOn = input.WarrantyEndsOn;
        asset.DepartmentId = input.DepartmentId;
        asset.ResponsibleId = input.ResponsibleId;
        asset.MaintainerId = input.MaintainerId;
        asset.InspectorId = input.InspectorId;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private Task<AssetDetails> WriteAsync(
        ActiveSession active, WriteKey? key, string collection,
        Func<AccessScope, CancellationToken, Task<Asset>> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageAssets, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageAssets, token);
            var asset = await change(scope, token);
            idempotency.Complete(key, $"{collection}/{asset.Id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return await reader.DescribeAsync(asset, token);
        }, cancellationToken);

    private async Task<Asset?> FindVisibleAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        await context.Assets.SingleOrDefaultAsync(row => row.Id == id, cancellationToken) is { } asset
            && scope.Includes(asset.FacilityId) ? asset : null;

    private async Task<Asset> FindAsync(AccessScope scope, Guid id, int version, CancellationToken cancellationToken)
    {
        var asset = await FindVisibleAsync(scope, id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return asset.Version == version
            ? asset
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }

    /// <param name="known">The asset whose people the caller has seen: the present card, or the original of a copy.</param>
    private async Task ApplyAsync(
        ActiveSession active, Asset asset, Asset? known, AssetInput input, CancellationToken cancellationToken)
    {
        await CheckReferencesAsync(asset, input, cancellationToken);
        await CheckPeopleAsync(active, asset.FacilityId, known, input, cancellationToken);
        await StoreValuesAsync(asset, input, cancellationToken);
        Copy(input, asset);
    }

    /// <summary>Something inactive can stay where it is, but cannot be chosen.</summary>
    private async Task CheckReferencesAsync(Asset asset, AssetInput input, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!await context.AssetCategories.AnyAsync(
            row => row.Id == input.CategoryId && (row.IsActive || row.Id == asset.CategoryId), cancellationToken))
        {
            errors["categoryId"] = ["not_supported"];
        }

        if (input.LocationId is { } locationId && !await context.Locations.AnyAsync(
            row => row.Id == locationId && row.FacilityId == asset.FacilityId
                && (row.IsActive || row.Id == asset.LocationId), cancellationToken))
        {
            errors["locationId"] = ["not_supported"];
        }

        if (input.ParentId is { } parentId && !await CanBePartOfAsync(asset, parentId, cancellationToken))
        {
            errors["parentId"] = ["not_supported"];
        }

        if (input.DepartmentId is { } departmentId && !await context.Departments.AnyAsync(
            row => row.Id == departmentId && (row.IsActive || row.Id == asset.DepartmentId), cancellationToken))
        {
            errors["departmentId"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>
    /// The card shows the names of its people. So only someone who may see the members chooses them. Others leave them
    /// as they are, or take them off.
    /// </summary>
    private async Task CheckPeopleAsync(
        ActiveSession active, Guid facilityId, Asset? known, AssetInput input, CancellationToken cancellationToken)
    {
        var grants = await context.ReadGrantsAsync(active.UserId, cancellationToken);
        var canChoose = AccessRules.ScopeOf(grants, Permission.ViewMembers)?.Includes(facilityId) == true;
        var errors = new Dictionary<string, string[]>();
        foreach (var (field, person, present) in new[]
        {
            ("responsibleId", input.ResponsibleId, known?.ResponsibleId),
            ("maintainerId", input.MaintainerId, known?.MaintainerId),
            ("inspectorId", input.InspectorId, known?.InspectorId),
        })
        {
            if (person is not { } id)
            {
                continue;
            }

            if (!canChoose && id != present)
            {
                // Says nothing about the person, not even whether there is one.
                errors[field] = ["not_supported"];
            }
            else if (!await people.WorkInAsync([id], facilityId, cancellationToken))
            {
                errors[field] = ["asset.person_scope"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    private async Task<bool> CanBePartOfAsync(Asset asset, Guid parentId, CancellationToken cancellationToken)
    {
        if (!await context.Assets.AnyAsync(
            row => row.Id == parentId && row.FacilityId == asset.FacilityId
                && (row.IsActive || row.Id == asset.ParentId), cancellationToken))
        {
            return false;
        }

        var above = await context.Database.SqlQuery<Guid>(
            $"""
            WITH RECURSIVE up AS (
                SELECT id, parent_id FROM org.assets WHERE id = {parentId}
                UNION ALL
                SELECT asset.id, asset.parent_id FROM org.assets asset JOIN up ON asset.id = up.parent_id)
            SELECT id AS "Value" FROM up
            """).ToListAsync(cancellationToken);
        return !above.Contains(asset.Id);
    }

    private async Task StoreValuesAsync(Asset asset, AssetInput input, CancellationToken cancellationToken)
    {
        var definitions = await context.AttributeDefinitions
            .Where(row => row.CategoryId == input.CategoryId && row.IsActive).ToListAsync(cancellationToken);
        CheckValues(definitions, input);

        var ids = definitions.Select(definition => definition.Id).ToArray();
        var stored = await context.AssetAttributeValues
            .Where(row => row.AssetId == asset.Id && ids.Contains(row.DefinitionId))
            .ToDictionaryAsync(row => row.DefinitionId, cancellationToken);
        foreach (var value in Entered(input))
        {
            if (stored.Remove(value.DefinitionId, out var row))
            {
                row.Value = value.Value!;
            }
            else
            {
                context.Add(NewValue(asset, value));
            }
        }

        context.RemoveRange(stored.Values);
    }

    private sealed record OperatingState(
        OperatingStatus Status, DateTimeOffset? Since, OperatingStatusSource? Source, string? Reason);
}
