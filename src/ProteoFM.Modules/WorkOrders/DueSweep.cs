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
    /// <returns>The number of records that this run changed.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        return await HandleAsync(FindPostponedAsync, BringBackAsync, cancellationToken)
            + await HandleAsync(FindEscalationsAsync, EscalateAsync, cancellationToken)
            + await HandleAsync(FindLateStepsAsync, EscalateStepAsync, cancellationToken)
            + await HandleAsync(FindOldImportsAsync, EndImportAsync, cancellationToken)
            + await HandleAsync(FindOldMeasurementsAsync, EmptyMeasurementAsync, cancellationToken);
    }

    private Task<int> HandleAsync(
        Func<List<Guid>, CancellationToken, Task<List<DueRecord>>> find,
        Func<DueRecord, CancellationToken, Task<bool>> handle, CancellationToken cancellationToken) =>
        DueRecords.HandleAsync(
            find, handle, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace), cancellationToken);

    private async Task<List<DueRecord>> FindPostponedAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.WorkOrders.IgnoreQueryFilters()
            .Where(row => row.PostponedUntil <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.PostponedUntil).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <summary>The id is the one of the work, not of its period.</summary>
    private async Task<List<DueRecord>> FindEscalationsAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.SlaPeriods.IgnoreQueryFilters()
            .Where(row => row.NextEscalationAt <= now && !passed.Contains(row.WorkOrderId))
            .OrderBy(row => row.NextEscalationAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.WorkOrderId)).ToListAsync(cancellationToken);
    }

    /// <summary>Measurements of a place that are kept no longer than the field rule said.</summary>
    private async Task<List<DueRecord>> FindOldMeasurementsAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.PlaceChecks.IgnoreQueryFilters()
            .Where(row => row.KeepUntil <= now && row.MeasuredAt != null && !passed.Contains(row.Id))
            .OrderBy(row => row.KeepUntil).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    private async Task<bool> EmptyMeasurementAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token => await context.PlaceChecks.Where(row => row.Id == due.Id && row.MeasuredAt != null)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(row => row.MeasuredAt, (DateTimeOffset?)null)
                        .SetProperty(row => row.AccuracyMeters, (double?)null)
                        .SetProperty(row => row.DistanceMeters, (double?)null),
                    token) > 0,
            cancellationToken);
    }

    /// <summary>The id is the one of the request, not of its step.</summary>
    private async Task<List<DueRecord>> FindLateStepsAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.RequestApprovalSteps.IgnoreQueryFilters()
            .Where(row => row.DueAt <= now && row.DecidedAt == null && row.EscalatedAt == null
                && !passed.Contains(row.WorkOrderId))
            .OrderBy(row => row.DueAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.WorkOrderId)).ToListAsync(cancellationToken);
    }

    private async Task<List<DueRecord>> FindOldImportsAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var latest = imports.Value.OldestPreview(clock.GetUtcNow());
        return await context.ImportBatches.IgnoreQueryFilters()
            .Where(row => (row.Status == ImportStatus.Ready || row.Status == ImportStatus.Blocked)
                && row.CreatedAt <= latest && !passed.Contains(row.Id))
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <summary>Removes the rows of a preview that nobody confirmed. The counts stay.</summary>
    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> EndImportAsync(DueRecord due, CancellationToken cancellationToken)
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

    /// <summary>
    /// The version of the work stays, so that a person who works on it is not interrupted. Only a level that hands the
    /// work over changes it.
    /// </summary>
    /// <returns>False when another worker or a person was faster.</returns>
    private Task<bool> EscalateAsync(DueRecord due, CancellationToken cancellationToken) => EscalateAsync(
        due, (services, row, token) => services.GetRequiredService<SlaClock>().EscalateAsync(row, token), cancellationToken);

    /// <returns>False when another worker or a person was faster.</returns>
    private Task<bool> EscalateStepAsync(DueRecord due, CancellationToken cancellationToken) => EscalateAsync(
        due, (services, row, token) => services.GetRequiredService<ApprovalSteps>().EscalateAsync(row, token),
        cancellationToken);

    private async Task<bool> EscalateAsync(
        DueRecord due, Func<IServiceProvider, WorkOrder, CancellationToken, Task<bool>> escalate,
        CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.WorkOrders.FromSql(
                    $"SELECT * FROM org.work_orders WHERE id = {due.Id} FOR UPDATE SKIP LOCKED").ToListAsync(token);
                if (rows is not [var row] || !await escalate(scope.ServiceProvider, row, token))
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
    private async Task<bool> BringBackAsync(DueRecord due, CancellationToken cancellationToken)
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

                AssignmentRecord? move = null;
                if (!await rules.TechniciansFor(row).AnyAsync(member => member.Id == row.AssigneeId, token))
                {
                    move = new AssignmentRecord(row.AssigneeId, null);
                    row.AssigneeId = null;
                }

                row.Status = WorkOrderRules.StatusFor(row.AssigneeId);
                row.PostponedUntil = null;
                await slaClock.FollowAsync(row, token);
                row.Version++;
                events.Audit("work_order.postponement_ended", WorkOrder.Subject, row.Id, null, move);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Due record {Id} could not be handled: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
