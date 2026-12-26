using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Makes the work whose day has come, in every organization. Several workers can run it at once.</summary>
public sealed partial class RecurrenceSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<RecurrenceSweep> logger)
{
    private const int BatchSize = 100;

    /// <returns>The number of rules that this run handled.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        var seen = new List<Guid>();
        List<DueRule> batch;
        do
        {
            batch = await FindAsync(seen, cancellationToken);
            foreach (var due in batch)
            {
                try
                {
                    count += await RepeatAsync(due, cancellationToken) ? 1 : 0;
                }
                catch (Exception error) when (!cancellationToken.IsCancellationRequested)
                {
                    // The others do not wait for it. The next run tries it again. The message can hold personal data.
                    LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace);
                }
            }

            // What failed stays due. Without the next batch it would keep the others out in every run.
            seen.AddRange(batch.Select(due => due.Id));
        }
        while (batch.Count == BatchSize);

        return count;
    }

    private async Task<List<DueRule>> FindAsync(List<Guid> seen, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.Recurrences.IgnoreQueryFilters().Where(row => row.NextAt <= now && !seen.Contains(row.Id))
            .OrderBy(row => row.NextAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new DueRule(row.TenantId, row.Id, row.SourceId)).ToListAsync(cancellationToken);
    }

    /// <summary>Makes one piece of work, however many days were missed, and looks for the next day.</summary>
    /// <returns>False when another worker or a person was faster, or when the trial is over and nothing changes.</returns>
    private async Task<bool> RepeatAsync(DueRule due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var events = services.GetRequiredService<EventRecorder>();
        var work = services.GetRequiredService<ScheduledWork>();
        var gate = services.GetRequiredService<TrialGate>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                if (!await gate.MayWriteAsync(token))
                {
                    return false;
                }

                // The source first, as people do. New work names it, and that waits for whoever holds it.
                var sources = await context.WorkOrders.FromSql(
                    $"SELECT * FROM org.work_orders WHERE id = {due.SourceId} FOR KEY SHARE SKIP LOCKED")
                    .AsNoTracking().ToListAsync(token);
                var rules = await context.Recurrences.FromSql(
                    $"""
                    SELECT * FROM org.work_order_recurrences WHERE id = {due.Id} AND next_at <= {now}
                    FOR UPDATE SKIP LOCKED
                    """).ToListAsync(token);
                if (sources is not [var source] || rules is not [var rule])
                {
                    return false;
                }

                if (await FindPlaceAsync(work, source, token) is { } place)
                {
                    var made = await work.MakeAsync(Copy(source, rule), place, token);
                    events.Audit("work_order.recurred", WorkOrder.Subject, made.Id, null, new { sourceId = source.Id });
                    rule.Follow(made.Id, await context.FindZoneAsync(source.FacilityId, token), now);
                }
                else
                {
                    rule.End(RecurrenceOutcome.Finished, now);
                }

                if (rule.EndedAt is not null)
                {
                    events.AuditRecurrenceEnd(rule);
                }

                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>
    /// Finds where the work is now. An asset can have moved inside the site since the source was entered.
    /// </summary>
    /// <returns>Null when the site, the place or the asset is out of use, or when the asset is in another site.</returns>
    private static async Task<WorkPlace?> FindPlaceAsync(
        ScheduledWork work, WorkOrder source, CancellationToken cancellationToken)
    {
        if (source.AssetId is not { } assetId)
        {
            var place = new WorkPlace(source.FacilityId, source.LocationId);
            return await work.IsUsableAsync(place, cancellationToken) ? place : null;
        }

        return await work.FindPlaceAsync(assetId, cancellationToken) is { } current
            && current.FacilityId == source.FacilityId ? current : null;
    }

    /// <summary>Copies the fields, but no evidence, comments or times.</summary>
    /// <summary>
    /// The copy of the source. It goes without a category that is out of use, and gets it back when that becomes sensitive:
    /// see <see cref="SensitiveHandover.RestoreAsync"/>.
    /// </summary>
    private static WorkTemplate Copy(WorkOrder source, Recurrence rule) => new(
        source.TenantId, source.AssetId, source.CategoryId, source.WorkTypeId, source.Priority, source.Title,
        source.Description, source.EstimateMinutes, null, source.AssigneeId, source.TeamId, source.DepartmentId, source.Id,
        rule.CreatedBy, KeepsCategory: false, source.TemplateId, source.ProcedureVersionId);

    [LoggerMessage(LogLevel.Error, "Work of rule {Id} could not be repeated: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);

    private sealed record DueRule(Guid TenantId, Guid Id, Guid SourceId);
}
