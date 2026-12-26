using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Name">Unique in the organization.</param>
public sealed record NewClosureCode(string Name);

public sealed record ClosureCodeChange(int Version, string Name);

/// <param name="Id">The code.</param>
/// <param name="Name">Unique in the organization.</param>
/// <param name="IsActive">An inactive code cannot be chosen any more.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record ClosureCodeItem(Guid Id, string Name, bool IsActive, int Version);

/// <summary>Keeps the codes that a technician chooses from when the work is delivered.</summary>
public sealed class ClosureCodeService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "closure_code";

    public Task<Page<ClosureCodeItem>> ListAsync(
        ActiveSession active, string? search, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewWorkOrders, async (_, token) =>
        {
            var rows = context.ClosureCodes.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ClosureCodeItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ClosureCodeItem> CreateAsync(
        ActiveSession active, NewClosureCode request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name);
        return WriteAsync(active, key, collection, _ =>
        {
            var code = new ClosureCode
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(code);
            events.Audit("closure_code.created", Subject, code.Id, active.UserId);
            return Task.FromResult(code);
        }, cancellationToken);
    }

    public Task<ClosureCodeItem> UpdateAsync(
        ActiveSession active, Guid id, ClosureCodeChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name);
        return WriteAsync(active, key, collection, async token =>
        {
            var code = await FindAsync(id, change.Version, token);
            code.Name = change.Name.Trim();
            code.Version++;
            events.Audit("closure_code.updated", Subject, id, active.UserId);
            return code;
        }, cancellationToken);
    }

    public Task<ClosureCodeItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var code = await FindAsync(id, version, token);
            if (code.IsActive != isActive)
            {
                code.IsActive = isActive;
                code.Version++;
                events.Audit(isActive ? "closure_code.activated" : "closure_code.deactivated", Subject, id, active.UserId);
            }

            return code;
        }, cancellationToken);
    }

    private static ClosureCodeItem Describe(ClosureCode row) => new(
        row.Id, row.Name, row.IsActive, row.Version);

    private static void Validate(string? name)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
    }

    private Task<ClosureCodeItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<ClosureCode>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var code = await change(token);
            idempotency.Complete(key, $"{collection}/{code.Id}");
            await context.SaveOrRejectAsync("closure_code.name_taken", token);
            return Describe(code);
        }, cancellationToken);

    private async Task<ClosureCode> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var code = await context.ClosureCodes.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return code.Version == version
            ? code
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
