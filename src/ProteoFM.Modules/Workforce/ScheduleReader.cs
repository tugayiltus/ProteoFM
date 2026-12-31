using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <param name="From">The first day in the time zone of the site. Left out: today.</param>
/// <param name="Days">How many days, from 1 to 42.</param>
/// <param name="MemberId">Only this person.</param>
public sealed record CapacityFilter(
    Guid FacilityId, Guid? TeamId = null, Guid? DepartmentId = null, string? Search = null, DateOnly? From = null,
    int? Days = null, Guid? MemberId = null);

/// <param name="Work">Null when the planner may not see the work. The time is taken all the same.</param>
/// <param name="ShiftOn">The day on which the shift starts.</param>
public sealed record CapacityBooking(
    Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt, Guid ShiftId, DateOnly ShiftOn, bool IsAutomatic,
    int Version, CapacityWork? Work);

public sealed record CapacityWork(
    Guid Id, string Number, string Title, WorkOrderStatus Status, WorkPriority Priority, Guid FacilityId, int Version)
{
    internal static CapacityWork Of(WorkOrder work) => new(
        work.Id, work.Number, work.Title, work.Status, work.Priority, work.FacilityId, work.Version);
}

/// <summary>Time that the person really worked, beside the time that was planned.</summary>
/// <param name="EndedAt">Empty while the timer runs.</param>
/// <param name="Work">Null when the planner may not see the work.</param>
public sealed record WorkedTime(Guid Id, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, CapacityWork? Work);

/// <param name="Shifts">The shifts that start on one of the days.</param>
/// <param name="Worked">What the timers and the entries by hand say about the same days, for work at the same site.</param>
public sealed record PersonCapacity(
    Guid Id, string Name, IReadOnlyList<ShiftLoad> Shifts, IReadOnlyList<AbsenceItem> Absences,
    IReadOnlyList<CapacityBooking> Bookings, IReadOnlyList<WorkedTime> Worked);

/// <param name="TimeZone">The days and the shifts belong to this time zone.</param>
public sealed record Capacity(
    string TimeZone, DateOnly From, int Days, IReadOnlyList<PersonCapacity> Items, int Total);

/// <summary>Which work the pool shows.</summary>
public enum PoolKind
{
    /// <summary>Work that has no person.</summary>
    Unassigned,

    /// <summary>Work that has a person and no time.</summary>
    Unscheduled,
}

public sealed record PoolFilter(
    Guid FacilityId, PoolKind Kind = PoolKind.Unassigned, Guid? TeamId = null, Guid? DepartmentId = null,
    Guid? WorkTypeId = null, string? Search = null);

/// <param name="Skills">The names of the skills that the work needs.</param>
/// <param name="CheckCode">Why the assistant found nobody or leaves the work alone, as an error code.</param>
public sealed record PoolItem(
    WorkOrderItem Work, Guid WorkTypeId, Guid? AssigneeId, int? EstimateMinutes, IReadOnlyList<string> Skills,
    string? CheckCode);

