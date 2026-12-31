using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Machines;

/// <summary>
/// The table of codes. A code is valid at every site, so only a planner of the whole organization says what it means and
/// whether it is a downtime.
/// </summary>
public sealed class MachineCodeService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    MaintenanceNames names, TimeProvider clock)
{
    private const string Taken = "machine_code.exists";

    /// <param name="isNamed">False shows only the codes that nobody named yet.</param>
    public Task<Page<MachineCodeItem>> ListAsync(
        ActiveSession active, string? sourceSystem, bool? isNamed, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (AccessScope _, CancellationToken token) =>
        {
            var rows = context.MachineCodes.AsNoTracking().Where(row =>
                (sourceSystem == null || row.SourceSystem == sourceSystem)
                && (isNamed == null || row.Meaning != null == isNamed));
            var found = await rows.OrderBy(row => row.SourceSystem).ThenBy(row => row.Code).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<MachineCodeItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<MachineCodeItem> CreateAsync(
        ActiveSession active, NewMachineCode request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        request.Check();
        return WriteAsync(active, request.Terms, key, collection, _ =>
        {
            var code = new MachineCode
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                SourceSystem = request.SourceSystem.Trim(),
                Code = request.Code.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(code);
            return Task.FromResult((code, "machine_code.created"));
        }, cancellationToken);
    }

    public Task<MachineCodeItem> ChangeAsync(
        ActiveSession active, Guid id, MachineCodeChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        change.Check();
        return WriteAsync(active, change.Terms, key, collection, async token =>
        {
            var code = await context.MachineCodes.SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (code.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            code.Version++;
            return (code, "machine_code.changed");
        }, cancellationToken);
    }

    /// <summary>Waits for the messages that come at the same moment, so each of them finds the old or the new meaning.</summary>
    private Task<MachineCodeItem> WriteAsync(
        ActiveSession active, MachineCodeTerms terms, WriteKey? key, string collection,
        Func<CancellationToken, Task<(MachineCode Code, string Action)>> find, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageWorkOrders, token);
            var (code, action) = await find(token);
            await RequireTargetsAsync(active.UserId, terms, token);
            code.Meaning = terms.Meaning.Trim();
            code.IsDowntime = terms.IsDowntime;
            code.WorkTypeId = terms.WorkTypeId;
            code.CategoryId = terms.CategoryId;
            code.Priority = terms.Priority;
            code.ChangedBy = active.UserId;
            events.Audit(action, MachineCode.Subject, code.Id, active.UserId, new { isDowntime = code.IsDowntime });
            idempotency.Complete(key, $"{collection}/{code.Id}");
            await context.SaveOrRejectAsync(Taken, token);
            return (await DescribeAsync([code], token))[0];
        }, cancellationToken);

    /// <summary>Every planner sees the table, so it never carries a sensitive category.</summary>
    private async Task RequireTargetsAsync(Guid userId, MachineCodeTerms terms, CancellationToken cancellationToken)
    {
        if (terms.WorkTypeId is not { } workTypeId)
        {
            return;
        }

        if (!await context.WorkTypes.AnyAsync(row => row.Id == workTypeId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("workTypeId");
        }

        if (terms.CategoryId is { } categoryId && !await context.RequestCategories.AnyAsync(
            row => row.Id == categoryId && row.IsActive && !row.IsSensitive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("categoryId");
        }

        await context.RequireWorkTypeAsync(userId, workTypeId, cancellationToken);
    }

    private async Task<List<MachineCodeItem>> DescribeAsync(List<MachineCode> rows, CancellationToken cancellationToken)
    {
        var typeIds = rows.Select(row => row.WorkTypeId).OfType<Guid>().ToList();
        var types = await context.WorkTypes.AsNoTracking().Where(row => typeIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => new WorkTypeReference(row.Id, row.Key, row.Name), cancellationToken);

        // A category that became sensitive after the choice is not named here.
        var categoryIds = rows.Select(row => row.CategoryId).OfType<Guid>().ToList();
        var categories = await context.RequestCategories.AsNoTracking()
            .Where(row => categoryIds.Contains(row.Id) && !row.IsSensitive)
            .ToDictionaryAsync(row => row.Id, row => new NamedReference(row.Id, row.Name), cancellationToken);
        var users = await names.ReadUsersAsync(rows.Select(row => row.ChangedBy), cancellationToken);
        return rows.ConvertAll(row => new MachineCodeItem(
            row.Id, row.SourceSystem, row.Code, row.Meaning, row.IsDowntime,
            row.WorkTypeId is { } typeId ? types[typeId] : null,
            row.CategoryId is { } categoryId ? categories.GetValueOrDefault(categoryId) : null, row.Priority,
            row.ChangedBy is { } changedBy ? users.GetValueOrDefault(changedBy) : null, row.CreatedAt, row.Version));
    }
}
