using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// Brings the unfinished work of sensitive categories in step after the teams that handle it have changed. The caller holds
/// the organization, calls <see cref="HoldAsync"/> before the change, stores the change, and then calls
/// <see cref="SettleAsync"/>.
/// </summary>
public sealed class SensitiveHandover(
    ProteoDbContext context, WorkTimer timer, SlaClock slaClock, BookingKeeper bookings, VisitCloser visits,
    EventRecorder events)
{
    /// <summary>
    /// Holds the unfinished work of these categories and then the categories. Everybody else who writes work also takes the
    /// work first and its category second.
    /// </summary>
    /// <param name="facilityId">Only the work of this facility, or of all of them when it is left out.</param>
    internal async Task HoldAsync(Guid[] categoryIds, Guid? facilityId, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM org.work_orders
            WHERE category_id = ANY({categoryIds}) AND ({facilityId}::uuid IS NULL OR facility_id = {facilityId})
                AND status NOT IN ('Closed', 'Cancelled', 'Rejected')
            ORDER BY id FOR NO KEY UPDATE
            """, cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.request_categories WHERE id = ANY({categoryIds}) ORDER BY id FOR NO KEY UPDATE",
            cancellationToken);
        try
        {
            // Work that got the category in between. Whoever holds it may already wait for the category, so do not wait here.
            await context.Database.ExecuteSqlAsync(
                $"""
                SELECT 1 FROM org.work_orders
                WHERE category_id = ANY({categoryIds}) AND ({facilityId}::uuid IS NULL OR facility_id = {facilityId})
                    AND status NOT IN ('Closed', 'Cancelled', 'Rejected')
                ORDER BY id FOR NO KEY UPDATE NOWAIT
                """, cancellationToken);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }

    /// <summary>
    /// Repeated work goes without a category that is out of use. When that category becomes sensitive, the work gets it back,
    /// and so does the corrective, dependent and repeated work that was made from it, on every level: they say the same as the
    /// source, which is hidden from now on. Work that was only linked belongs to somebody else and stays as it is. The caller
    /// holds the category, so nothing new comes in between.
    /// </summary>
    internal async Task RestoreAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        try
        {
            // Whoever holds one of them may already wait for the category, so do not wait here.
            await context.Database.ExecuteSqlAsync(
                $"""
                WITH RECURSIVE made AS (
                    SELECT copy.id FROM org.work_orders copy JOIN org.work_orders source ON source.id = copy.recurs_from_id
                    WHERE source.category_id = {categoryId} AND copy.category_id IS NULL
                    UNION
                    SELECT next.id
                    FROM made JOIN (
                        SELECT work_order_id AS origin_id, corrective_work_order_id AS made_id FROM org.findings
                        UNION ALL
                        SELECT main_work_order_id, work_order_id FROM org.work_order_dependencies WHERE is_opened
                        UNION ALL
                        SELECT recurs_from_id, id FROM org.work_orders WHERE recurs_from_id IS NOT NULL
                    ) step ON step.origin_id = made.id JOIN org.work_orders next ON next.id = step.made_id
                    WHERE next.category_id IS NULL
                ), held AS (
                    SELECT id FROM org.work_orders WHERE category_id IS NULL AND id IN (SELECT id FROM made)
                    ORDER BY id FOR NO KEY UPDATE NOWAIT
                )
                UPDATE org.work_orders SET category_id = {categoryId}, version = version + 1
                WHERE id IN (SELECT id FROM held)
                """, cancellationToken);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }

    /// <summary>
    /// Refuses a change that leaves unfinished work to nobody, takes the work from everybody who may no longer read it, and
    /// stops their timers. The caller saves.
    /// </summary>
    internal async Task SettleAsync(
        Guid actorUserId, Guid[] categoryIds, Guid? facilityId, CancellationToken cancellationToken)
    {
        var unfinished = context.WorkOrders.Where(row =>
            categoryIds.Contains(row.CategoryId!.Value) && (facilityId == null || row.FacilityId == facilityId)
            && row.Status != WorkOrderStatus.Closed && row.Status != WorkOrderStatus.Cancelled
            && row.Status != WorkOrderStatus.Rejected);
        var staffed = context.HandlingTeams().Where(link => context.TeamMembers.Any(member =>
            member.TeamId == link.TeamId
            && context.Memberships.Any(person => person.Id == member.MembershipId && person.IsActive)));
        if (await unfinished.AnyAsync(
            row => !staffed.Any(link => link.CategoryId == row.CategoryId && link.FacilityId == row.FacilityId),
            cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "request_category.site_without_team");
        }

        var foreign = await unfinished.Where(row =>
            row.DepartmentId != null
            || (row.TeamId != null && !context.RequestCategoryTeams.Any(
                link => link.CategoryId == row.CategoryId && link.TeamId == row.TeamId))
            || (row.AssigneeId != null && !context.RequestCategoryTeams.Any(
                link => link.CategoryId == row.CategoryId && link.FacilityId == row.FacilityId
                    && context.TeamMembers.Any(
                        member => member.TeamId == link.TeamId && member.MembershipId == row.AssigneeId))))
            .ToListAsync(cancellationToken);
        foreach (var work in foreign)
        {
            await TakeOffAsync(work, actorUserId, cancellationToken);
        }

        await timer.StopForeignAsync(unfinished, cancellationToken);
    }

    private async Task TakeOffAsync(WorkOrder work, Guid actorUserId, CancellationToken cancellationToken)
    {
        var move = new AssignmentRecord(null, null);
        if (work.AssigneeId is { } assigneeId && !await context.Memberships
            .WhoMayHandle(context, work.CategoryId, work.FacilityId)
            .AnyAsync(member => member.Id == assigneeId, cancellationToken))
        {
            move = new AssignmentRecord(assigneeId, null);
            work.AssigneeId = null;
            await visits.CloseForeignAsync(work.Id, actorUserId, cancellationToken);

            // Postponed work and work that waits for its review stay so. They need nobody at the moment.
            if (WorkOrderRules.Allows(work.Status, WorkOrderAction.Assign))
            {
                work.Status = WorkOrderRules.StatusFor(null);
            }
        }

        if (work.TeamId is { } teamId && !await context.RequestCategoryTeams.AnyAsync(
            link => link.CategoryId == work.CategoryId && link.TeamId == teamId, cancellationToken))
        {
            work.TeamId = null;
        }

        work.DepartmentId = null;
        await slaClock.FollowAsync(work, cancellationToken);
        await bookings.FollowAsync(work, cancellationToken);
        work.Version++;
        events.Audit("work_order.assigned", WorkOrder.Subject, work.Id, actorUserId, move);
    }
}
