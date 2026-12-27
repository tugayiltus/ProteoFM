using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assets;

/// <param name="Id">The asset.</param>
/// <param name="Code">Unique in the organization.</param>
/// <param name="Name">The name.</param>
/// <param name="CategoryId">The category.</param>
/// <param name="CategoryName">The name of the category.</param>
/// <param name="SerialNumber">The number of the manufacturer.</param>
/// <param name="Criticality">How much depends on it.</param>
/// <param name="OperatingStatus">Whether it works.</param>
/// <param name="Path">The names from the facility down to the place.</param>
/// <param name="IsActive">False when it is out of use.</param>
/// <param name="IsSample">True for a record that came with the samples of a trial.</param>
public sealed record AssetItem(
    Guid Id, string Code, string Name, Guid CategoryId, string CategoryName, string? SerialNumber,
    Criticality Criticality, OperatingStatus OperatingStatus, IReadOnlyList<string> Path, bool IsActive,
    bool IsSample);

/// <summary>All that a person sees who may only name an asset.</summary>
public sealed record AssetName(Guid Id, string Code, string Name, IReadOnlyList<string> Path, bool IsSample);

public sealed record AssetReference(Guid Id, string Code, string Name, bool IsSample);

public sealed record AssetAttributeItem(
    Guid DefinitionId, AttributeGroup Group, string Label, AttributeType Type, string? Unit, string Value);

/// <param name="Id">The asset.</param>
/// <param name="Code">Unique in the organization.</param>
/// <param name="Name">The name.</param>
/// <param name="CategoryId">The category.</param>
/// <param name="CategoryName">The name of the category.</param>
/// <param name="Brand">The manufacturer.</param>
/// <param name="Model">The model.</param>
/// <param name="SerialNumber">The number of the manufacturer.</param>
/// <param name="FacilityId">Changes only through a transfer that both sites accept.</param>
/// <param name="TimeZone">The time zone of the facility, which the times of the asset belong to.</param>
/// <param name="LocationId">Null means directly in the facility.</param>
/// <param name="Path">The names from the facility down to the place.</param>
/// <param name="Parent">The asset that this one is a part of.</param>
/// <param name="Criticality">How much depends on it.</param>
/// <param name="OperatingStatus">Whether it works.</param>
/// <param name="OperatingStatusSince">Since when that is so, or null when nobody said it.</param>
/// <param name="OperatingStatusSource">How it is known, or null when nobody said it.</param>
/// <param name="OperatingStatusReason">Why it is so, if somebody said it.</param>
/// <param name="InstalledOn">A calendar day.</param>
/// <param name="WarrantyStartsOn">A calendar day.</param>
/// <param name="WarrantyEndsOn">A calendar day, the last one of the warranty.</param>
/// <param name="DepartmentId">The department that is responsible.</param>
/// <param name="DepartmentName">The name of the department.</param>
/// <param name="Responsible">Being responsible gives no right to take over work orders.</param>
/// <param name="Maintainer">Who looks after it.</param>
/// <param name="Inspector">Who inspects it.</param>
/// <param name="Attributes">The values that belong to the category.</param>
/// <param name="OtherAttributes">Values of an earlier category or of removed attributes. They are kept.</param>
/// <param name="IsActive">False when it is out of use.</param>
/// <param name="Version">Has to come back with the next change.</param>
/// <param name="IsSample">True for a record that came with the samples of a trial.</param>
public sealed record AssetDetails(
    Guid Id, string Code, string Name, Guid CategoryId, string CategoryName, string? Brand, string? Model,
    string? SerialNumber, Guid FacilityId, string TimeZone, Guid? LocationId, IReadOnlyList<string> Path,
    AssetReference? Parent, Criticality Criticality, OperatingStatus OperatingStatus, DateTimeOffset? OperatingStatusSince,
    OperatingStatusSource? OperatingStatusSource, string? OperatingStatusReason, DateOnly? InstalledOn,
    DateOnly? WarrantyStartsOn,
    DateOnly? WarrantyEndsOn, Guid? DepartmentId, string? DepartmentName, PersonItem? Responsible,
    PersonItem? Maintainer, PersonItem? Inspector, IReadOnlyList<AssetAttributeItem> Attributes,
    IReadOnlyList<AssetAttributeItem> OtherAttributes, bool IsActive, int Version, bool IsSample);

