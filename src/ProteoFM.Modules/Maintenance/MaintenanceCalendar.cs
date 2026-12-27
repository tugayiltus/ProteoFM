using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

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
            var work = row.Work is { } made && scope.Includes(made.FacilityId) ? made : null;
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
        DateTimeOffset DueAt, DateOnly DueOn, MaintenanceStatus Status, bool IsFirstDueBroken, WorkOrder? Work)
    {
        /// <summary>The type of the work, or the one that the plan promises. Planners see only the types of their limit.</summary>
        public bool IsWithin(IReadOnlySet<Guid>? workTypeIds) =>
            workTypeIds is null || workTypeIds.Contains(Work?.WorkTypeId ?? Revision.WorkTypeId);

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
                work);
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
