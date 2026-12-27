using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.FieldService;

/// <summary>Whose day is shown. The schedule and the visits always use the same filter.</summary>
/// <param name="On">The day in the time zone of the site. Left out: today.</param>
public sealed record FieldDayFilter(
    Guid FacilityId, Guid? TeamId = null, Guid? DepartmentId = null, string? Search = null, DateOnly? On = null);

/// <summary>
/// Where a device was at one action. It is never the position of now, and it is not the place of the visit.
/// </summary>
/// <param name="AgeMinutes">How old the position was when the day was read. Every screen has to show it.</param>
public sealed record LastPosition(
    MapPoint Point, double? AccuracyMeters, VisitStep Step, DateTimeOffset MeasuredAt, int AgeMinutes);

/// <param name="IsWorking">True when the time of the person runs now, also for work that this reader may not see.</param>
/// <param name="WorkingOn">Null when nothing runs, or when the reader may not see the work.</param>
/// <param name="LastPosition">From the shown day only. Null when the person did not allow one.</param>
public sealed record FieldPerson(
    Guid Id, string Name, IReadOnlyList<ShiftLoad> Shifts, IReadOnlyList<AbsenceItem> Absences, bool IsWorking,
    WorkOrderItem? WorkingOn, DateTimeOffset? WorkingSince, LastPosition? LastPosition);

/// <param name="ReadAt">The time to which the ages belong.</param>
/// <param name="MapProvider">Without one there is no map, and the list of the visits is complete all the same.</param>
/// <param name="Visits">
/// The visits of the people of this page. Today also every visit of the site that has begun and not ended, whoever is there.
/// </param>
/// <param name="Total">How many people the filter finds.</param>
public sealed record FieldDay(
    string TimeZone, DateOnly On, DateTimeOffset ReadAt, MapProvider MapProvider, IReadOnlyList<FieldPerson> People,
    IReadOnlyList<VisitItem> Visits, int Total);

/// <summary>Reads the day of a site for the dispatcher. It starts nothing and stores nothing.</summary>
public sealed class FieldDayReader(
    ProteoDbContext context, OrganizationAccess access, ScheduleReader schedule, WorkOrderReader works,
    VisitReader visits, IOptions<FieldServiceOptions> options, TimeProvider clock)
{
    public Task<FieldDay> ReadAsync(
        ActiveSession active, FieldDayFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var capacity = await schedule.ReadCapacityAsync(
                active, grants, new(filter.FacilityId, filter.TeamId, filter.DepartmentId, filter.Search, filter.On),
                page, token, "on");
            var zone = TimeZoneInfo.FindSystemTimeZoneById(capacity.TimeZone);
            var begin = WorkingTime.ToUtc(capacity.From, 0, zone);
            var end = WorkingTime.ToUtc(capacity.From.AddDays(1), 0, zone);
            var ids = capacity.Items.Select(row => row.Id).ToList();
            var now = clock.GetUtcNow();
            var seen = works.Visible(grants, active.UserId).Where(row => row.FacilityId == filter.FacilityId);
            var isToday = begin <= now && now < end;
            var rows = context.Visits.AsNoTracking().Join(
                context.Bookings.Where(row => seen.Any(work => work.Id == row.WorkOrderId)),
                visit => visit.BookingId, booking => booking.Id, (visit, booking) => new { Visit = visit, booking });
            var found = await rows
                .Where(row => (ids.Contains(row.booking.MembershipId)
                        && ((row.booking.StartsAt < end && row.booking.EndsAt > begin
                                && (row.booking.ReleasedAt == null || row.Visit.ArrivedAt != null))
                            || (row.Visit.ArrivedAt >= begin && row.Visit.ArrivedAt < end)))
                    || (isToday && row.Visit.ArrivedAt != null && row.Visit.FinishedAt == null
                        && row.Visit.ClosedAt == null))
                .OrderBy(row => row.booking.StartsAt).ThenBy(row => row.Visit.Id)
                .Select(row => row.Visit).ToListAsync(token);
            var positions = await PositionsAsync(
                ids, filter.FacilityId, grants, active.UserId, begin, end, now, token);
            var running = await RunningAsync(ids, grants, active.UserId, token);
            return new FieldDay(
                capacity.TimeZone, capacity.From, now, options.Value.MapProvider,
                [.. capacity.Items.Select(person =>
                {
                    var work = running.GetValueOrDefault(person.Id);
                    return new FieldPerson(
                        person.Id, person.Name, person.Shifts, person.Absences, work is not null, work?.Work,
                        work?.Since, positions.GetValueOrDefault(person.Id));
                })],
                await visits.DescribeAsync(found, grants, active.UserId, token), capacity.Total);
        }, cancellationToken);
    }

    /// <summary>The latest position of each person in the period, from visible work of the site only.</summary>
    internal async Task<Dictionary<Guid, LastPosition>> PositionsAsync(
        List<Guid> membershipIds, Guid facilityId, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        DateTimeOffset begin, DateTimeOffset end, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var seen = works.Visible(grants, userId).Where(row => row.FacilityId == facilityId);
        var rows = await context.VisitPositions.AsNoTracking()
            .Where(row => row.MeasuredAt >= begin && row.MeasuredAt < end)
            .Join(context.Visits, position => position.VisitId, visit => visit.Id,
                (position, visit) => new { Position = position, visit.BookingId })
            .Join(
                context.Bookings.Where(row => membershipIds.Contains(row.MembershipId)
                    && seen.Any(work => work.Id == row.WorkOrderId)),
                row => row.BookingId, booking => booking.Id,
                (row, booking) => new { row.Position, booking.MembershipId })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.MembershipId).ToDictionary(group => group.Key, group =>
        {
            var last = group.Select(row => row.Position).OrderByDescending(row => row.MeasuredAt)
                .ThenByDescending(row => row.Step).First();
            return new LastPosition(
                new MapPoint(last.Latitude, last.Longitude), last.AccuracyMeters, last.Step, last.MeasuredAt,
                last.MeasuredAt < now ? WorkTimer.MinutesBetween(last.MeasuredAt, now) : 0);
        });
    }

    private async Task<Dictionary<Guid, RunningWork>> RunningAsync(
        List<Guid> membershipIds, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var running = await context.TimeEntries.AsNoTracking().Where(row => row.EndedAt == null)
            .Join(context.Memberships.Where(row => membershipIds.Contains(row.Id)), entry => entry.UserId,
                member => member.UserId, (entry, member) => new { member.Id, entry.WorkOrderId, entry.StartedAt })
            .ToListAsync(cancellationToken);
        var workIds = running.ConvertAll(row => row.WorkOrderId);
        var seen = await works.Visible(grants, userId).AsNoTracking().Where(row => workIds.Contains(row.Id))
            .ToListAsync(cancellationToken);
        var items = (await works.ToItemsAsync(seen, cancellationToken)).ToDictionary(row => row.Id);
        return running.ToLookup(row => row.Id).ToDictionary(rows => rows.Key, rows =>
        {
            var last = rows.OrderByDescending(row => row.StartedAt).First();
            var work = items.GetValueOrDefault(last.WorkOrderId);
            return new RunningWork(work, work is null ? null : last.StartedAt);
        });
    }

    private sealed record RunningWork(WorkOrderItem? Work, DateTimeOffset? Since);
}