/// <param name="Id">The entry.</param>
/// <param name="Action">What happened, for example `asset.updated`.</param>
/// <param name="ActorName">Who did it, or null when the person is not a member any more.</param>
/// <param name="OccurredAt">When it happened.</param>
public sealed record AssetHistoryItem(Guid Id, string Action, string? ActorName, DateTimeOffset OccurredAt);

/// <param name="LocationId">Keeps the assets of this location and of everything below it.</param>
public sealed record AssetFilter(
    string? Search, Guid? CategoryId, Guid? FacilityId, OperatingStatus? OperatingStatus, Criticality? Criticality,
    bool? Active, Guid? LocationId = null);

/// <summary>Finds assets. Everything here stays inside the facilities that the person may see.</summary>
public sealed class AssetReader(
    ProteoDbContext context, OrganizationAccess access, LocationReader locations, PersonDirectory people)
{
    internal const string Subject = "asset";

    internal const string Deactivated = "asset.deactivated";

    public Task<Page<AssetItem>> ListAsync(
        ActiveSession active, AssetFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var rows = Search(Within(scope), filter.Search).Where(row =>
                (filter.CategoryId == null || row.CategoryId == filter.CategoryId)
                && (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                && (filter.OperatingStatus == null || row.OperatingStatus == filter.OperatingStatus)
                && (filter.Criticality == null || row.Criticality == filter.Criticality)
                && (filter.Active == null || row.IsActive == filter.Active));
            if (filter.LocationId is { } locationId)
            {
                var node = await locations.FindAsync(scope, locationId, token);
                rows = rows.Where(row => row.FacilityId == node.FacilityId);
                if (node.Kind != LocationKind.Facility)
                {
                    var below = await locations.Below(node, token);
                    rows = rows.Where(row =>
                        row.LocationId == node.Id || below.Any(place => place.Id == row.LocationId));
                }
            }

            var found = await Sorted(rows, active.Language).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<AssetItem>(await ToItemsAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Finds active assets by name or code, for people who may see no more than that.</summary>
    public Task<Page<AssetName>> LookupAsync(
        ActiveSession active, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssetNames, async (scope, token) =>
        {
            var rows = Within(scope).Where(row => row.IsActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(row.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await Sorted(rows, active.Language).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var paths = await PathsAsync(found, token);
            return new Page<AssetName>(
                [.. found.Select(row => new AssetName(row.Id, row.Code, row.Name, paths[PlaceOf(row)], row.SampleSetId != null))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<AssetDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ViewAssets,
            async (scope, token) => await DescribeAsync(await FindAsync(scope, id, token), token), cancellationToken);

    /// <summary>The parts directly below an asset.</summary>
    public Task<IReadOnlyList<AssetItem>> ReadChildrenAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var parent = await FindAsync(scope, id, token);
            var children = await Sorted(
                context.Assets.AsNoTracking().Where(row => row.ParentId == parent.Id), active.Language)
                .ToListAsync(token);
            return await ToItemsAsync(children, token);
        }, cancellationToken);

    /// <summary>What happened to an asset, the latest first.</summary>
    public Task<Page<AssetHistoryItem>> ReadHistoryAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await FindAsync(scope, id, token);
            var rows = context.AuditEvents.AsNoTracking()
                .Where(row => row.SubjectType == Subject && row.SubjectId == asset.Id);
            var found = await rows.OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new AssetHistoryItem(
                    row.Id, row.Action,
                    context.MemberProfiles.Where(profile => profile.UserId == row.ActorUserId)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                    row.OccurredAt))
                .ToListAsync(token);
            return new Page<AssetHistoryItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    internal async Task<Asset> FindAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        await Within(scope).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    internal async Task<AssetDetails> DescribeAsync(Asset asset, CancellationToken cancellationToken)
    {
        var category = await context.AssetCategories.Where(row => row.Id == asset.CategoryId)
            .Select(row => row.Name).SingleAsync(cancellationToken);
        var department = await context.Departments.Where(row => row.Id == asset.DepartmentId)
            .Select(row => row.Name).SingleOrDefaultAsync(cancellationToken);
        var zone = await context.Facilities.Where(row => row.Id == asset.FacilityId)
            .Select(row => row.TimeZone).SingleAsync(cancellationToken);
        var parent = await context.Assets.Where(row => row.Id == asset.ParentId)
            .Select(row => new AssetReference(row.Id, row.Code, row.Name, row.SampleSetId != null)).SingleOrDefaultAsync(cancellationToken);
        Guid?[] named = [asset.ResponsibleId, asset.MaintainerId, asset.InspectorId];
        var members = (await people.ReadAsync([.. named.OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(person => person.Id);
        PersonItem? Person(Guid? id) => id is { } known ? members.GetValueOrDefault(known) : null;
        var values = await context.AssetAttributeValues.Where(row => row.AssetId == asset.Id)
            .Join(
                context.AttributeDefinitions, value => value.DefinitionId, definition => definition.Id,
                (value, definition) => new { value.Value, Definition = definition })
            .OrderBy(row => row.Definition.Position).ThenBy(row => row.Definition.Id)
            .AsNoTracking().ToListAsync(cancellationToken);
        var fitting = values.ToLookup(
            row => row.Definition.IsActive && row.Definition.CategoryId == asset.CategoryId,
            row => new AssetAttributeItem(
                row.Definition.Id, row.Definition.Group, row.Definition.Label, row.Definition.Type, row.Definition.Unit,
                row.Value));
        return new AssetDetails(
            asset.Id, asset.Code, asset.Name, asset.CategoryId, category, asset.Brand, asset.Model, asset.SerialNumber,
            asset.FacilityId, zone, asset.LocationId, (await PathsAsync([asset], cancellationToken))[PlaceOf(asset)], parent,
            asset.Criticality, asset.OperatingStatus, asset.OperatingStatusSince, asset.OperatingStatusSource,
            asset.OperatingStatusReason, asset.InstalledOn, asset.WarrantyStartsOn, asset.WarrantyEndsOn,
            asset.DepartmentId, department, Person(asset.ResponsibleId), Person(asset.MaintainerId),
            Person(asset.InspectorId), [.. fitting[true]], [.. fitting[false]], asset.IsActive, asset.Version,
            asset.SampleSetId != null);
    }

    private static Guid PlaceOf(Asset asset) => asset.LocationId ?? asset.FacilityId;

    private static IOrderedQueryable<Asset> Sorted(IQueryable<Asset> rows, string language) =>
        rows.OrderByText(row => row.Name, language).ThenBy(row => row.Code);

    private static IQueryable<Asset> Search(IQueryable<Asset> rows, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return rows;
        }

        var pattern = SearchPattern.Containing(search);
        return rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.SerialNumber!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
    }

    internal IQueryable<Asset> Within(AccessScope scope)
    {
        var rows = context.Assets.AsNoTracking();
        return scope.FacilityIds is { } ids ? rows.Where(row => ids.Contains(row.FacilityId)) : rows;
    }

    private async Task<IReadOnlyList<AssetItem>> ToItemsAsync(List<Asset> rows, CancellationToken cancellationToken)
    {
        var wanted = rows.Select(row => row.CategoryId).Distinct().ToArray();
        var categories = await context.AssetCategories.Where(row => wanted.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var paths = await PathsAsync(rows, cancellationToken);
        return
        [
            .. rows.Select(row => new AssetItem(
                row.Id, row.Code, row.Name, row.CategoryId, categories[row.CategoryId], row.SerialNumber,
                row.Criticality, row.OperatingStatus, paths[PlaceOf(row)], row.IsActive,
                row.SampleSetId != null)),
        ];
    }

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> PathsAsync(
        IEnumerable<Asset> rows, CancellationToken cancellationToken) =>
        (await locations.PathAsync([.. rows.Select(PlaceOf).Distinct()], cancellationToken)).ToDictionary(
            path => path.Key, IReadOnlyList<string> (path) => [.. path.Value.Select(step => step.Name)]);
}
