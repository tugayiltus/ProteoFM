using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Importing;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Does what has to happen at a certain time, in every organization. Several workers can run it at once.</summary>
public sealed partial class DueSweep(
    IServiceScopeFactory scopes, TimeProvider clock, IOptions<ImportOptions> imports, ILogger<DueSweep> logger)
{
    private const int BatchSize = 100;

    /// <returns>The number of records that this run changed.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        return await HandleAsync(await FindPostponedAsync(cancellationToken), BringBackAsync, cancellationToken)
            + await HandleAsync(await FindEscalationsAsync(cancellationToken), EscalateAsync, cancellationToken)
            + await HandleAsync(await FindOldImportsAsync(cancellationToken), EndImportAsync, cancellationToken);
    }

    private async Task<int> HandleAsync(
        List<DueRow> rows, Func<DueRow, CancellationToken, Task<bool>> handle, CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var due in rows)
        {
            try
            {
                count += await handle(due, cancellationToken) ? 1 : 0;
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested)
            {
                // The others do not wait for it. The next run tries it again. The message can hold personal data.
                LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace);
            }
        }

        return count;
    }

    private async Task<List<DueRow>> FindPostponedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.WorkOrders.IgnoreQueryFilters().Where(row => row.PostponedUntil <= now)
            .OrderBy(row => row.PostponedUntil).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new DueRow(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <summary>The id is the one of the work, not of its period.</summary>
    private async Task<List<DueRow>> FindEscalationsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.SlaPeriods.IgnoreQueryFilters().Where(row => row.NextEscalationAt <= now)
            .OrderBy(row => row.NextEscalationAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new DueRow(row.TenantId, row.WorkOrderId)).ToListAsync(cancellationToken);
    }

    private async Task<List<DueRow>> FindOldImportsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var latest = clock.GetUtcNow() - TimeSpan.FromHours(imports.Value.PreviewHours);
        return await context.ImportBatches.IgnoreQueryFilters()
            .Where(row => (row.Status == ImportStatus.Ready || row.Status == ImportStatus.Blocked)
                && row.CreatedAt <= latest)
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new DueRow(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <summary>Removes the rows of a preview that nobody confirmed. The counts stay.</summary>
    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> EndImportAsync(DueRow due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var events = scope.ServiceProvider.GetRequiredService<EventRecorder>();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var changed = await context.ImportBatches
                    .Where(row => row.Id == due.Id
                        && (row.Status == ImportStatus.Ready || row.Status == ImportStatus.Blocked))
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(row => row.Status, ImportStatus.Expired)
                            .SetProperty(row => row.Version, row => row.Version + 1),
                        token);
                if (changed == 0)
                {
                    return false;
                }

                await context.ImportRows.Where(row => row.BatchId == due.Id).ExecuteDeleteAsync(token);
                events.Audit("import.expired", ImportBatch.Subject, due.Id, null);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>The version of the work stays, so that a person who works on it is not interrupted.</summary>
    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> EscalateAsync(DueRow due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var slaClock = scope.ServiceProvider.GetRequiredService<SlaClock>();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.WorkOrders.FromSql(
                    $"SELECT * FROM org.work_orders WHERE id = {due.Id} FOR UPDATE SKIP LOCKED").ToListAsync(token);
                if (rows is not [var row] || !await slaClock.EscalateAsync(row, token))
                {
                    return false;
                }

                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>Gives postponed work back to its person, or to the queue when that person can no longer do it.</summary>
    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> BringBackAsync(DueRow due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var rules = scope.ServiceProvider.GetRequiredService<AssignmentRules>();
        var events = scope.ServiceProvider.GetRequiredService<EventRecorder>();
        var slaClock = scope.ServiceProvider.GetRequiredService<SlaClock>();
        var now = clock.GetUtcNow();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.WorkOrders.FromSql(
                    $"SELECT * FROM org.work_orders WHERE id = {due.Id} AND postponed_until <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                if (!await rules.TechniciansOf(row.FacilityId).AnyAsync(member => member.Id == row.AssigneeId, token))
                {
                    row.AssigneeId = null;
                }

                row.Status = WorkOrderRules.StatusFor(row.AssigneeId);
                row.PostponedUntil = null;
                await slaClock.FollowAsync(row, token);
                row.Version++;
                events.Audit("work_order.postponement_ended", WorkOrder.Subject, row.Id, null);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Due record {Id} could not be handled: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);

    private sealed record DueRow(Guid TenantId, Guid Id);
}
