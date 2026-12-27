using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Starts and stops the timers of work orders. The caller saves.</summary>
public sealed class WorkTimer(ProteoDbContext context, TimeProvider clock) : IMemberAccessObserver
{
    /// <summary>Whoever loses the role of a technician does not go on collecting time.</summary>
    public async Task AccessChangedAsync(
        Guid userId, IReadOnlyCollection<Grant> grants, CancellationToken cancellationToken)
    {
        var running = await context.TimeEntries.Where(entry => entry.UserId == userId && entry.EndedAt == null)
            .Join(context.WorkOrders, entry => entry.WorkOrderId, work => work.Id,
                (entry, work) => new { Entry = entry, work.FacilityId })
            .ToListAsync(cancellationToken);
        foreach (var row in running.Where(row => !AssignmentRules.IsTechnician(grants, row.FacilityId)))
        {
            Stop(row.Entry);
        }
    }

    internal static int MinutesBetween(DateTimeOffset startedAt, DateTimeOffset endedAt) =>
        (int)Math.Round((endedAt - startedAt).TotalMinutes, MidpointRounding.AwayFromZero);

    /// <summary>The database refuses a second running timer of the same person.</summary>
    internal TimeEntry Start(WorkOrder work, Guid userId)
    {
        var entry = new TimeEntry
        {
            Id = Guid.CreateVersion7(),
            TenantId = work.TenantId,
            WorkOrderId = work.Id,
            UserId = userId,
            Kind = TimeEntryKind.Timer,
            StartedAt = clock.GetUtcNow(),
        };
        context.Add(entry);
        return entry;
    }

    /// <summary>Whoever may no longer see a type does not go on collecting time for it.</summary>
    internal async Task StopOutsideAsync(
        Guid userId, IReadOnlyCollection<Guid> workTypeIds, CancellationToken cancellationToken)
    {
        var running = await context.TimeEntries.Where(entry => entry.UserId == userId && entry.EndedAt == null
            && context.WorkOrders.Any(work => work.Id == entry.WorkOrderId && !workTypeIds.Contains(work.WorkTypeId)))
            .ToListAsync(cancellationToken);
        running.ForEach(Stop);
    }

    internal async Task StopAsync(Guid workOrderId, CancellationToken cancellationToken)
    {
        var running = await context.TimeEntries
            .Where(entry => entry.WorkOrderId == workOrderId && entry.EndedAt == null).ToListAsync(cancellationToken);
        running.ForEach(Stop);
    }

    /// <summary>The same for work that lost its permit at an earlier moment. No minute after that moment is counted.</summary>
    internal async Task StopAsync(Guid workOrderId, DateTimeOffset endedAt, CancellationToken cancellationToken)
    {
        var running = await context.TimeEntries
            .Where(entry => entry.WorkOrderId == workOrderId && entry.EndedAt == null).ToListAsync(cancellationToken);
        running.ForEach(entry => Stop(entry, endedAt > entry.StartedAt ? endedAt : entry.StartedAt));
    }

    /// <summary>Stops the timers on this sensitive work of everybody who is in none of the teams that handle it.</summary>
    internal async Task StopForeignAsync(IQueryable<WorkOrder> sensitive, CancellationToken cancellationToken)
    {
        var running = await context.TimeEntries
            .Where(entry => entry.EndedAt == null && sensitive.Any(work => work.Id == entry.WorkOrderId
                && !context.RequestCategoryTeams.Any(link =>
                    link.CategoryId == work.CategoryId && link.FacilityId == work.FacilityId
                    && context.TeamMembers.Any(member => member.TeamId == link.TeamId && context.Memberships.Any(
                        person => person.Id == member.MembershipId && person.UserId == entry.UserId)))))
            .ToListAsync(cancellationToken);
        running.ForEach(Stop);
    }

    private void Stop(TimeEntry entry) => Stop(entry, clock.GetUtcNow());

    private static void Stop(TimeEntry entry, DateTimeOffset endedAt)
    {
        entry.EndedAt = endedAt;
        entry.Minutes = MinutesBetween(entry.StartedAt, endedAt);
    }
}
