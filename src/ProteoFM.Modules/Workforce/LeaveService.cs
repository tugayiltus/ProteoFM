using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <param name="LastDay">Belongs to the leave.</param>
public sealed record NewLeaveRequest(DateOnly FirstDay, DateOnly LastDay);

public sealed record LeaveDecision([property: JsonRequired] int Version, [property: JsonRequired] bool IsApproved);

public sealed record LeaveCancellation([property: JsonRequired] int Version);

/// <param name="DecidedAt">When a planner approved or rejected it.</param>
public sealed record LeaveItem(
    Guid Id, Guid MembershipId, string Name, DateOnly FirstDay, DateOnly LastDay, LeaveStatus Status,
    DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, int Version);

/// <summary>
/// Leave of technicians. A person asks, a planner of one of the sites of the person decides. The approval makes an absence
/// and leaves every booking as it is (ADR-0061).
/// </summary>
public sealed class LeaveService(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, BookingRules rules,
    LeaveImpactReader impact, PersonDirectory people, IdempotencyGuard idempotency, EventRecorder events,
    Notifier notifier, TimeProvider clock)
{
    private const string Subject = "leave_request";
    private const int LongestDays = 366;

    public Task<LeaveItem> AskAsync(
        ActiveSession active, NewLeaveRequest request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (request.FirstDay < today.AddYears(-1) || request.FirstDay > today.AddYears(2))
        {
            throw FieldChecks.NotSupported("firstDay");
        }

        if (request.LastDay < request.FirstDay || request.LastDay >= request.FirstDay.AddDays(LongestDays))
        {
            throw FieldChecks.NotSupported("lastDay");
        }

        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            if (!grants.Any(grant => grant.Role == Role.Technician))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var membershipId = await OwnIdAsync(active, token);
            await rules.HoldPersonAsync(membershipId, token);
            if ((await PeriodOfAsync(membershipId, request.FirstDay, request.LastDay, token)).EndsAt <= now)
            {
                throw FieldChecks.NotSupported("lastDay");
            }

            if (await context.LeaveRequests.AnyAsync(
                row => row.MembershipId == membershipId
                    && (row.Status == LeaveStatus.Waiting || row.Status == LeaveStatus.Approved)
                    && row.FirstDay <= request.LastDay && row.LastDay >= request.FirstDay, token))
            {
                throw ScheduleRefusals.Refuse(ScheduleRefusals.LeaveOverlap);
            }

            var leave = new LeaveRequest
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                MembershipId = membershipId,
                FirstDay = request.FirstDay,
                LastDay = request.LastDay,
                CreatedAt = now,
            };
            context.Add(leave);
            events.Audit("leave_request.created", Subject, leave.Id, active.UserId);
            notifier.NotifyAboutLeave(
                leave.Id, $"leave_requested:{leave.Id}", active.UserId,
                (await PlannersOfAsync(membershipId, active.UserId, token))
                    .Select(user => new NotificationTarget(user, NotificationKind.LeaveRequested)));
            idempotency.Complete(key, $"{collection}/{leave.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync([leave], token))[0];
        }, cancellationToken);
    }

    public Task<Page<LeaveItem>> ListOwnAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var membershipId = await OwnIdAsync(active, token);
            return await PageAsync(
                context.LeaveRequests.AsNoTracking().Where(row => row.MembershipId == membershipId), page, token);
        }, cancellationToken);
    }

    public Task<Page<LeaveItem>> ListAsync(
        ActiveSession active, Guid facilityId, LeaveStatus? status, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, (scope, token) =>
        {
            WorkforceService.RequireScope(scope, facilityId);
            var technicians = assignments.TechniciansOf(facilityId);
            return PageAsync(
                context.LeaveRequests.AsNoTracking()
                    .Where(row => (status == null || row.Status == status)
                        && technicians.Any(member => member.Id == row.MembershipId)),
                page, token);
        }, cancellationToken);
    }

    /// <summary>What the leave means for the work, as it is now.</summary>
    public Task<LeaveImpact> ReadImpactAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var leave = await FindForPlannerAsync(grants, id, token);
            return await impact.ReadAsync(
                active, grants, (await DescribeAsync([leave], token))[0],
                await PeriodOfAsync(leave.MembershipId, leave.FirstDay, leave.LastDay, token), token);
        }, cancellationToken);
    }

    /// <summary>Decides, and says what the leave means for the work at this moment.</summary>
    public Task<LeaveImpact> DecideAsync(
        ActiveSession active, Guid id, LeaveDecision decision, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(decision);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var leave = await FindForPlannerAsync(grants, id, token);
            // No booking of the person comes in between, so the answer names all work that is in the way.
            await rules.HoldPersonAsync(leave.MembershipId, token);
            await context.Entry(leave).ReloadAsync(token);
            RequireVersion(leave, decision.Version);
            await RequireOtherPlannerAsync(active, leave.MembershipId, token);
            var now = clock.GetUtcNow();
            var period = await PeriodOfAsync(leave.MembershipId, leave.FirstDay, leave.LastDay, token);
            if (leave.Status is not LeaveStatus.Waiting || (decision.IsApproved && period.EndsAt <= now))
            {
                throw ScheduleRefusals.Refuse(ScheduleRefusals.LeaveClosed);
            }

            if (decision.IsApproved)
            {
                var absence = new Absence
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    MembershipId = leave.MembershipId,
                    StartsAt = period.StartsAt,
                    EndsAt = period.EndsAt,
                    CreatedAt = now,
                };
                context.Add(absence);
                leave.Status = LeaveStatus.Approved;
                leave.AbsenceId = absence.Id;
                leave.Version++;
            }
            else
            {
                leave.Close(LeaveStatus.Rejected);
            }

            leave.DecidedBy = active.UserId;
            leave.DecidedAt = now;
            events.Audit(
                decision.IsApproved ? "leave_request.approved" : "leave_request.rejected", Subject, id, active.UserId);
            var asker = await context.Memberships.Where(member => member.Id == leave.MembershipId)
                .Select(member => member.UserId).SingleAsync(token);
            notifier.NotifyAboutLeave(
                id, $"leave_decided:{id}", active.UserId,
                [new NotificationTarget(
                    asker, decision.IsApproved ? NotificationKind.LeaveApproved : NotificationKind.LeaveRejected)]);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await impact.ReadAsync(
                active, grants, (await DescribeAsync([leave], token))[0], period, token);
        }, cancellationToken);
    }

    /// <summary>The person takes the leave back, before or after the decision. The time is free again.</summary>
    public Task<LeaveItem> CancelAsync(
        ActiveSession active, Guid id, LeaveCancellation request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var membershipId = await OwnIdAsync(active, token);
            await rules.HoldPersonAsync(membershipId, token);
            var leave = await context.LeaveRequests.SingleOrDefaultAsync(
                row => row.Id == id && row.MembershipId == membershipId, token) ?? throw NotFound();
            RequireVersion(leave, request.Version);
            if (leave.Status is not (LeaveStatus.Waiting or LeaveStatus.Approved))
            {
                throw ScheduleRefusals.Refuse(ScheduleRefusals.LeaveClosed);
            }

            if (leave.AbsenceId is { } absenceId)
            {
                var absence = await context.Absences.SingleAsync(row => row.Id == absenceId, token);
                if (absence.EndsAt <= clock.GetUtcNow())
                {
                    throw ScheduleRefusals.Refuse(ScheduleRefusals.LeaveClosed);
                }

                context.Remove(absence);
            }

            leave.Close(LeaveStatus.Cancelled);
            events.Audit("leave_request.cancelled", Subject, id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync([leave], token))[0];
        }, cancellationToken);
    }

    private static void RequireVersion(LeaveRequest leave, int version)
    {
        if (leave.Version != version)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private Task<Guid> OwnIdAsync(ActiveSession active, CancellationToken cancellationToken) =>
        context.Memberships.Where(member => member.UserId == active.UserId).Select(member => member.Id)
            .SingleAsync(cancellationToken);

    /// <summary>Two people look at a leave, unless nobody else can decide about it.</summary>
    private async Task RequireOtherPlannerAsync(
        ActiveSession active, Guid membershipId, CancellationToken cancellationToken)
    {
        if (await OwnIdAsync(active, cancellationToken) == membershipId
            && (await PlannersOfAsync(membershipId, active.UserId, cancellationToken)).Count > 0)
        {
            throw ScheduleRefusals.Refuse(ScheduleRefusals.OwnLeave);
        }
    }

    /// <summary>
    /// The other active planners of the sites where the person works. For a site without another planner, everybody else
    /// who may manage work there.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> PlannersOfAsync(
        Guid membershipId, Guid exceptUserId, CancellationToken cancellationToken)
    {
        var sites = await SitesOf(membershipId).Select(site => site.Id).ToListAsync(cancellationToken);
        var roles = AccessRules.RolesWith(Permission.ManageWorkOrders);
        var holders = await (
            from grant in context.RoleAssignments
            join member in context.Memberships on grant.MembershipId equals member.Id
            where member.IsActive && member.UserId != exceptUserId && roles.Contains(grant.Role)
            select new { member.UserId, grant.Role, grant.FacilityId }).ToListAsync(cancellationToken);
        return
        [
            .. sites.SelectMany(id =>
            {
                var here = holders.FindAll(row => row.FacilityId is null || row.FacilityId == id);
                return here.Exists(row => row.Role == Role.Planner) ? here.FindAll(row => row.Role == Role.Planner) : here;
            }).Select(row => row.UserId).Distinct(),
        ];
    }

    private IQueryable<Facility> SitesOf(Guid membershipId) =>
        context.Facilities.Where(site => context.RoleAssignments.Any(grant => grant.MembershipId == membershipId
            && grant.Role == Role.Technician && (grant.FacilityId == null || grant.FacilityId == site.Id)));

    private async Task<LeaveRequest> FindForPlannerAsync(
        IReadOnlyCollection<Grant> grants, Guid id, CancellationToken cancellationToken)
    {
        var scope = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        var technicians = WorkforceService.TechniciansIn(context, scope);
        return await context.LeaveRequests.SingleOrDefaultAsync(
            row => row.Id == id && technicians.Any(member => member.Id == row.MembershipId), cancellationToken)
            ?? throw NotFound();
    }

    /// <summary>
    /// The days as points in time. The sites of a person can lie in different time zones, so the leave begins with the
    /// first of them and ends with the last.
    /// </summary>
    private async Task<TimeSlot> PeriodOfAsync(
        Guid membershipId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var names = await SitesOf(membershipId).Select(site => site.TimeZone).Distinct().ToListAsync(cancellationToken);
        List<TimeZoneInfo> zones = names.Count == 0
            ? [TimeZoneInfo.Utc]
            : names.ConvertAll(TimeZoneInfo.FindSystemTimeZoneById);
        return new TimeSlot(
            zones.Min(zone => WorkingTime.ToUtc(first, 0, zone)),
            zones.Max(zone => WorkingTime.ToUtc(last.AddDays(1), 0, zone)));
    }

    private async Task<Page<LeaveItem>> PageAsync(
        IQueryable<LeaveRequest> rows, PageRequest page, CancellationToken cancellationToken)
    {
        var found = await rows.OrderByDescending(row => row.FirstDay).ThenBy(row => row.Id)
            .Skip(page.Offset).Take(page.Size).ToListAsync(cancellationToken);
        return new Page<LeaveItem>(
            await DescribeAsync(found, cancellationToken), await rows.CountAsync(cancellationToken));
    }

    private async Task<IReadOnlyList<LeaveItem>> DescribeAsync(
        List<LeaveRequest> rows, CancellationToken cancellationToken)
    {
        var names = (await people.ReadAsync([.. rows.Select(row => row.MembershipId).Distinct()], cancellationToken))
            .ToDictionary(row => row.Id, row => row.Name);
        return [.. rows.Select(row => new LeaveItem(
            row.Id, row.MembershipId, names[row.MembershipId], row.FirstDay, row.LastDay, row.Status, row.CreatedAt,
            row.DecidedAt, row.Version))];
    }
}
