using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

public sealed record NewWorkType(string Name);

public sealed record WorkTypeChange(int Version, string Name);

/// <param name="Id">The type.</param>
/// <param name="Key">Names a type of the system, which the client translates.</param>
/// <param name="Name">The name of a type that the organization added.</param>
/// <param name="IsActive">An inactive type is not used for new work.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record WorkTypeItem(Guid Id, string? Key, string? Name, bool IsActive, int Version);

/// <summary>Keeps the kinds of work: those of the system and those of the organization.</summary>
public sealed class WorkTypeService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "work_type";

    /// <summary>Lists the types, first those of the system.</summary>
    /// <param name="active">Who asks.</param>
    /// <param name="search">A part of the name of a type that the organization added.</param>
    /// <param name="keys">The system types whose translated name matches the search. Only the client knows it.</param>
    /// <param name="isActive">Only active or only inactive types.</param>
    /// <param name="page">The part of the list.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public Task<Page<WorkTypeItem>> ListAsync(
        ActiveSession active, string? search, string[] keys, bool? isActive, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewWorkOrders, async (_, token) =>
        {
            var rows = context.WorkTypes.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || keys.Contains(row.Key));
            }

            var found = await rows.OrderBy(row => row.Key == null)
                .ThenByText(row => row.Name, active.Language).ThenBy(row => row.Key)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<WorkTypeItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WorkTypeItem> CreateAsync(
        ActiveSession active, NewWorkType request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name);
        return WriteAsync(active, key, collection, _ =>
        {
            var type = new WorkType
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(type);
            events.Audit("work_type.created", Subject, type.Id, active.UserId);
            return Task.FromResult(type);
        }, cancellationToken);
    }

    public Task<WorkTypeItem> UpdateAsync(
        ActiveSession active, Guid id, WorkTypeChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name);
        return WriteAsync(active, key, collection, async token =>
        {
            var type = await FindAsync(id, change.Version, token);
            if (type.Key is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "work_type.system");
            }

            type.Name = change.Name.Trim();
            type.Version++;
            events.Audit("work_type.updated", Subject, id, active.UserId);
            return type;
        }, cancellationToken);
    }

    public Task<WorkTypeItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var type = await FindAsync(id, version, token);
            if (!isActive && type.Key == WorkType.ServiceRequest)
            {
                throw new RejectedException(RejectionKind.Conflict, "work_type.needed");
            }

            if (type.IsActive != isActive)
            {
                type.IsActive = isActive;
                type.Version++;
                events.Audit(isActive ? "work_type.activated" : "work_type.deactivated", Subject, id, active.UserId);
            }

            return type;
        }, cancellationToken);
    }

    private static WorkTypeItem Describe(WorkType row) => new(row.Id, row.Key, row.Name, row.IsActive, row.Version);

    private static void Validate(string? name)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
    }

    private Task<WorkTypeItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<WorkType>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var type = await change(token);
            idempotency.Complete(key, $"{collection}/{type.Id}");
            await context.SaveOrRejectAsync("work_type.name_taken", token);
            return Describe(type);
        }, cancellationToken);

    private async Task<WorkType> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var type = await context.WorkTypes.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return type.Version == version
            ? type
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
