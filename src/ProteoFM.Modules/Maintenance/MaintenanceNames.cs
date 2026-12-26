using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>Reads the names that plans and their periods refer to.</summary>
public sealed class MaintenanceNames(ProteoDbContext context, PersonDirectory people)
{
    internal async Task<Names> ReadAsync(
        IReadOnlyCollection<MaintenancePlanRevision> revisions, CancellationToken cancellationToken)
    {
        var assignees = revisions.Select(row => row.AssigneeId).OfType<Guid>().Distinct().ToList();
        var teams = revisions.Select(row => row.TeamId).OfType<Guid>().Distinct().ToList();
        var departments = revisions.Select(row => row.DepartmentId).OfType<Guid>().Distinct().ToList();
        var categories = revisions.Select(row => row.CategoryId).Distinct().ToList();
        var types = revisions.Select(row => row.WorkTypeId).Distinct().ToList();
        var procedures = revisions.Select(row => row.ProcedureId).OfType<Guid>().Distinct().ToList();
        return new Names(
            (await people.ReadAsync(assignees, cancellationToken)).ToDictionary(row => row.Id),
            await context.Teams.AsNoTracking().Where(row => teams.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => new NamedReference(row.Id, row.Name), cancellationToken),
            await context.Departments.AsNoTracking().Where(row => departments.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => new NamedReference(row.Id, row.Name), cancellationToken),
            await context.RequestCategories.AsNoTracking().Where(row => categories.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => new NamedReference(row.Id, row.Name), cancellationToken),
            await context.WorkTypes.AsNoTracking().Where(row => types.Contains(row.Id))
                .ToDictionaryAsync(
                    row => row.Id, row => new WorkTypeReference(row.Id, row.Key, row.Name), cancellationToken),
            await context.Procedures.AsNoTracking().Where(row => procedures.Contains(row.Id))
                .Select(row => new ProcedureReference(row.Id, row.Code, row.Title))
                .ToDictionaryAsync(row => row.Id, cancellationToken));
    }

    /// <summary>The assets of plans with their present site.</summary>
    internal async Task<IReadOnlyDictionary<Guid, PlannedAsset>> ReadAssetsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await context.Assets.AsNoTracking().Where(row => ids.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new PlannedAsset(
                new AssetReference(row.Id, row.Code, row.Name, row.SampleSetId != null), row.FacilityId),
            cancellationToken);

    /// <summary>The names of accounts, for the history.</summary>
    internal async Task<IReadOnlyDictionary<Guid, string>> ReadUsersAsync(
        IEnumerable<Guid?> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.OfType<Guid>().Distinct().ToList();
        return await context.MemberProfiles.AsNoTracking().Where(row => ids.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
    }

    internal sealed record PlannedAsset(AssetReference Reference, Guid FacilityId);

    internal sealed record Names(
        IReadOnlyDictionary<Guid, PersonItem> People, IReadOnlyDictionary<Guid, NamedReference> Teams,
        IReadOnlyDictionary<Guid, NamedReference> Departments, IReadOnlyDictionary<Guid, NamedReference> Categories,
        IReadOnlyDictionary<Guid, WorkTypeReference> WorkTypes, IReadOnlyDictionary<Guid, ProcedureReference> Procedures)
    {
        public ProcedureReference? ProcedureOf(MaintenancePlanRevision row) =>
            row.ProcedureId is { } procedure ? Procedures.GetValueOrDefault(procedure) : null;

        public MaintenanceMaintainer MaintainerOf(MaintenancePlanRevision row) => new(
            row.AssigneeId is { } person ? People.GetValueOrDefault(person) : null,
            row.TeamId is { } team ? Teams.GetValueOrDefault(team) : null,
            row.DepartmentId is { } department ? Departments.GetValueOrDefault(department) : null);
    }
}
