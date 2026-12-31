using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>A period of a plan that has no work order yet.</summary>
/// <param name="IsVisible">False when the person who asks does not see the plan. Then nothing but the time may be shown.</param>
internal sealed record ComingMaintenance(
    Guid PlanId, DateOnly PeriodOn, string Title, WorkPriority Priority, DateTimeOffset DueAt, int EstimateMinutes,
    Guid? AssigneeId, Guid FacilityId, Guid? LocationId, Guid? CategoryId, Guid WorkTypeId, Guid? TeamId,
    Guid? DepartmentId, bool IsVisible) : IAssignableWork;

/// <summary>One period of a plan, as a report counts it.</summary>
internal sealed record PlannedPeriod(
    Guid PlanId, string Title, Guid AssetId, Guid FacilityId, Guid? TeamId, DateOnly DueOn, DateTimeOffset FirstDueAt,
    MaintenanceStatus Status, bool IsFirstDueBroken);

/// <summary>One period with whoever has it now: the plan, or the work that was made from it.</summary>
/// <param name="FacilityId">The site of the work, or the one of the asset. After an asset moved they can differ.</param>
internal sealed record AssignedPeriod(
    MaintenanceOccurrenceItem Item, Guid FacilityId, Guid WorkTypeId, Guid? AssigneeId, Guid? TeamId, Guid? DepartmentId);

/// <summary>One change of the date of a period.</summary>
internal sealed record MovedPeriod(MaintenanceMove Move, AssignedPeriod Period);

/// <param name="Rows">In the order of their targets.</param>
/// <param name="IsComplete">False when there are more than were asked for.</param>
internal sealed record ComingPeriods(IReadOnlyList<ComingMaintenance> Rows, bool IsComplete);

