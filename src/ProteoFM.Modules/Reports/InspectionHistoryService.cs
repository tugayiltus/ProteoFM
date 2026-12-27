using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>What a line of the history stands for.</summary>
public enum InspectionHistoryGrouping
{
    Facility,
    Team,
    Program,
}

/// <param name="Weeks">Whole weeks, from the one with the first day to the one with the last day.</param>
public sealed record InspectionHistoryFilter(
    WorkPeriod Weeks, InspectionHistoryGrouping By, Guid? FacilityId, Guid? TeamId, Guid? ProgramId);

/// <param name="Planned">Everything that belongs to the week and applied.</param>
/// <param name="Done">What was finished, also after its time.</param>
/// <param name="Late">Finished after its time, or still open after it.</param>
/// <param name="Missed">Nobody began the round in its window, or the checkpoint was left out.</param>
/// <param name="Nonconforming">How many had a critical failure.</param>
/// <param name="Score">The mean of the scores in percent, or empty when nothing has one.</param>
/// <param name="Scored">How many scores the mean comes from.</param>
public sealed record InspectionHistoryCounts(
    int Planned, int Done, int Late, int Missed, int Nonconforming, decimal? Score, int Scored);

/// <param name="WeekOn">The Monday.</param>
/// <param name="Inspections">Also those of the rounds.</param>
public sealed record InspectionHistoryWeek(
    DateOnly WeekOn, InspectionHistoryCounts Rounds, InspectionHistoryCounts Inspections);

/// <param name="Id">Empty for what has no team or no program.</param>
/// <param name="Weeks">Only the weeks that have something.</param>
public sealed record InspectionHistoryGroup(Guid? Id, string? Name, IReadOnlyList<InspectionHistoryWeek> Weeks);

/// <param name="AsOf">When the figures were read. What is late or missed was so then.</param>
/// <param name="From">The Monday of the first week.</param>
/// <param name="To">The Sunday of the last week.</param>
public sealed record InspectionHistory(
    DateTimeOffset AsOf, DateOnly From, DateOnly To, InspectionHistoryGrouping By,
    IReadOnlyList<InspectionHistoryGroup> Groups);

