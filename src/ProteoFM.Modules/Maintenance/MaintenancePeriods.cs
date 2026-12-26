using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>Which periods of a plan are still open. It joins the schedule with the periods that have a record.</summary>
/// <param name="plan">The plan. What is taken here moves its last period on.</param>
/// <param name="rows">All records of the plan that can still change, and those after its last period.</param>
public sealed class MaintenancePeriods(MaintenancePlan plan, IEnumerable<MaintenanceOccurrence> rows)
{
    private readonly Dictionary<DateOnly, MaintenanceOccurrence> known = rows.ToDictionary(row => row.PeriodOn);

    /// <summary>The periods that were moved and have no work yet.</summary>
    public IEnumerable<MaintenanceOccurrence> Moved =>
        known.Values.Where(row => row.State is MaintenanceOccurrenceState.Planned);

    /// <summary>The periods without a record, in order. A season without an end goes on for ever.</summary>
    /// <param name="from">Leaves out what lies before this day, without counting through it.</param>
    public IEnumerable<Occurrence> Coming(MaintenanceSchedule schedule, DateOnly? from = null)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var last = from is null || from <= plan.LastOn ? plan.LastOn : from.Value.AddDays(-1);
        return schedule.After(last).Where(period => !known.ContainsKey(period.On));
    }

    public MaintenanceOccurrence? Find(DateOnly periodOn) => known.GetValueOrDefault(periodOn);

    /// <summary>The target of the next open period, or null after the last one.</summary>
    public DateTimeOffset? NextTarget(MaintenanceSchedule schedule)
    {
        var targets = Coming(schedule).Take(1).Select(period => period.At).Concat(Moved.Select(row => row.DueAt)).ToList();
        return targets.Count == 0 ? null : targets.Min();
    }

    /// <summary>Takes every open period with a target until then, the earliest first. The caller decides about each.</summary>
    /// <returns>The periods, and those of them that have no stored record yet.</returns>
    public (IReadOnlyList<MaintenanceOccurrence> Due, IReadOnlyList<MaintenanceOccurrence> Added) TakeUntil(
        DateTimeOffset until, MaintenancePlanRevision revision, MaintenanceSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(schedule);
        var added = new List<MaintenanceOccurrence>();
        foreach (var period in schedule.After(plan.LastOn).TakeWhile(period => period.At <= until).ToList())
        {
            plan.LastOn = period.On;
            if (known.ContainsKey(period.On))
            {
                continue;
            }

            var row = Record(period, revision);
            known.Add(period.On, row);
            added.Add(row);
        }

        return ([.. Moved.Where(row => row.DueAt <= until).OrderBy(row => row.DueAt)], added);
    }

    /// <summary>Leaves out what lies before the publication of a schedule. It was never promised, so it is not missed.</summary>
    public void PassOver(DateTimeOffset now, MaintenanceSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        foreach (var period in schedule.After(plan.LastOn).TakeWhile(period => period.At <= now).ToList())
        {
            plan.LastOn = period.On;
        }
    }

    /// <summary>
    /// Fits the moved periods to a new revision. One that the new schedule does not have is withdrawn. One that came back
    /// starts again at its target.
    /// </summary>
    public void Follow(MaintenancePlanRevision revision, MaintenanceSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(schedule);
        var open = known.Values.Where(row => row.State is MaintenanceOccurrenceState.Planned
            || (row.State is MaintenanceOccurrenceState.Withdrawn && !(row.PeriodOn <= plan.LastOn))).ToList();
        if (open.Count == 0)
        {
            return;
        }

        var last = open.Max(row => row.PeriodOn);
        var days = schedule.After(open.Min(row => row.PeriodOn).AddDays(-1)).TakeWhile(period => period.On <= last)
            .ToDictionary(period => period.On, period => period.At);
        foreach (var row in open)
        {
            if (!days.TryGetValue(row.PeriodOn, out var target))
            {
                row.State = MaintenanceOccurrenceState.Withdrawn;
                continue;
            }

            row.RevisionId = revision.Id;
            if (row.State is MaintenanceOccurrenceState.Withdrawn)
            {
                (row.State, row.DueAt) = (MaintenanceOccurrenceState.Planned, target);
            }
        }
    }

    /// <summary>The record of a period that has none yet.</summary>
    public static MaintenanceOccurrence Record(Occurrence period, MaintenancePlanRevision revision)
    {
        ArgumentNullException.ThrowIfNull(revision);
        return new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = revision.TenantId,
            PlanId = revision.PlanId,
            RevisionId = revision.Id,
            PeriodOn = period.On,
            FirstDueAt = period.At,
            DueAt = period.At,
            State = MaintenanceOccurrenceState.Planned,
        };
    }
}
