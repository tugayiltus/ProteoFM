using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Locations;

/// <param name="IsSample">True for a place that came with the samples of a trial.</param>
public sealed record LocationItem(
    Guid Id, Guid FacilityId, Guid? ParentId, LocationKind Kind, string Code, string Name, string? TimeZone,
    bool IsActive, int Version, bool IsSample);

public sealed record LocationStep(Guid Id, string Name);

/// <summary>One location. The path leads from the facility down to the location itself.</summary>
/// <param name="IsSample">True for a place that came with the samples of a trial.</param>
public sealed record LocationDetails(
    Guid Id, Guid FacilityId, Guid? ParentId, LocationKind Kind, string Code, string Name, string? TimeZone,
    bool IsActive, int Version, IReadOnlyList<LocationStep> Path, bool IsSample);

public sealed record LocationFilter(string? Search, Guid? FacilityId, LocationKind? Kind, bool? Active);

/// <summary>What else becomes inactive.</summary>
/// <param name="ActiveLocations">The locations below, which are deactivated as well.</param>
/// <param name="ActiveAssets">The assets there and below. They stay in use and keep their place.</param>
public sealed record DeactivationImpact(int ActiveLocations, int ActiveAssets);

/// <param name="Id">The entry.</param>
/// <param name="Action">What happened, for example `location.updated`.</param>
/// <param name="ActorName">Who did it, or null when the person is not a member any more.</param>
/// <param name="OccurredAt">When it happened.</param>
public sealed record LocationHistoryItem(Guid Id, string Action, string? ActorName, DateTimeOffset OccurredAt);

/// <summary>Reads the locations of the facilities that the person may see.</summary>
public sealed class LocationReader(ProteoDbContext context, OrganizationAccess access)
{
    internal const string Subject = "location";