/// <summary>Counts rounds and inspections week by week, for the facilities for which a person may read reports.</summary>
public sealed class InspectionHistoryService(
    ProteoDbContext context, OrganizationAccess access, WorkMeasures measures, TimeProvider clock)
{
    public const int MostWeeks = 53;
    private const int DaysOfWeek = 7;

    public Task<InspectionHistory> ReadAsync(
        ActiveSession active, InspectionHistoryFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        var weeks = WeeksOf(filter.Weeks);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ViewReports)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var now = clock.GetUtcNow();
            var windows = await WindowsAsync(weeks, scope, filter.FacilityId, now, token);
            var rounds = await CountAsync(Rounds(now), windows, filter, now, token);
            List<Sum> inspections =
            [
                .. await CountAsync(OfRounds(now), windows, filter, now, token),
                .. await CountAsync(Alone(active.UserId), windows, filter, now, token),
                .. await CountAsync(OfWork(active.UserId), windows, filter, now, token),
            ];
            var names = await NamesAsync(filter.By, [.. rounds, .. inspections], token);
            return new InspectionHistory(
                now, weeks[0], weeks[^1].AddDays(DaysOfWeek - 1), filter.By, GroupsOf(filter.By, rounds, inspections, names));
        }, cancellationToken);
    }

    private static List<DateOnly> WeeksOf(WorkPeriod period)
    {
        var errors = new Dictionary<string, string[]>();
        if (period.From is null)
        {
            errors["from"] = ["required"];
        }

        if (period.To is null)
        {
            errors["to"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
        var first = MondayOf(period.From!.Value);
        var count = ((MondayOf(period.To!.Value).DayNumber - first.DayNumber) / DaysOfWeek) + 1;
        if (count > MostWeeks)
        {
            errors["to"] = ["inspection_history.weeks_range"];
        }

        RejectedException.ThrowIfAny(errors);
        return [.. Enumerable.Range(0, count).Select(week => first.AddDays(week * DaysOfWeek))];
    }

    private static DateOnly MondayOf(DateOnly day) =>
        day.AddDays(-(((int)day.DayOfWeek + DaysOfWeek - (int)DayOfWeek.Monday) % DaysOfWeek));

    /// <summary>The first moment of each week and the first one after it, for each facility that counts.</summary>
    private async Task<IQueryable<FacilityWeek>> WindowsAsync(
        List<DateOnly> weeks, AccessScope scope, Guid? facilityId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var facilities = context.Facilities.AsQueryable();
        if (scope.FacilityIds is { } allowed)
        {
            facilities = facilities.Where(row => allowed.Contains(row.Id));
        }

        if (facilityId is { } only)
        {
            facilities = facilities.Where(row => row.Id == only);
        }

        var zones = await facilities.Select(row => new { row.Id, row.TimeZone }).ToListAsync(cancellationToken);
        var rows = zones.SelectMany(_ => weeks, (zone, week) => new
        {
            zone.Id,
            Week = week,
            Window = new WorkPeriod(week, week.AddDays(DaysOfWeek - 1)).In(zone.TimeZone, now),
        }).ToList();
        var ids = rows.Select(row => row.Id).ToArray();
        var mondays = rows.Select(row => row.Week).ToArray();
        var starts = rows.Select(row => row.Window.Start).ToArray();
        var ends = rows.Select(row => row.Window.End).ToArray();
        return context.Database.SqlQuery<FacilityWeek>(
            $"""
            SELECT facility_id, week_on, start_at, end_at
            FROM unnest({ids}, {mondays}, {starts}, {ends}) AS facility_week (facility_id, week_on, start_at, end_at)
            """);
    }

    /// <summary>Rounds of cleaning and patrols have reports of their own.</summary>
    private IQueryable<InspectionRound> InspectingRounds() =>
        context.InspectionRounds.Where(round => !context.CleaningRounds.Any(cleaning => cleaning.RoundId == round.Id)
            && !context.PatrolRounds.Any(patrol => patrol.RoundId == round.Id));

    private IQueryable<Fact> Rounds(DateTimeOffset now) => InspectingRounds().Select(round => new Fact
    {
        FacilityId = round.FacilityId,
        TeamId = round.TeamId,
        ProgramId = round.ProgramId,
        At = round.StartsAt,
        DueAt = round.DueAt,
        FinishedAt = round.FinishedAt,
        Score = round.Score,
        IsNonconforming = round.IsNonconforming == true,
        IsMissed = round.StartedAt == null && round.DueAt <= now,
    });

    /// <summary>One for each checkpoint that applied, whether somebody opened its inspection or not.</summary>
    private IQueryable<Fact> OfRounds(DateTimeOffset now) =>
        from checkpoint in context.InspectionRoundCheckpoints
        where checkpoint.Outcome != CheckpointOutcome.NotApplicable
        join round in InspectingRounds() on checkpoint.RoundId equals round.Id
        from inspection in context.Inspections
            .Where(row => row.RoundCheckpointId == checkpoint.Id && row.Status != InspectionStatus.Cancelled)
            .DefaultIfEmpty()
        select new Fact
        {
            FacilityId = round.FacilityId,
            TeamId = round.TeamId,
            ProgramId = round.ProgramId,
            At = round.StartsAt,
            DueAt = round.DueAt,
            FinishedAt = inspection!.HandedInAt,
            Score = inspection.Score,
            IsNonconforming = inspection.IsNonconforming == true,
            IsMissed = checkpoint.Outcome == CheckpointOutcome.LeftOut || (round.StartedAt == null && round.DueAt <= now),
        };

    /// <summary>With the last controls, but without those of the sensitive work of others.</summary>
    private IQueryable<Fact> Alone(Guid userId)
    {
        var controls = context.LastControlsKnownTo(userId);
        return context.Inspections
            .Where(row => row.Status != InspectionStatus.Cancelled && row.RoundCheckpointId == null && row.WorkOrderId == null
                && (row.LastControlId == null || controls.Any(control => control.Id == row.LastControlId)))
            .Select(row => new Fact
            {
                FacilityId = row.FacilityId,
                TeamId = null,
                ProgramId = null,
                At = row.DueAt ?? row.CreatedAt,
                DueAt = row.DueAt,
                FinishedAt = row.HandedInAt,
                Score = row.Score,
                IsNonconforming = row.IsNonconforming == true,
                IsMissed = false,
            });
    }

    /// <summary>
    /// Work decides about the time and the team of its inspections. Samples and work that is hidden from the person stay out.
    /// </summary>
    private IQueryable<Fact> OfWork(Guid userId) =>
        from due in measures.WithDue(WorkMeasures.Worked(context.WorkOrders.Within(context, userId)))
        join inspection in context.Inspections on (Guid?)due.Work.Id equals inspection.WorkOrderId
        where inspection.Status != InspectionStatus.Cancelled
        select new Fact
        {
            FacilityId = inspection.FacilityId,
            TeamId = due.Work.TeamId,
            ProgramId = null,
            At = due.DueAt ?? inspection.CreatedAt,
            DueAt = due.DueAt,
            FinishedAt = inspection.HandedInAt,
            Score = inspection.Score,
            IsNonconforming = inspection.IsNonconforming == true,
            IsMissed = false,
        };

    private static Task<List<Sum>> CountAsync(
        IQueryable<Fact> facts, IQueryable<FacilityWeek> windows, InspectionHistoryFilter filter, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (filter.TeamId is { } team)
        {
            facts = facts.Where(row => row.TeamId == team);
        }

        if (filter.ProgramId is { } program)
        {
            facts = facts.Where(row => row.ProgramId == program);
        }

        var placed = from fact in facts
                     join week in windows on fact.FacilityId equals week.FacilityId
                     where fact.At >= week.StartAt && fact.At < week.EndAt
                     select new { Fact = fact, week.WeekOn };
        return placed
            .GroupBy(row => new { row.WeekOn, row.Fact.FacilityId, row.Fact.TeamId, row.Fact.ProgramId })
            .Select(group => new Sum
            {
                WeekOn = group.Key.WeekOn,
                FacilityId = group.Key.FacilityId,
                TeamId = group.Key.TeamId,
                ProgramId = group.Key.ProgramId,
                Planned = group.Count(),
                Done = group.Count(row => row.Fact.FinishedAt != null),
                Late = group.Count(row => !row.Fact.IsMissed
                    && (row.Fact.FinishedAt > row.Fact.DueAt
                        || (row.Fact.FinishedAt == null && row.Fact.DueAt <= now))),
                Missed = group.Count(row => row.Fact.IsMissed),
                Nonconforming = group.Count(row => row.Fact.IsNonconforming),
                Scored = group.Count(row => row.Fact.Score != null),
                Points = group.Sum(row => row.Fact.Score) ?? 0,
            })
            .ToListAsync(cancellationToken);
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(
        InspectionHistoryGrouping by, List<Sum> sums, CancellationToken cancellationToken)
    {
        var ids = sums.Select(row => row.IdOf(by)).OfType<Guid>().Distinct().ToArray();
        var names = by switch
        {
            InspectionHistoryGrouping.Facility => context.Facilities.Select(row => new { row.Id, row.Name }),
            InspectionHistoryGrouping.Team => context.Teams.Select(row => new { row.Id, row.Name }),
            InspectionHistoryGrouping.Program => context.InspectionPrograms.Select(row => new { row.Id, row.Name }),
            _ => throw new ArgumentOutOfRangeException(nameof(by), by, null),
        };
        return await names.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
    }

    /// <summary>In the order of the names. What has no team or no program comes last.</summary>
    private static List<InspectionHistoryGroup> GroupsOf(
        InspectionHistoryGrouping by, List<Sum> rounds, List<Sum> inspections, Dictionary<Guid, string> names)
    {
        var roundsOf = rounds.ToLookup(row => (Id: row.IdOf(by), row.WeekOn));
        var inspectionsOf = inspections.ToLookup(row => (Id: row.IdOf(by), row.WeekOn));
        return
        [
            .. roundsOf.Select(group => group.Key).Union(inspectionsOf.Select(group => group.Key))
                .GroupBy(key => key.Id)
                .Select(group => new InspectionHistoryGroup(
                    group.Key,
                    group.Key is { } id ? names.GetValueOrDefault(id) : null,
                    [
                        .. group.OrderBy(key => key.WeekOn).Select(key => new InspectionHistoryWeek(
                            key.WeekOn, CountsOf(roundsOf[key]), CountsOf(inspectionsOf[key]))),
                    ]))
                .OrderBy(group => group.Id is null).ThenBy(group => group.Name, StringComparer.Ordinal)
                .ThenBy(group => group.Id),
        ];
    }

    private static InspectionHistoryCounts CountsOf(IEnumerable<Sum> sums)
    {
        var rows = sums.ToList();
        var scored = rows.Sum(row => row.Scored);
        return new InspectionHistoryCounts(
            rows.Sum(row => row.Planned), rows.Sum(row => row.Done), rows.Sum(row => row.Late), rows.Sum(row => row.Missed),
            rows.Sum(row => row.Nonconforming),
            scored == 0 ? null : InspectionResult.Round(rows.Sum(row => row.Points) / scored), scored);
    }

    /// <summary>A round or an inspection, as the history sees it.</summary>
    private sealed class Fact
    {
        public required Guid FacilityId { get; init; }

        public required Guid? TeamId { get; init; }

        public required Guid? ProgramId { get; init; }

        /// <summary>Decides about the week.</summary>
        public required DateTimeOffset At { get; init; }

        public required DateTimeOffset? DueAt { get; init; }

        public required DateTimeOffset? FinishedAt { get; init; }

        public required decimal? Score { get; init; }

        public required bool IsNonconforming { get; init; }

        public required bool IsMissed { get; init; }
    }

    private sealed class Sum
    {
        public required DateOnly WeekOn { get; init; }

        public required Guid FacilityId { get; init; }

        public required Guid? TeamId { get; init; }

        public required Guid? ProgramId { get; init; }

        public required int Planned { get; init; }

        public required int Done { get; init; }

        public required int Late { get; init; }

        public required int Missed { get; init; }

        public required int Nonconforming { get; init; }

        public required int Scored { get; init; }

        public required decimal Points { get; init; }

        public Guid? IdOf(InspectionHistoryGrouping by) => by switch
        {
            InspectionHistoryGrouping.Facility => FacilityId,
            InspectionHistoryGrouping.Team => TeamId,
            InspectionHistoryGrouping.Program => ProgramId,
            _ => throw new ArgumentOutOfRangeException(nameof(by), by, null),
        };
    }
}

/// <summary>One week at one facility, from its first moment to the first one after it.</summary>
internal sealed record FacilityWeek(Guid FacilityId, DateOnly WeekOn, DateTimeOffset StartAt, DateTimeOffset EndAt);