/// <summary>
/// Shows the periods of the plans. The week, the month, the list, the numbers and the asset all come from here, so they
/// show the same periods. Coming periods are counted from the schedule and have no record.
/// </summary>
public sealed class MaintenanceCalendar(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, MaintenanceReader plans,
    MaintenanceNames names, TimeProvider clock)
{
    private const int LongestRange = 366;
    private const int YearsAhead = 5;
    private const int EarliestYear = 1900;

    /// <summary>What one request counts at most. A year of 27 daily plans still fits.</summary>
    private const int MostPeriods = 10_000;

    public Task<Page<MaintenanceOccurrenceItem>> ListAsync(
        ActiveSession active, MaintenanceOccurrenceFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        Check(filter);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var rows = await ReadAsync(scope, active.UserId, filter, token);
            return new Page<MaintenanceOccurrenceItem>(
                await ToItemsAsync(scope, [.. rows.Skip(page.Offset).Take(page.Size)], token), rows.Count);
        }, cancellationToken);
    }

    /// <summary>Counts the same periods by category and status. The status of the filter counts too.</summary>
    public Task<IReadOnlyList<MaintenanceCount>> CountAsync(
        ActiveSession active, MaintenanceOccurrenceFilter filter, CancellationToken cancellationToken)
    {
        Check(filter);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var rows = await ReadAsync(scope, active.UserId, filter, token);
            var labels = await names.ReadAsync([.. rows.Select(row => row.Revision).Distinct()], token);
            return (IReadOnlyList<MaintenanceCount>)
            [
                .. rows.GroupBy(row => (row.Revision.CategoryId, row.Status))
                    .Select(group => new MaintenanceCount(
                        labels.Categories[group.Key.CategoryId], group.Key.Status, group.Count()))
                    .OrderBy(row => row.Category.Name, StringComparer.Ordinal).ThenBy(row => row.Category.Id)
                    .ThenBy(row => row.Status),
            ];
        }, cancellationToken);
    }

    public Task<MaintenanceOccurrenceDetails> ReadAsync(
        ActiveSession active, Guid planId, DateOnly periodOn, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var plan = await plans.FindAsync(scope, planId, token);
            var limits = await context.ReadLimitsAsync(active.UserId, token);
            if (periodOn.Year < EarliestYear)
            {
                // No plan starts so early, and there is no day before the first one of the calendar.
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            var stored = await Recorded([planId], active.UserId).Where(row => row.Occurrence.PeriodOn == periodOn)
                .ToListAsync(token);
            var last = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddYears(YearsAhead);
            var found = (await JoinAsync([plan], stored, periodOn, periodOn < last ? periodOn : last, token))
                .FirstOrDefault(row => row.PeriodOn == periodOn && row.IsWithin(limits))
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            var isHidden = stored.Exists(row => row.IsHidden);
            var moves = await context.MaintenanceMoves.AsNoTracking()
                .Where(row => !isHidden && context.MaintenanceOccurrences.Any(one =>
                    one.Id == row.OccurrenceId && one.PlanId == planId && one.PeriodOn == periodOn))
                .OrderBy(row => row.MovedAt).ThenBy(row => row.Id).ToListAsync(token);
            var users = await names.ReadUsersAsync(moves.Select(row => (Guid?)row.MovedBy), token);
            return new MaintenanceOccurrenceDetails(
                (await ToItemsAsync(scope, [found], token))[0],
                moves.ConvertAll(row => new MaintenanceMoveItem(
                    row.FromDueAt, row.ToDueAt, row.Reason, users.GetValueOrDefault(row.MovedBy), row.MovedAt)));
        }, cancellationToken);

    /// <summary>
    /// The last and the next maintenance of an asset, for everybody who sees the asset. A date of a hidden work type is left
    /// out, like its period in the calendar.
    /// </summary>
    public Task<AssetMaintenance> ReadAssetAsync(
        ActiveSession active, Guid assetId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var rows = await context.MaintenancePlans.AsNoTracking().Where(plan => plan.AssetId == asset.Id)
                .Join(
                    context.CurrentRevisions().AsNoTracking(), plan => plan.Id, revision => revision.PlanId,
                    (plan, revision) => new { Plan = plan, Revision = revision })
                .OrderBy(row => row.Plan.CreatedAt).ThenBy(row => row.Plan.Id).ToListAsync(token);
            var ids = rows.ConvertAll(row => row.Plan.Id);
            var limits = await context.ReadLimitsAsync(active.UserId, token);
            var seen = context.WorkOrders.WithinTypes(context, active.UserId);
            var work = await Recorded(ids, active.UserId)
                .Where(row => row.Work != null && seen.Any(known => known.Id == row.Work.Id))
                .GroupBy(row => row.Occurrence.PlanId)
                .Select(group => new
                {
                    PlanId = group.Key,
                    LastDoneAt = group.Max(row => row.Work!.Status == WorkOrderStatus.Closed ? row.Work.ClosedAt : null),
                    NextDueAt = group.Min(row => row.Work!.Status == WorkOrderStatus.Closed
                        || row.Work.Status == WorkOrderStatus.Cancelled || row.Work.Status == WorkOrderStatus.Rejected
                            ? null : row.Work.DueAt),
                })
                .ToDictionaryAsync(row => row.PlanId, token);
            var shown = rows.ConvertAll(row =>
            {
                var made = work.GetValueOrDefault(row.Plan.Id);
                var isShown = limits is null || limits.Contains(row.Revision.WorkTypeId);
                return new AssetMaintenancePlan(
                    row.Plan.Id, row.Revision.Title, MaintenanceReader.StateOf(row.Plan, row.Revision),
                    row.Revision.TimeZone, made?.LastDoneAt,
                    Earliest(made?.NextDueAt, isShown ? MaintenanceReader.NextDueOf(row.Plan, row.Revision) : null));
            });
            return new AssetMaintenance(shown.Max(row => row.LastDoneAt), shown.Min(row => row.NextDueAt), shown);
        }, cancellationToken);

    /// <summary>
    /// The periods of the calendar for the reports. A period whose work this person may not know is left out: as open or
    /// done it would tell about the work.
    /// </summary>
    internal async Task<List<PlannedPeriod>> ReadPeriodsAsync(
        AccessScope scope, Guid userId, MaintenanceOccurrenceFilter filter, CancellationToken cancellationToken)
    {
        Check(filter);
        var rows = await ReadAsync(scope, userId, filter, cancellationToken);
        var places = await names.ReadAssetsAsync([.. rows.Select(row => row.Plan.AssetId).Distinct()], cancellationToken);
        return
        [
            .. rows.Where(row => !row.IsHidden).Select(row => new PlannedPeriod(
                row.Plan.Id, row.Revision.Title, row.Plan.AssetId, places[row.Plan.AssetId].FacilityId, row.Revision.TeamId,
                row.DueOn, row.FirstDueAt, row.Status, row.IsFirstDueBroken)),
        ];
    }

    /// <summary>
    /// The periods of the calendar whose target lies on one of the days or on the day before or after them, because a plan
    /// can have another time zone than its site. The periods of hidden work are left out, and those whose work lies at a site
    /// outside the scope, because the asset moved.
    /// </summary>
    internal async Task<List<AssignedPeriod>> ReadAssignedAsync(
        AccessScope scope, Guid userId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var filter = new MaintenanceOccurrenceFilter(from, to, null, null, null, null, null);
        Check(filter);
        var rows = await ReadAsync(
            scope, userId, filter with { From = from.AddDays(-1), To = to.AddDays(1) }, cancellationToken);
        return await AssignAsync(scope, rows.FindAll(row => !row.IsHidden && row.IsWorkWithin(scope)), cancellationToken);
    }

    /// <summary>
    /// Who moved a period is not part of it. The periods of hidden work are left out, and those whose work lies at a site
    /// outside the scope.
    /// </summary>
    internal async Task<List<MovedPeriod>> ReadMovesAsync(
        AccessScope scope, Guid userId, DateTimeOffset since, DateTimeOffset until, int most, CancellationToken cancellationToken)
    {
        var seen = plans.Within(scope);
        var moves = await context.MaintenanceMoves.AsNoTracking()
            .Where(row => row.MovedAt >= since && row.MovedAt < until && context.MaintenanceOccurrences.Any(one =>
                one.Id == row.OccurrenceId && seen.Any(plan => plan.Id == one.PlanId)))
            .OrderBy(row => row.MovedAt).ThenBy(row => row.Id).Take(most).ToListAsync(cancellationToken);
        var ids = moves.Select(row => row.OccurrenceId).Distinct().ToList();
        var planIds = await context.MaintenanceOccurrences.Where(row => ids.Contains(row.Id)).Select(row => row.PlanId)
            .Distinct().ToListAsync(cancellationToken);
        var found = await seen.Where(row => planIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, cancellationToken);
        var stored = await Recorded(planIds, userId).Where(row => ids.Contains(row.Occurrence.Id)).ToListAsync(cancellationToken);
        var used = stored.Select(row => row.Occurrence.RevisionId).Distinct().ToList();
        var revisions = await context.MaintenancePlanRevisions.AsNoTracking().Where(row => used.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var limits = await context.ReadLimitsAsync(userId, cancellationToken);
        var now = clock.GetUtcNow();
        var shown = stored.Where(row => !row.IsHidden)
            .Select(row => (row.Occurrence.Id, Row: Row.Of(
                found[row.Occurrence.PlanId], revisions[row.Occurrence.RevisionId], row.Occurrence, row.Work, false, now)))
            .Where(row => row.Row.IsWithin(limits) && row.Row.IsWorkWithin(scope)).ToList();
        var periods = shown.Zip(await AssignAsync(scope, shown.ConvertAll(row => row.Row), cancellationToken))
            .ToDictionary(pair => pair.First.Id, pair => pair.Second);
        return
        [
            .. moves.Where(row => periods.ContainsKey(row.OccurrenceId))
                .Select(row => new MovedPeriod(row, periods[row.OccurrenceId])),
        ];
    }

    /// <param name="rows">Without those whose work lies outside the scope.</param>
    private async Task<List<AssignedPeriod>> AssignAsync(
        AccessScope scope, List<Row> rows, CancellationToken cancellationToken) =>
    [
        .. (await ToItemsAsync(scope, rows, cancellationToken)).Zip(rows, (item, row) => row.WorkIn(scope) is { } work
            ? new AssignedPeriod(item, work.FacilityId, work.WorkTypeId, work.AssigneeId, work.TeamId, work.DepartmentId)
            : new AssignedPeriod(
                item, item.FacilityId, row.Revision.WorkTypeId, row.Revision.AssigneeId, row.Revision.TeamId,
                row.Revision.DepartmentId)),
    ];

    /// <summary>
    /// The coming periods without a work order that somebody has by a plan, and those that nobody has in the sites of
    /// the scope. Plans of this person in other sites, and those of a type outside the limit of the reader, are among them
    /// without being visible. What nobody has is left out then.
    /// </summary>
    /// <param name="userId">Who reads. The limit by work type of this person holds.</param>
    /// <param name="since">Not before now, because a period that is late does not come any more.</param>
    /// <param name="until">Does not belong to the time.</param>
    /// <param name="most">
    /// How many plans, records and periods are read at most. When there are more, those with the highest priority stay, then
    /// the earliest ones.
    /// </param>
    internal async Task<ComingPeriods> ReadComingAsync(
        AccessScope scope, Guid userId, Guid membershipId, DateTimeOffset since, DateTimeOffset until, int most,
        CancellationToken cancellationToken)
    {
        var isEverywhere = scope.IsWholeOrganization;
        var sites = scope.FacilityIds ?? [];
        var limits = await context.ReadLimitsAsync(userId, cancellationToken);
        var isLimited = limits is not null;
        List<Guid> types = [.. limits ?? new HashSet<Guid>()];
        var found = await (
            from plan in context.MaintenancePlans.AsNoTracking()
            join revision in context.CurrentRevisions() on plan.Id equals revision.PlanId
            join asset in context.Assets on plan.AssetId equals asset.Id
            where plan.SuspendedAt == null && asset.SampleSetId == null
                && (revision.AssigneeId == membershipId
                    || (revision.AssigneeId == null && (isEverywhere || sites.Contains(asset.FacilityId))
                        && (!isLimited || types.Contains(revision.WorkTypeId))))
            orderby revision.AssigneeId == null, revision.Priority != WorkPriority.VeryHigh, plan.NextAt, plan.Id
            select new { Plan = plan, Revision = revision, asset.FacilityId, asset.LocationId })
            .Take(most + 1).ToListAsync(cancellationToken);
        var isComplete = found.Count <= most;
        var places = found.Take(most).ToDictionary(row => row.Plan.Id);
        var ids = places.Keys.ToList();
        var visible = await plans.Within(scope).Where(row => ids.Contains(row.Id)).Select(row => row.Id)
            .ToHashSetAsync(cancellationToken);

        // The days of a plan begin up to a day earlier or later than those of UTC.
        var first = DateOnly.FromDateTime(since.UtcDateTime).AddDays(-1);
        var last = DateOnly.FromDateTime(until.UtcDateTime).AddDays(1);
        // Read after the plans, because what has a record is not promised any more.
        var recorded = await context.MaintenanceOccurrences.AsNoTracking()
            .Where(row => ids.Contains(row.PlanId) && row.State != MaintenanceOccurrenceState.Withdrawn
                && row.PeriodOn >= first && row.PeriodOn <= last)
            .OrderBy(row => row.PeriodOn).ThenBy(row => row.Id).Take(most + 1).ToListAsync(cancellationToken);
        if (recorded.Count > most)
        {
            // From this day on nobody knows which periods have a record, so none is promised.
            (isComplete, last) = (false, recorded[^1].PeriodOn.AddDays(-1));
        }

        var moved = await (
            from row in context.MaintenanceOccurrences.AsNoTracking()
            join revision in context.MaintenancePlanRevisions on row.RevisionId equals revision.Id
            where ids.Contains(row.PlanId) && row.State == MaintenanceOccurrenceState.Planned
                && row.DueAt >= since && row.DueAt < until
                && (revision.AssigneeId != null || !isLimited || types.Contains(revision.WorkTypeId))
            orderby revision.Priority != WorkPriority.VeryHigh, row.DueAt, row.Id
            select new { Occurrence = row, Revision = revision }).Take(most + 1).ToListAsync(cancellationToken);
        var known = recorded.Concat(moved.Select(row => row.Occurrence)).DistinctBy(row => row.Id)
            .ToLookup(row => row.PlanId);

        // The first one to leave is the least urgent of those that are kept.
        var kept = new PriorityQueue<ComingMaintenance, (bool, DateTimeOffset, Guid, DateOnly)>(
            Comparer<(bool, DateTimeOffset, Guid, DateOnly)>.Create((one, other) => other.CompareTo(one)));
        Keep(moved.Select(row => Of(row.Revision, row.Occurrence.PeriodOn, row.Occurrence.DueAt)));
        foreach (var (id, row) in places)
        {
            Keep(new MaintenancePeriods(row.Plan, known[id]).Coming(row.Revision.ToSchedule(), first)
                .TakeWhile(period => period.On <= last && period.At < until).Where(period => period.At >= since)
                .Select(period => Of(row.Revision, period.On, period.At)));
        }

        return new ComingPeriods(
            [
                .. kept.UnorderedItems.Select(row => row.Element)
                    .OrderBy(row => row.DueAt).ThenBy(row => row.PlanId).ThenBy(row => row.PeriodOn),
            ],
            isComplete);

        ComingMaintenance Of(MaintenancePlanRevision revision, DateOnly periodOn, DateTimeOffset dueAt)
        {
            var place = places[revision.PlanId];
            return new(
                revision.PlanId, periodOn, revision.Title, revision.Priority, dueAt, revision.EstimateMinutes,
                revision.AssigneeId, place.FacilityId, place.LocationId, revision.CategoryId, revision.WorkTypeId,
                revision.TeamId, revision.DepartmentId, visible.Contains(revision.PlanId) && (!isLimited || types.Contains(revision.WorkTypeId)));
        }

        // The rows come in the order of the queue, so nothing is counted beyond the first one that has no room.
        void Keep(IEnumerable<ComingMaintenance> rows)
        {
            foreach (var row in rows)
            {
                var rank = (row.Priority != WorkPriority.VeryHigh, row.DueAt, row.PlanId, row.PeriodOn);
                if (kept.Count < most)
                {
                    kept.Enqueue(row, rank);
                    continue;
                }

                isComplete = false;
                if (ReferenceEquals(kept.EnqueueDequeue(row, rank), row))
                {
                    return;
                }
            }
        }
    }

    private static DateTimeOffset? Earliest(DateTimeOffset? one, DateTimeOffset? other) =>
        one is null || other < one ? other : one;

    private void Check(MaintenanceOccurrenceFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var errors = new Dictionary<string, string[]>();
        if (filter.From.Year < EarliestYear)
        {
            errors["from"] = ["invalid"];
        }

        if (filter.To < filter.From || filter.To.DayNumber - filter.From.DayNumber >= LongestRange
            || filter.To > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddYears(YearsAhead))
        {
            errors["to"] = ["maintenance.range"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>All periods that match, in the order of their targets.</summary>
    private async Task<List<Row>> ReadAsync(
        AccessScope scope, Guid userId, MaintenanceOccurrenceFilter filter, CancellationToken cancellationToken)
    {
        var limits = await context.ReadLimitsAsync(userId, cancellationToken);

        // The days of a plan begin up to a day earlier or later than those of UTC.
        var start = new DateTimeOffset(filter.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
        var end = new DateTimeOffset(filter.To.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
        var found = await plans.Within(scope, filter.FacilityId, filter.AssetId)
            .Where(row => filter.PlanId == null || row.Id == filter.PlanId).ToListAsync(cancellationToken);
        // Also the periods that were moved out of the range: the schedule must not show them at their first target again.
        var stored = await Recorded(found.ConvertAll(row => row.Id), userId)
            .Where(row => (row.Occurrence.PeriodOn >= filter.From && row.Occurrence.PeriodOn <= filter.To)
                || (row.Work != null && row.Work.DueAt != null
                    ? row.Work.DueAt >= start && row.Work.DueAt < end
                    : row.Occurrence.DueAt >= start && row.Occurrence.DueAt < end))
            .OrderBy(row => row.Occurrence.Id).Take(MostPeriods + 1).ToListAsync(cancellationToken);
        return
        [
            .. (await JoinAsync(found, stored, filter.From, filter.To, cancellationToken))
                .Where(row => row.DueOn >= filter.From && row.DueOn <= filter.To && row.IsWithin(limits)
                    && (filter.CategoryId is null || row.Revision.CategoryId == filter.CategoryId)
                    && (filter.Status is null || row.Status == filter.Status))
                .OrderBy(row => row.DueAt).ThenBy(row => row.Plan.Id).ThenBy(row => row.PeriodOn),
        ];
    }

    /// <summary>Work can get a sensitive category later. Its period then looks as if there were no work.</summary>
    private IQueryable<Stored> Recorded(IReadOnlyCollection<Guid> planIds, Guid userId) =>
        from row in context.MaintenanceOccurrences.AsNoTracking()
        join work in context.WorkOrders.AsNoTracking().WithoutForeignSensitive(context, userId)
            on row.WorkOrderId equals (Guid?)work.Id into works
        from work in works.DefaultIfEmpty()
        where planIds.Contains(row.PlanId) && row.State != MaintenanceOccurrenceState.Withdrawn
        select new Stored { Occurrence = row, Work = work };

    /// <summary>
    /// Joins the records with the periods that the schedules still promise. The worker can record a period between both
    /// reads, so what has a record is never promised too.
    /// </summary>
    /// <param name="stored">Read after the plans. Holds at least every record of a period from the first to the last day.</param>
    private async Task<List<Row>> JoinAsync(
        List<MaintenancePlan> found, List<Stored> stored, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var ids = found.ConvertAll(row => row.Id);
        var used = stored.Select(row => row.Occurrence.RevisionId).Distinct().ToList();
        var revisions = await context.MaintenancePlanRevisions.AsNoTracking().Where(row => used.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var current = await context.CurrentRevisions().AsNoTracking().Where(row => ids.Contains(row.PlanId))
            .ToDictionaryAsync(row => row.PlanId, cancellationToken);
        var known = stored.Select(row => row.Occurrence).ToLookup(row => row.PlanId);
        var byId = found.ToDictionary(row => row.Id);
        var rows = stored.ConvertAll(row => Row.Of(
            byId[row.Occurrence.PlanId], revisions[row.Occurrence.RevisionId], row.Occurrence, row.Work, row.IsHidden, now));
        foreach (var plan in found)
        {
            if (current.TryGetValue(plan.Id, out var revision))
            {
                rows.AddRange(new MaintenancePeriods(plan, known[plan.Id]).Coming(revision.ToSchedule(), from)
                    .TakeWhile(period => period.On <= to).Take(MostPeriods + 1 - rows.Count)
                    .Select(period => Row.Of(plan, revision, MaintenancePeriods.Record(period, revision), null, false, now)));
            }

            if (rows.Count > MostPeriods)
            {
                RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["to"] = ["maintenance.too_many_periods"] });
            }
        }

        return rows;
    }

    private async Task<IReadOnlyList<MaintenanceOccurrenceItem>> ToItemsAsync(
        AccessScope scope, List<Row> rows, CancellationToken cancellationToken)
    {
        var labels = await names.ReadAsync([.. rows.Select(row => row.Revision).Distinct()], cancellationToken);
        var places = await names.ReadAssetsAsync([.. rows.Select(row => row.Plan.AssetId).Distinct()], cancellationToken);
        return rows.ConvertAll(row =>
        {
            var work = row.WorkIn(scope);
            var asset = places[row.Plan.AssetId];
            return new MaintenanceOccurrenceItem(
                row.Plan.Id, row.PeriodOn, row.Revision.Title, asset.Reference, asset.FacilityId,
                labels.Categories[row.Revision.CategoryId], row.Status, row.FirstDueAt, row.DueAt,
                row.DueAt.AddMinutes(row.Revision.EstimateMinutes), row.Revision.TimeZone, row.IsFirstDueBroken,
                labels.MaintainerOf(row.Revision), work?.Id, work?.Number);
        });
    }

    private sealed class Stored
    {
        public required MaintenanceOccurrence Occurrence { get; init; }

        public WorkOrder? Work { get; init; }

        /// <summary>The person may not know the work, so also not what happened to it.</summary>
        public bool IsHidden => Occurrence.WorkOrderId is not null && Work is null;
    }

    private sealed record Row(
        MaintenancePlan Plan, MaintenancePlanRevision Revision, DateOnly PeriodOn, DateTimeOffset FirstDueAt,
        DateTimeOffset DueAt, DateOnly DueOn, MaintenanceStatus Status, bool IsFirstDueBroken, WorkOrder? Work,
        bool IsHidden)
    {
        /// <summary>The type of the work, or the one that the plan promises. Planners see only the types of their limit.</summary>
        public bool IsWithin(IReadOnlySet<Guid>? workTypeIds) =>
            workTypeIds is null || workTypeIds.Contains(Work?.WorkTypeId ?? Revision.WorkTypeId);

        /// <summary>The work, only for a reader of its site. It stays at the former site when the asset moves.</summary>
        public WorkOrder? WorkIn(AccessScope scope) => Work is { } made && scope.Includes(made.FacilityId) ? made : null;

        /// <summary>Also true for a period without work.</summary>
        public bool IsWorkWithin(AccessScope scope) => Work is null || WorkIn(scope) is not null;

        public static Row Of(
            MaintenancePlan plan, MaintenancePlanRevision revision, MaintenanceOccurrence row, WorkOrder? work,
            bool isHidden, DateTimeOffset now)
        {
            var due = isHidden ? row.FirstDueAt : work?.DueAt ?? row.DueAt;
            var status = StatusOf(plan, row, work, due, now);
            return new(
                plan, revision, row.PeriodOn, row.FirstDueAt, due, revision.ToSchedule().DayOf(due), status,
                status is not (MaintenanceStatus.Suspended or MaintenanceStatus.Cancelled)
                    && row.FirstDueAt < (work?.ClosedAt ?? now),
                work, isHidden);
        }

        private static MaintenanceStatus StatusOf(
            MaintenancePlan plan, MaintenanceOccurrence row, WorkOrder? work, DateTimeOffset due, DateTimeOffset now) =>
            (row.State, work?.Status) switch
            {
                (_, WorkOrderStatus.Closed) => MaintenanceStatus.Done,
                (_, WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected) => MaintenanceStatus.Cancelled,
                (MaintenanceOccurrenceState.Missed, _) => MaintenanceStatus.Missed,
                (MaintenanceOccurrenceState.Suspended, _) => MaintenanceStatus.Suspended,
                (MaintenanceOccurrenceState.Planned, _) when plan.SuspendedAt is { } stopped =>
                    due < stopped ? MaintenanceStatus.Missed : MaintenanceStatus.Suspended,
                _ => due < now ? MaintenanceStatus.Late : MaintenanceStatus.Coming,
            };
    }
}