/// <summary>Reads who has time, and which work waits for a time.</summary>
public sealed class ScheduleReader(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, WorkforceService workforce,
    PersonTimeReader times, BookingRules rules, WorkOrderReader reader, TimeProvider clock)
{
    private const int LongestView = 42;

    public Task<Capacity> ReadCapacityAsync(
        ActiveSession active, CapacityFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(
            active, (grants, token) => ReadCapacityAsync(active, grants, filter, page, token), cancellationToken);
    }

    /// <summary>The same inside a transaction that is already open.</summary>
    /// <param name="dayField">What the caller calls the first day.</param>
    internal async Task<Capacity> ReadCapacityAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, CapacityFilter filter, PageRequest page,
        CancellationToken cancellationToken, string dayField = "from")
    {
        var days = filter.Days ?? 1;
        if (days is < 1 or > LongestView)
        {
            throw FieldChecks.NotSupported("days");
        }

        RequireFacility(grants, filter.FacilityId);
        var members = assignments.TechniciansOf(filter.FacilityId, default);
        if (filter.MemberId is { } memberId)
        {
            members = members.Where(member => member.Id == memberId);
        }

        if (filter.TeamId is { } teamId)
        {
            members = members.Where(member => context.TeamMembers.Any(
                row => row.TeamId == teamId && row.MembershipId == member.Id));
        }

        if (filter.DepartmentId is { } departmentId)
        {
            members = members.Where(member => context.DepartmentMembers.Any(
                row => row.DepartmentId == departmentId && row.MembershipId == member.Id));
        }

        var rows = workforce.Named(members, filter.Search, active.Language);
        var people = await rows.Skip(page.Offset).Take(page.Size).ToListAsync(cancellationToken);
        var zone = await times.ZoneOfAsync(filter.FacilityId, cancellationToken);
        var now = clock.GetUtcNow();
        var from = filter.From ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        // A year on each side, so that the arithmetic of the days stays possible.
        if (from < DateOnly.FromDateTime(now.UtcDateTime).AddYears(-5)
            || from > DateOnly.FromDateTime(now.UtcDateTime).AddYears(5))
        {
            throw FieldChecks.NotSupported(dayField);
        }

        var ids = people.ConvertAll(row => row.Id);
        var found = await times.ReadAsync(filter.FacilityId, ids, from, from.AddDays(days - 1), zone, cancellationToken);
        var begin = WorkingTime.ToUtc(from, 0, zone);
        var end = WorkingTime.ToUtc(from.AddDays(days), 0, zone);
        var absences = (await context.Absences.AsNoTracking()
            .Where(row => ids.Contains(row.MembershipId) && row.EndsAt > begin && row.StartsAt < end)
            .OrderBy(row => row.StartsAt).ToListAsync(cancellationToken)).ToLookup(row => row.MembershipId);
        var outside = (await context.OutsideAvailabilities.AsNoTracking().Where(OutsidePlan.IsAway)
            .Where(row => ids.Contains(row.MembershipId) && row.EndsAt > begin && row.StartsAt < end)
            .OrderBy(row => row.StartsAt).ToListAsync(cancellationToken)).ToLookup(row => row.MembershipId);
        var bookings = await ReadBookingsAsync(active, grants, ids, begin, end, cancellationToken);
        var worked = await ReadWorkedAsync(active, grants, filter.FacilityId, ids, begin, end, cancellationToken);
        return new Capacity(
            zone.Id, from, days,
            [.. people.Select(person => new PersonCapacity(
                person.Id, person.Name,
                [.. found[person.Id].Shifts.Select(shift => found[person.Id].LoadOf(shift, now))],
                [
                    .. absences[person.Id].Select(row => new AbsenceItem(row.Id, row.StartsAt, row.EndsAt)),
                    .. outside[person.Id].Select(row => new AbsenceItem(row.Id, row.StartsAt, row.EndsAt, true)),
                ],
                [.. bookings[person.Id]], [.. worked[person.Id]]))],
            await rows.CountAsync(cancellationToken));
    }

    public Task<Page<PoolItem>> ReadPoolAsync(
        ActiveSession active, PoolFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            RequireFacility(grants, filter.FacilityId);
            var isUnassigned = filter.Kind is PoolKind.Unassigned;
            // The same states as in WorkOrderRules.Allows for an assignment.
            var rows = (await reader.QueryAsync(
                grants, active.UserId,
                new WorkOrderFilter(
                    filter.Search, FacilityId: filter.FacilityId, TeamId: filter.TeamId,
                    DepartmentId: filter.DepartmentId, WorkTypeId: filter.WorkTypeId),
                token))
                .Where(row => row.SampleSetId == null
                    && (row.Status == WorkOrderStatus.Open || row.Status == WorkOrderStatus.Assigned
                        || row.Status == WorkOrderStatus.Viewed || row.Status == WorkOrderStatus.InProgress
                        || row.Status == WorkOrderStatus.OnHold)
                    && (row.AssigneeId == null) == isUnassigned
                    && !context.Bookings.Any(booking => booking.WorkOrderId == row.Id && booking.ReleasedAt == null));
            var found = await rows.OrderBy(row => row.DueAt == null).ThenBy(row => row.DueAt)
                .ThenBy(row => row.Year).ThenBy(row => row.Sequence)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var ids = found.ConvertAll(row => row.Id);
            var checks = await context.AssignmentChecks.AsNoTracking().Where(row => ids.Contains(row.WorkOrderId))
                .ToDictionaryAsync(row => row.WorkOrderId, row => row.Code, token);
            var skills = await rules.SkillsForAsync([.. found.Select(row => row.WorkTypeId).Distinct()], token);
            var items = (await reader.ToItemsAsync(found, token)).ToDictionary(row => row.Id);
            return new Page<PoolItem>(
                [.. found.Select(row => new PoolItem(
                    items[row.Id], row.WorkTypeId, row.AssigneeId, row.EstimateMinutes,
                    [.. skills.Where(skill => skill.WorkTypeIds.Contains(row.WorkTypeId)).Select(skill => skill.Name)],
                    checks.GetValueOrDefault(row.Id)))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    internal static void RequireFacility(IReadOnlyCollection<AccessGrant> grants, Guid facilityId)
    {
        if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private async Task<ILookup<Guid, CapacityBooking>> ReadBookingsAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, List<Guid> people, DateTimeOffset begin,
        DateTimeOffset end, CancellationToken cancellationToken)
    {
        // One more day for the night shift of the last day.
        var last = end.AddDays(1);
        var rows = await context.Bookings.AsNoTracking()
            .Where(row => people.Contains(row.MembershipId) && row.ReleasedAt == null
                && row.EndsAt > begin && row.StartsAt < last)
            .OrderBy(row => row.StartsAt).ToListAsync(cancellationToken);
        var works = await ReadSeenAsync(active, grants, rows.ConvertAll(row => row.WorkOrderId), cancellationToken);
        return rows.ToLookup(row => row.MembershipId, row => new CapacityBooking(
            row.Id, row.StartsAt, row.EndsAt, row.ShiftId, row.ShiftOn, row.IsAutomatic, row.Version,
            works.GetValueOrDefault(row.WorkOrderId)));
    }

    /// <summary>The site of the work counts, so that nobody learns here what a person does at another site.</summary>
    private async Task<ILookup<Guid, WorkedTime>> ReadWorkedAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid facilityId, List<Guid> people,
        DateTimeOffset begin, DateTimeOffset end, CancellationToken cancellationToken)
    {
        var rows = await (from entry in context.TimeEntries
                          join member in context.Memberships on entry.UserId equals member.UserId
                          where people.Contains(member.Id) && entry.StartedAt < end
                              && (entry.EndedAt == null || entry.EndedAt > begin)
                              && context.WorkOrders.Any(
                                  work => work.Id == entry.WorkOrderId && work.FacilityId == facilityId)
                          orderby entry.StartedAt, entry.Id
                          select new { MemberId = member.Id, entry.Id, entry.StartedAt, entry.EndedAt, entry.WorkOrderId })
            .ToListAsync(cancellationToken);
        var works = await ReadSeenAsync(active, grants, rows.ConvertAll(row => row.WorkOrderId), cancellationToken);
        return rows.ToLookup(row => row.MemberId, row => new WorkedTime(
            row.Id, row.StartedAt, row.EndedAt, works.GetValueOrDefault(row.WorkOrderId)));
    }

    private Task<Dictionary<Guid, CapacityWork>> ReadSeenAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, List<Guid> workIds,
        CancellationToken cancellationToken) =>
        reader.Visible(grants, active.UserId).AsNoTracking().Where(row => workIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, CapacityWork.Of, cancellationToken);
}
