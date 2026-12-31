using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Workforce;

/// <summary>Who decides about the time that a person is away (ADR-0061). Leave and absences ask the same rule.</summary>
public sealed class LeavePlanners(ProteoDbContext context)
{
    /// <summary>
    /// Two people look at the time somebody is away, unless nobody else can decide about it. An absence that a person
    /// writes or removes for themselves would otherwise go around the decision about their leave.
    /// </summary>
    internal async Task RequireOtherAsync(ActiveSession active, Guid membershipId, CancellationToken cancellationToken)
    {
        if (await context.Memberships.AnyAsync(
                row => row.Id == membershipId && row.UserId == active.UserId, cancellationToken)
            && (await ReadAsync(membershipId, active.UserId, cancellationToken)).Count > 0)
        {
            throw ScheduleRefusals.Refuse(ScheduleRefusals.OwnLeave);
        }
    }

    /// <summary>
    /// The other active planners of the sites where the person works. For a site without another planner, everybody else
    /// who may manage work there.
    /// </summary>
    internal async Task<IReadOnlyList<Guid>> ReadAsync(
        Guid membershipId, Guid exceptUserId, CancellationToken cancellationToken)
    {
        var sites = await SitesOf(membershipId).Select(site => site.Id).ToListAsync(cancellationToken);
        var holders = await (
            from grant in context.HoldersOf(Permission.ManageWorkOrders)
            join member in context.Memberships on grant.MembershipId equals member.Id
            where member.IsActive && member.UserId != exceptUserId
            select new
            {
                member.UserId,
                grant.FacilityId,
                IsPlanner = context.RoleAssignments.Any(row => row.MembershipId == member.Id && row.Role == Role.Planner
                    && (row.FacilityId == null || row.FacilityId == grant.FacilityId)),
            }).ToListAsync(cancellationToken);
        return
        [
            .. sites.SelectMany(id =>
            {
                var here = holders.FindAll(row => row.FacilityId is null || row.FacilityId == id);
                return here.Exists(row => row.IsPlanner) ? here.FindAll(row => row.IsPlanner) : here;
            }).Select(row => row.UserId).Distinct(),
        ];
    }

    /// <summary>The sites where the person does work.</summary>
    internal IQueryable<Facility> SitesOf(Guid membershipId) =>
        context.Facilities.Where(site => context.RoleAssignments.Any(grant => grant.MembershipId == membershipId
            && grant.Role == Role.Technician && (grant.FacilityId == null || grant.FacilityId == site.Id)));

    /// <summary>
    /// The days as points in time. The sites of a person can lie in different time zones, so the leave begins with the
    /// first of them and ends with the last.
    /// </summary>
    internal async Task<TimeSlot> PeriodOfAsync(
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
}
