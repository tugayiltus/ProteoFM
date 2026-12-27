using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Reliability;

/// <param name="Name">Unique in the organization.</param>
public sealed record NewFailureMode(string Name);

public sealed record FailureModeChange(int Version, string Name);

/// <param name="Id">The failure mode.</param>
/// <param name="Name">Unique in the organization.</param>
/// <param name="IsActive">An inactive one cannot be chosen any more.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record FailureModeItem(Guid Id, string Name, bool IsActive, int Version);

/// <summary>Keeps the ways of breaking that people choose from when they record a downtime.</summary>
public sealed class FailureModeService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "failure_mode";

    public Task<Page<FailureModeItem>> ListAsync(
        ActiveSession active, string? search, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (_, token) =>
        {
            var rows = context.FailureModes.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<FailureModeItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<FailureModeItem> CreateAsync(
        ActiveSession active, NewFailureMode request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name);
        return WriteAsync(active, key, collection, _ =>
        {
            var mode = new FailureMode
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(mode);
            events.Audit("failure_mode.created", Subject, mode.Id, active.UserId);
            return Task.FromResult(mode);
        }, cancellationToken);
    }

    public Task<FailureModeItem> UpdateAsync(
        ActiveSession active, Guid id, FailureModeChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name);
        return WriteAsync(active, key, collection, async token =>
        {
            var mode = await FindAsync(id, change.Version, token);
            mode.Name = change.Name.Trim();
            mode.Version++;
            events.Audit("failure_mode.updated", Subject, id, active.UserId);
            return mode;
        }, cancellationToken);
    }

    public Task<FailureModeItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var mode = await FindAsync(id, version, token);
            if (mode.IsActive != isActive)
            {
                mode.IsActive = isActive;
                mode.Version++;
                events.Audit(isActive ? "failure_mode.activated" : "failure_mode.deactivated", Subject, id, active.UserId);
            }

            return mode;
        }, cancellationToken);
    }

    private static FailureModeItem Describe(FailureMode row) => new(
        row.Id, row.Name, row.IsActive, row.Version);

    private static void Validate(string? name)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
    }

    private Task<FailureModeItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<FailureMode>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var mode = await change(token);
            idempotency.Complete(key, $"{collection}/{mode.Id}");
            await context.SaveOrRejectAsync("downtime.failure_mode_taken", token);
            return Describe(mode);
        }, cancellationToken);

    private async Task<FailureMode> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var mode = await context.FailureModes.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return mode.Version == version
            ? mode
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
