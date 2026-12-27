using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>Work whose person cannot do it any more as it is planned.</summary>
/// <param name="Reason">The first condition that is not fulfilled, as an error code.</param>
/// <param name="BookingId">Left out when the work has a person and no time.</param>
public sealed record AffectedWork(
    CapacityWork Work, Guid AssigneeId, string AssigneeName, string Reason, Guid? BookingId, int? BookingVersion,
    DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, DateTimeOffset? DueAt);

/// <summary>
/// Compares the plan of a site with what holds now. Roles, qualifications, zones, shifts and leave change without the
/// work, so nobody can forget to write this list. It hands nothing over: a planner assigns the work again (ADR-0061).
/// </summary>
public sealed class AffectedWorkReader(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, PersonTimeReader times,
    PersonRulesReader persons, WorkOrderReader reader, PersonDirectory people, TimeProvider clock)
{
    public Task<Page<AffectedWork>> ListAsync(
        ActiveSession active, Guid facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            ScheduleReader.RequireFacility(grants, facilityId);
            var found = await FindAsync(active, grants, facilityId, token);
            var shown = found.Skip(page.Offset).Take(page.Size).ToList();
            var names = (await people.ReadAsync([.. shown.Select(row => row.Work.AssigneeId!.Value).Distinct()], token))
                .ToDictionary(row => row.Id, row => row.Name);
            return new Page<AffectedWork>(
                [.. shown.Select(row => new AffectedWork(
                    CapacityWork.Of(row.Work), row.Work.AssigneeId!.Value, names[row.Work.AssigneeId.Value], row.Reason,
                    row.Booking?.Id, row.Booking?.Version, row.Booking?.StartsAt, row.Booking?.EndsAt, row.Work.DueAt))],
                found.Count);
        }, cancellationToken);
    }

    private async Task<List<Affected>> FindAsync(
        ActiveSession active, IReadOnlyCollection<Grant> grants, Guid facilityId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var running = context.Visits.Where(Visit.IsRunning);
        // The same states as in WorkOrderRules.Allows for an assignment. Whoever is there at the moment does the work.
        var works = await reader.Visible(grants, active.UserId).AsNoTracking()
            .Where(row => row.FacilityId == facilityId && row.SampleSetId == null && row.AssigneeId != null
                && (row.Status == WorkOrderStatus.Assigned || row.Status == WorkOrderStatus.Viewed
                    || row.Status == WorkOrderStatus.InProgress || row.Status == WorkOrderStatus.OnHold)
                && !context.Bookings.Any(booking => booking.WorkOrderId == row.Id
                    && running.Any(visit => visit.BookingId == booking.Id)))
            .ToListAsync(cancellationToken);
        if (works.Count == 0)
        {
            return [];
        }

        var ids = works.ConvertAll(row => row.Id);
        var bookings = await context.Bookings.AsNoTracking()
            .Where(row => ids.Contains(row.WorkOrderId) && row.ReleasedAt == null)
            .ToDictionaryAsync(row => row.WorkOrderId, cancellationToken);
        // A time that is over says nothing about now.
        works.RemoveAll(row => bookings.TryGetValue(row.Id, out var booking) && booking.EndsAt <= now);
        var plans = works.ConvertAll(row => new Plan(
            row, bookings.GetValueOrDefault(row.Id),
            bookings.TryGetValue(row.Id, out var booking)
                ? new TimeSlot(booking.StartsAt, booking.EndsAt)
                : DeputyFinder.DueTimeOf(row, now)));
        if (plans.Count == 0)
        {
            return [];
        }

        var zone = await times.ZoneOfAsync(facilityId, cancellationToken);
        List<Guid> assignees = [.. works.Select(row => row.AssigneeId!.Value).Distinct()];
        var time = await times.ReadAsync(
            facilityId, assignees, DayOf(plans.Min(plan => plan.Time.StartsAt)).AddDays(-1),
            DayOf(plans.Max(plan => plan.Time.EndsAt)), zone, cancellationToken);
        var rules = await persons.ReadAsync(
            facilityId, assignees, works.Select(row => row.LocationId), zone, cancellationToken);
        var allowed = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var work in works.DistinctBy(row => row.CategoryId))
        {
            allowed[work.CategoryId ?? Guid.Empty] = await assignments.TechniciansFor(work)
                .Where(member => assignees.Contains(member.Id)).Select(member => member.Id)
                .ToHashSetAsync(cancellationToken);
        }

        return [.. plans.Select(plan => new Affected(plan.Work, plan.Booking, ReasonOf(plan)!))
            .Where(row => row.Reason is not null)
            .OrderBy(row => row.Booking?.StartsAt ?? row.Work.DueAt ?? DateTimeOffset.MaxValue)
            .ThenBy(row => row.Work.Year).ThenBy(row => row.Work.Sequence)];

        DateOnly DayOf(DateTimeOffset moment) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, zone).DateTime);

        string? ReasonOf(Plan plan)
        {
            var person = plan.Work.AssigneeId!.Value;
            if (!allowed[plan.Work.CategoryId ?? Guid.Empty].Contains(person))
            {
                return ScheduleRefusals.NoPermission;
            }

            var own = time[person].Without(plan.Booking?.Id);
            return rules.RefusalOf(plan.Work, person, plan.Time)
                ?? (plan.Booking is not null
                    ? BookingRules.RefusalOf(
                        own, own.Shifts.FirstOrDefault(row => row.Time.Contains(plan.Time)), plan.Time)
                    : own.Absences.Any(plan.Time.Overlaps) ? ScheduleRefusals.Absent : null);
        }
    }

    private sealed record Plan(WorkOrder Work, Booking? Booking, TimeSlot Time);

    private sealed record Affected(WorkOrder Work, Booking? Booking, string Reason);
}
