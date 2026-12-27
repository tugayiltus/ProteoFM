using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>Work that somebody else may have to do.</summary>
/// <param name="Time">The booked time. For work without one the time at which it is due.</param>
internal sealed record CoverNeed(IAssignableWork Work, TimeSlot Time, bool IsBooked);

/// <param name="IsAble">Whether the person who leaves fulfils the conditions of the work.</param>
/// <param name="Deputies">Who else can do it, the person with the least booked time first.</param>
internal sealed record Cover(bool IsAble, IReadOnlyList<Guid> Deputies);

/// <summary>Finds who could take over work, by the same rules as every other plan (ADR-0061). It only reads.</summary>
public sealed class DeputyFinder(
    AssignmentAssistant assistant, PersonTimeReader times, PersonRulesReader persons)
{
    /// <summary>
    /// For a booking everything has to fit at the booked time. Without a booking nobody knows the shift, so only the
    /// rules of the person and the absences count.
    /// </summary>
    /// <returns>One answer for each need, in the same order.</returns>
    internal async Task<IReadOnlyList<Cover>> FindAsync(
        IReadOnlyList<CoverNeed> needs, Guid leaving, CancellationToken cancellationToken)
    {
        var found = new Dictionary<CoverNeed, Cover>(ReferenceEqualityComparer.Instance);
        foreach (var site in needs.GroupBy(need => need.Work.FacilityId))
        {
            var candidates = new Dictionary<(Guid?, Guid?, WorkKind), HashSet<Guid>>();
            foreach (var need in site.Where(need => !candidates.ContainsKey(QueueOf(need.Work))))
            {
                candidates[QueueOf(need.Work)] = await assistant.CandidatesFor(need.Work)
                    .Select(member => member.Id).ToHashSetAsync(cancellationToken);
            }

            var people = candidates.Values.SelectMany(ids => ids).Distinct().ToList();
            var zone = await times.ZoneOfAsync(site.Key, cancellationToken);
            var time = await times.ReadAsync(
                site.Key, people, DayOf(site.Min(need => need.Time.StartsAt)).AddDays(-1),
                DayOf(site.Max(need => need.Time.EndsAt)), zone, cancellationToken);
            var rules = await persons.ReadAsync(
                site.Key, people, site.Select(need => need.Work.LocationId), zone, cancellationToken);
            foreach (var need in site)
            {
                var able = candidates[QueueOf(need.Work)]
                    .Where(id => rules.RefusalOf(need.Work, id, need.Time) is null).ToHashSet();
                found[need] = new Cover(
                    able.Contains(leaving),
                    [.. able.Where(id => id != leaving && HasTime(time[id], need))
                        .OrderBy(id => time[id].Bookings.Sum(row => row.Time.Minutes)).ThenBy(id => id)]);
            }

            DateOnly DayOf(DateTimeOffset moment) =>
                DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, zone).DateTime);
        }

        return [.. needs.Select(need => found[need])];
    }

    /// <summary>The time of work that has no booking: from the moment at which it is due, as long as it is estimated.</summary>
    internal static TimeSlot DueTimeOf(WorkOrder work, DateTimeOffset now)
    {
        var start = work.DueAt > now ? work.DueAt.Value : now;
        return new TimeSlot(start, start.AddMinutes(work.EstimateMinutes ?? 1));
    }

    internal static TimeSlot DueTimeOf(ComingMaintenance row) => new(row.DueAt, row.DueAt.AddMinutes(row.EstimateMinutes));

    private static bool HasTime(PersonTime time, CoverNeed need) => need.IsBooked
        ? BookingRules.RefusalOf(time, time.Shifts.FirstOrDefault(row => row.Time.Contains(need.Time)), need.Time) is null
        : !time.Absences.Any(need.Time.Overlaps);

    /// <summary>Everything that decides who may have the work by right.</summary>
    private static (Guid? Team, Guid? Department, WorkKind Kind) QueueOf(IAssignableWork work) =>
        (work.TeamId, work.DepartmentId, WorkKind.Of(work));
}