    public Task<Page<LocationItem>> ListAsync(
        ActiveSession active, LocationFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewLocations, async (scope, token) =>
        {
            var rows = Apply(filter, Within(scope));
            var found = await rows.OrderByText(row => row.Name, active.Language)
                .ThenBy(row => row.Code).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<LocationItem>(await ToItemsAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>All locations as a flat list. The parents tell the shape of the tree.</summary>
    public Task<IReadOnlyList<LocationItem>> ReadTreeAsync(
        ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync<IReadOnlyList<LocationItem>>(
            active, Permission.ViewLocations,
            async (scope, token) => await ToItemsAsync(
                await Within(scope).OrderByText(row => row.Name, active.Language).ThenBy(row => row.Code)
                    .ThenBy(row => row.Id).ToListAsync(token),
                token),
            cancellationToken);

    public Task<LocationDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ViewLocations,
            async (scope, token) => await DescribeAsync(await FindAsync(scope, id, token), token), cancellationToken);

    /// <summary>What happened to a location itself, the latest first. The work there has its own list.</summary>
    public Task<Page<LocationHistoryItem>> ReadHistoryAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewLocations, async (scope, token) =>
        {
            var node = await FindAsync(scope, id, token);
            var rows = context.AuditEvents.AsNoTracking()
                .Where(row => row.SubjectType == Subject && row.SubjectId == node.Id);
            var found = await rows.OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new LocationHistoryItem(
                    row.Id, row.Action,
                    context.MemberProfiles.Where(profile => profile.UserId == row.ActorUserId)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                    row.OccurredAt))
                .ToListAsync(token);
            return new Page<LocationHistoryItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<DeactivationImpact> ReadImpactAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageLocations, async (scope, token) =>
        {
            var node = await FindAsync(scope, id, token);
            var below = await Below(node, token);
            var assets = context.Assets.Where(row => row.FacilityId == node.FacilityId && row.IsActive);
            if (node.Kind != LocationKind.Facility)
            {
                assets = assets.Where(row => row.LocationId == id || below.Any(place => place.Id == row.LocationId));
            }

            return new DeactivationImpact(
                await below.CountAsync(row => row.IsActive, token), await assets.CountAsync(token));
        }, cancellationToken);

    /// <summary>The names from the facility down to each of the locations.</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<LocationStep>>> PathAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var start = ids.ToArray();
        var steps = await context.Database.SqlQuery<PathRow>(
            $"""
            WITH RECURSIVE up AS (
                SELECT id AS location_id, id, parent_id, name, 0 AS height
                FROM org.location_nodes WHERE id = ANY ({start})
                UNION ALL
                SELECT up.location_id, node.id, node.parent_id, node.name, up.height + 1
                FROM org.location_nodes node JOIN up ON node.id = up.parent_id)
            SELECT location_id, id, name, height FROM up
            """).ToListAsync(cancellationToken);
        return steps.GroupBy(step => step.LocationId).ToDictionary(
            group => group.Key,
            IReadOnlyList<LocationStep> (group) =>
                [.. group.OrderByDescending(step => step.Height).Select(step => new LocationStep(step.Id, step.Name))]);
    }

    internal async Task<LocationNode> FindAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        await Within(scope).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    internal async Task<LocationDetails> DescribeAsync(LocationNode node, CancellationToken cancellationToken)
    {
        var paths = await PathAsync([node.Id], cancellationToken);
        return new LocationDetails(
            node.Id, node.FacilityId, node.ParentId, node.Kind, node.Code, node.Name, node.TimeZone, node.IsActive,
            node.Version, paths[node.Id], (await ReadSampleIdsAsync([node.Id], cancellationToken)).Contains(node.Id));
    }

    /// <summary>Everything below a location, without the location itself.</summary>
    internal async Task<IQueryable<Location>> Below(LocationNode node, CancellationToken cancellationToken)
    {
        var facility = context.Locations.Where(row => row.FacilityId == node.FacilityId);
        if (node.Kind == LocationKind.Facility)
        {
            return facility;
        }

        var ids = await context.Database.SqlQuery<Guid>(
            $"""
            WITH RECURSIVE below AS (
                SELECT id FROM org.locations WHERE facility_id = {node.FacilityId} AND parent_id = {node.Id}
                UNION ALL
                SELECT child.id FROM org.locations child JOIN below ON child.parent_id = below.id
                WHERE child.facility_id = {node.FacilityId})
            SELECT id FROM below
            """).ToListAsync(cancellationToken);
        return facility.Where(row => ids.Contains(row.Id));
    }

    private static IQueryable<LocationNode> Apply(LocationFilter filter, IQueryable<LocationNode> rows)
    {
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = SearchPattern.Containing(filter.Search);
            rows = rows.Where(row =>
                EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                || EF.Functions.ILike(row.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
        }

        return rows.Where(row =>
            (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
            && (filter.Kind == null || row.Kind == filter.Kind)
            && (filter.Active == null || row.IsActive == filter.Active));
    }

    private async Task<List<LocationItem>> ToItemsAsync(List<LocationNode> rows, CancellationToken cancellationToken)
    {
        var samples = await ReadSampleIdsAsync([.. rows.Select(row => row.Id)], cancellationToken);
        return
        [
            .. rows.Select(row => new LocationItem(
                row.Id, row.FacilityId, row.ParentId, row.Kind, row.Code, row.Name, row.TimeZone, row.IsActive,
                row.Version, samples.Contains(row.Id))),
        ];
    }

    /// <summary>Which of these places are samples. The view over both tables does not carry the mark.</summary>
    private Task<HashSet<Guid>> ReadSampleIdsAsync(Guid[] ids, CancellationToken cancellationToken) =>
        context.Locations.Where(row => row.SampleSetId != null && ids.Contains(row.Id)).Select(row => row.Id)
            .Concat(context.Facilities.Where(row => row.SampleSetId != null && ids.Contains(row.Id))
                .Select(row => row.Id))
            .ToHashSetAsync(cancellationToken);

    private IQueryable<LocationNode> Within(AccessScope scope)
    {
        var rows = context.LocationNodes.AsNoTracking();
        return scope.FacilityIds is { } facilities ? rows.Where(row => facilities.Contains(row.FacilityId)) : rows;
    }

    private sealed record PathRow(Guid LocationId, Guid Id, string Name, int Height);
}
