using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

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
        foreach (var due in await FindAsync(cancellationToken))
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

        return count;
    }

    private async Task<List<DueRule>> FindAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.Recurrences.IgnoreQueryFilters().Where(row => row.NextAt <= now)
            .OrderBy(row => row.NextAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new DueRule(row.TenantId, row.Id, row.SourceId)).ToListAsync(cancellationToken);
    }

    /// <summary>Makes one piece of work, however many days were missed, and looks for the next day.</summary>
    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> RepeatAsync(DueRule due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var events = services.GetRequiredService<EventRecorder>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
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

                if (await IsInUseAsync(context, source, token))
                {
                    var made = await CopyAsync(services, source, rule, token);
                    events.Audit("work_order.recurred", WorkOrder.Subject, made.Id, null, new { sourceId = source.Id });
                    rule.LatestId = made.Id;
                    if (rule.Mode is RecurrenceMode.Closing)
                    {
                        rule.AwaitClosing();
                    }
                    else
                    {
                        rule.Await(rule.NextByCalendar(await context.FindZoneAsync(source.FacilityId, token), now), now);
                    }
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

    /// <summary>Nobody needs work at a place or on an asset that is out of use.</summary>
    private static async Task<bool> IsInUseAsync(
        ProteoDbContext context, WorkOrder source, CancellationToken cancellationToken) =>
        await context.Facilities.AnyAsync(row => row.Id == source.FacilityId && row.IsActive, cancellationToken)
        && (source.LocationId is null || await context.Locations.AnyAsync(
            row => row.Id == source.LocationId && row.IsActive, cancellationToken))
        && (source.AssetId is null || await context.Assets.AnyAsync(
            row => row.Id == source.AssetId && row.IsActive, cancellationToken));

    /// <summary>Copies the fields, but no evidence, comments or times. Whoever can no longer do the work is left out.</summary>
    private async Task<WorkOrder> CopyAsync(
        IServiceProvider services, WorkOrder source, Recurrence rule, CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<ProteoDbContext>();
        var assigneeId = await services.GetRequiredService<AssignmentRules>().TechniciansOf(source.FacilityId)
            .Where(member => member.Id == source.AssigneeId).Select(member => (Guid?)member.Id)
            .SingleOrDefaultAsync(cancellationToken);
        var teamId = await context.Teams.Where(team => team.Id == source.TeamId && team.IsActive)
            .Select(team => (Guid?)team.Id).SingleOrDefaultAsync(cancellationToken);
        var departmentId = await context.Departments
            .Where(department => department.Id == source.DepartmentId && department.IsActive)
            .Select(department => (Guid?)department.Id).SingleOrDefaultAsync(cancellationToken);

        // Last, because everybody else who needs a number waits from here on.
        var (year, sequence) = await services.GetRequiredService<WorkOrderNumbers>()
            .TakeAsync(source.TenantId, cancellationToken);
        var made = new WorkOrder
        {
            Id = Guid.CreateVersion7(),
            TenantId = source.TenantId,
            Year = year,
            Sequence = sequence,
            IsRequest = false,
            RecursFromId = source.Id,
            Status = WorkOrderRules.StatusFor(assigneeId),
            FacilityId = source.FacilityId,
            LocationId = source.LocationId,
            AssetId = source.AssetId,
            CategoryId = source.CategoryId,
            WorkTypeId = source.WorkTypeId,
            Priority = source.Priority,
            Title = source.Title,
            Description = source.Description,
            EstimateMinutes = source.EstimateMinutes,
            AssigneeId = assigneeId,
            TeamId = teamId,
            DepartmentId = departmentId,
            CreatedBy = rule.CreatedBy,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(made);
        await services.GetRequiredService<SlaClock>().StartAsync(made, isReopened: false, cancellationToken);
        return made;
    }

    [LoggerMessage(LogLevel.Error, "Work of rule {Id} could not be repeated: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);

    private sealed record DueRule(Guid TenantId, Guid Id, Guid SourceId);
}
