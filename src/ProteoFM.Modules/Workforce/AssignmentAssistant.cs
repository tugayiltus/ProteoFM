using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>A person and a time for one piece of work, or the reason why there is none.</summary>
/// <param name="BookedMinutes">What the person has booked in the days that the assistant looks at.</param>
/// <param name="Before">The load of the shift without the work.</param>
/// <param name="After">The load of the shift with the work.</param>
internal sealed record AssignmentProposal(
    string? Refusal, Guid? MembershipId = null, TimeSlot? Time = null, ShiftOccurrence? Shift = null,
    int BookedMinutes = 0, ShiftLoad? Before = null, ShiftLoad? After = null);

/// <summary>Time that a proposal of the same request already takes.</summary>
internal sealed record PlannedSlot(Guid MembershipId, TimeSlot Time);

/// <summary>Everybody who may do the work by right, with what the choice needs.</summary>
internal sealed record CandidateView(
    DateTimeOffset Now, Dictionary<Guid, PersonTime> Times, IReadOnlyList<Candidate> People);

/// <summary>Finds a person for work by the fixed rules of ADR-0052. It only reads.</summary>
public sealed class AssignmentAssistant(
    ProteoDbContext context, AssignmentRules assignments, PersonTimeReader times, PersonRulesReader persons,
    TimeProvider clock)
{
    private const int DaysAhead = 14;

    internal async Task<AssignmentProposal> ProposeAsync(
        WorkOrder work, IReadOnlyCollection<PlannedSlot> planned, CancellationToken cancellationToken)
    {
        if (work.EstimateMinutes is not { } minutes)
        {
            return new AssignmentProposal(ScheduleRefusals.EstimateMissing);
        }

        var view = await ReadCandidatesAsync(work, minutes, planned, cancellationToken);
        var choice = CandidateOrder.Choose(view.People);
        if (choice.Candidate is not { EarliestStart: { } start } person)
        {
            return new AssignmentProposal(choice.Refusal);
        }

        var time = view.Times[person.MembershipId];
        var chosen = new TimeSlot(start, start.AddMinutes(minutes));
        var shift = time.Shifts.First(row => row.Time.Contains(chosen));
        return new AssignmentProposal(
            null, person.MembershipId, chosen, shift, person.BookedMinutes, time.LoadOf(shift, view.Now),
            time.With(chosen).LoadOf(shift, view.Now));
    }

    internal async Task<CandidateView> ReadCandidatesAsync(
        WorkOrder work, int minutes, IReadOnlyCollection<PlannedSlot> planned, CancellationToken cancellationToken)
    {
        var people = await CandidatesFor(work).Select(member => member.Id).ToListAsync(cancellationToken);
        var now = NextMinute(clock.GetUtcNow());
        var zone = await times.ZoneOfAsync(work.FacilityId, cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        // The night shift of yesterday may still go on.
        var found = await times.ReadAsync(
            work.FacilityId, people, today.AddDays(-1), today.AddDays(DaysAhead - 1), zone, cancellationToken);
        var view = new TimeSlot(now, now.AddDays(DaysAhead));
        foreach (var slot in planned.Where(slot => found.ContainsKey(slot.MembershipId)))
        {
            found[slot.MembershipId] = found[slot.MembershipId].With(slot.Time);
        }

        var rules = await persons.ReadAsync(work.FacilityId, people, [work.LocationId], zone, cancellationToken);
        // Wide enough for the night shifts at both ends.
        var period = new TimeSlot(now.AddDays(-1), now.AddDays(DaysAhead + 1));
        return new CandidateView(now, found, [.. people.Select(id =>
        {
            var time = found[id];
            var gaps = rules.GapsOf(id, work.WorkTypeId, period);
            var start = StartOf(time, gaps, minutes, now);
            return new Candidate(
                id, rules.DoesWorkType(id, work.WorkTypeId), rules.HasSkills(id, work.WorkTypeId), start,
                time.Bookings.Sum(row => row.Time.MinutesIn(view)))
            {
                ServesZone = rules.Serves(id, work.LocationId),
                IsQualified = start is not null || gaps.Count == 0 || StartOf(time, [], minutes, now) is null,
            };
        })]);
    }

    private static DateTimeOffset? StartOf(
        PersonTime time, IReadOnlyList<TimeSlot> closed, int minutes, DateTimeOffset now) =>
        ShiftTimes.FirstStart(time.Shifts.SelectMany(shift => time.FreeIn(shift, closed)), minutes, now);

    /// <summary>Who may do the work by right. Work in a queue goes only to people of that queue.</summary>
    internal IQueryable<Membership> CandidatesFor(IAssignableWork work)
    {
        var people = assignments.TechniciansFor(work);
        if (work.TeamId is { } teamId)
        {
            return people.Where(member => context.TeamMembers.Any(
                row => row.TeamId == teamId && row.MembershipId == member.Id));
        }

        return work.DepartmentId is { } departmentId
            ? people.Where(member => context.DepartmentMembers.Any(
                row => row.DepartmentId == departmentId && row.MembershipId == member.Id))
            : people;
    }

    /// <summary>The full minute that begins at this time or comes next.</summary>
    internal static DateTimeOffset NextMinute(DateTimeOffset time)
    {
        var rest = time.Ticks % TimeSpan.TicksPerMinute;
        return rest == 0 ? time : time.AddTicks(TimeSpan.TicksPerMinute - rest);
    }
}
