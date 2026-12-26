using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Version">The version of the category that the change is based on.</param>
/// <param name="ParentId">The category above this one. Empty for one at the top.</param>
/// <param name="Position">The order among the categories with the same parent.</param>
/// <param name="Description">What belongs to the category.</param>
/// <param name="Icon">The name of a symbol: small letters, digits and hyphens.</param>
/// <param name="IsSensitive">Only the teams below and the person who asked read the content. It cannot be taken back.</param>
/// <param name="TeamIds">The teams that handle a sensitive category, each in its own facility. Empty for any other one.</param>
public sealed record CategoryPlacementChange(
    [property: JsonRequired] int Version, [property: JsonRequired] Guid? ParentId, [property: JsonRequired] int Position,
    [property: JsonRequired] string? Description, [property: JsonRequired] string? Icon,
    [property: JsonRequired] bool IsSensitive, [property: JsonRequired] IReadOnlyList<Guid> TeamIds);

/// <param name="CategoryId">The category.</param>
/// <param name="ParentId">The category above this one. Empty for one at the top.</param>
/// <param name="Position">The order among the categories with the same parent.</param>
/// <param name="Description">What belongs to the category.</param>
/// <param name="Icon">The name of a symbol.</param>
/// <param name="IsSensitive">Only the teams below and the person who asked read the content.</param>
/// <param name="TeamIds">The teams that handle a sensitive category, each in its own facility.</param>
/// <param name="Version">Has to come back with the next change of the category.</param>
public sealed record CategoryPlacement(
    Guid CategoryId, Guid? ParentId, int Position, string? Description, string? Icon, bool IsSensitive,
    IReadOnlyList<Guid> TeamIds, int Version);

/// <summary>Puts the categories in order for the catalog, and names who handles the sensitive ones.</summary>
public sealed class CategoryTreeService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    SensitiveHandover handover)
{
    /// <summary>Levels of the tree, the top one included.</summary>
    public const int Deepest = 5;
    private const int MostTeams = 500;
    private const string Subject = "request_category";

    public Task<CategoryPlacement> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageCategories,
            async token => await DescribeAsync(await FindAsync(id, token), token), cancellationToken);

    public Task<CategoryPlacement> UpdateAsync(
        ActiveSession active, Guid id, CategoryPlacementChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);

            // Two categories that go below each other at the same moment would make a circle.
            await access.LockAsync(active, Permission.ManageCategories, token);
            if (change.IsSensitive)
            {
                await handover.HoldAsync([id], facilityId: null, token);
            }

            var category = await FindAsync(id, token);
            if (category.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (category.IsSensitive && !change.IsSensitive)
            {
                throw new RejectedException(RejectionKind.Conflict, "request_category.stays_sensitive");
            }

            // Everybody with the maintenance rights reads a plan, also its older revisions.
            if (change.IsSensitive && !category.IsSensitive && await context.IsPlannedAsync(id, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "request_category.has_maintenance_plan");
            }

            // Everybody who sees the asset reads the rules of its meters.
            if (change.IsSensitive && !category.IsSensitive
                && await context.MeterRules.AnyAsync(row => row.CategoryId == id, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "meter.category_in_use");
            }

            if (change.IsSensitive && !category.IsSensitive)
            {
                await handover.RestoreAsync(id, token);
            }

            await RequireParentAsync(id, change.ParentId, token);
            var handlersChange = await SetTeamsAsync(category, change.TeamIds.ToHashSet(), token);
            handlersChange |= change.IsSensitive != category.IsSensitive;
            category.ParentId = change.ParentId;
            category.Position = change.Position;
            category.Description = CatalogChecks.Clean(change.Description);
            category.Icon = change.Icon;
            category.IsSensitive = change.IsSensitive;
            category.Version++;
            events.Audit(
                "request_category.placed", Subject, id, active.UserId,
                new { change.ParentId, change.IsSensitive, change.TeamIds });
            if (handlersChange)
            {
                await context.SaveOrRejectAsync("version.conflict", token);
                await handover.SettleAsync(active.UserId, [id], facilityId: null, token);
            }

            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await DescribeAsync(category, token);
        }, cancellationToken);
    }

    private static void Validate(CategoryPlacementChange change)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("description", change.Description, Lengths.Description);
        errors.CheckIcon(change.Icon);
        errors.CheckPosition(change.Position);
        if (change.TeamIds is null || change.TeamIds.Count > MostTeams || (!change.IsSensitive && change.TeamIds.Count > 0))
        {
            errors["teamIds"] = ["not_supported"];
        }
        else if (change.IsSensitive && change.TeamIds.Count == 0)
        {
            // Without a team, nobody could read what arrives.
            errors["teamIds"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private async Task RequireParentAsync(Guid id, Guid? parentId, CancellationToken cancellationToken)
    {
        if (parentId is null)
        {
            return;
        }

        var parents = await context.RequestCategories.Select(row => new { row.Id, row.ParentId })
            .ToDictionaryAsync(row => row.Id, row => row.ParentId, cancellationToken);
        if (!parents.ContainsKey(parentId.Value))
        {
            throw FieldChecks.NotSupported("parentId");
        }

        var above = 0;
        for (var step = parentId; step is { } current; step = parents[current])
        {
            above++;
            if (current == id || above >= Deepest)
            {
                throw WrongParent();
            }
        }

        if (above + HeightOf(id, parents) > Deepest)
        {
            throw WrongParent();
        }
    }

    /// <summary>The levels from this category down, itself included. The tree has no circles.</summary>
    private static int HeightOf(Guid id, Dictionary<Guid, Guid?> parents)
    {
        var children = parents.Where(pair => pair.Value is not null).ToLookup(pair => pair.Value!.Value, pair => pair.Key);
        var height = 0;
        for (List<Guid> level = [id]; level.Count > 0; level = [.. level.SelectMany(parent => children[parent])])
        {
            height++;
        }

        return height;
    }

    private static RejectedException WrongParent() => new(RejectionKind.Conflict, "request_category.wrong_parent");

    /// <returns>True when the teams are not the same as before.</returns>
    private async Task<bool> SetTeamsAsync(
        RequestCategory category, HashSet<Guid> wanted, CancellationToken cancellationToken)
    {
        var present = await context.RequestCategoryTeams.Where(row => row.CategoryId == category.Id)
            .ToListAsync(cancellationToken);
        var added = wanted.Except(present.Select(row => row.TeamId)).ToList();
        var teams = await context.Teams.Where(team => added.Contains(team.Id) && team.IsActive)
            .Select(team => new { team.Id, team.FacilityId }).ToListAsync(cancellationToken);
        if (teams.Count != added.Count)
        {
            throw FieldChecks.NotSupported("teamIds");
        }

        var removed = present.Where(row => !wanted.Contains(row.TeamId)).ToList();
        context.RemoveRange(removed);
        context.AddRange(teams.Select(team => new RequestCategoryTeam
        {
            TenantId = category.TenantId,
            CategoryId = category.Id,
            FacilityId = team.FacilityId,
            TeamId = team.Id,
        }));
        return added.Count > 0 || removed.Count > 0;
    }

    private async Task<RequestCategory> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await context.RequestCategories.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    private async Task<CategoryPlacement> DescribeAsync(RequestCategory row, CancellationToken cancellationToken) => new(
        row.Id, row.ParentId, row.Position, row.Description, row.Icon, row.IsSensitive,
        await context.RequestCategoryTeams.Where(link => link.CategoryId == row.Id).OrderBy(link => link.TeamId)
            .Select(link => link.TeamId).ToListAsync(cancellationToken),
        row.Version);
}
