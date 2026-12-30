using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Measurements;

/// <summary>Shows the measurements to people who see the assets of the site.</summary>
public sealed class MeasurementReader(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, WorkOrderReader works, MaintenanceNames names,
    TimeProvider clock)
{
    public Task<Page<MeasurementItem>> ListAsync(
        ActiveSession active, MeasurementFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var matches = Filter(WithText(Within(ScopeOf(grants), filter.FacilityId), filter.Search), filter);
            if (filter.WorkOrderId is { } workOrderId)
            {
                var work = works.Visible(grants, active.UserId).Where(row => row.Id == workOrderId);
                matches = matches.Where(row => work.Any(order =>
                    context.MeterReadingTasks.Any(task => task.WorkOrderId == order.Id && task.MeterId == row.Id)
                    || context.MeasurementAlarms.Any(alarm => alarm.WorkOrderId == order.Id && alarm.MeterId == row.Id)));
            }

            var rows = await matches.OrderByDescending(row => row.IsActive).ThenBy(row => row.NextReadingAt)
                .ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<MeasurementItem>(await ReadItemsAsync(rows, token), await matches.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The kinds that the organization uses in the sites of the person, for the filter and the form.</summary>
    public Task<IReadOnlyList<string>> ReadKindsAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync<IReadOnlyList<string>>(active, Permission.ViewAssets, async (scope, token) =>
        {
            var seen = Within(scope);
            return await context.MeasurementDefinitions.Where(row => seen.Any(meter => meter.Id == row.MeterId))
                .Select(row => row.Kind).Distinct().OrderBy(kind => kind).ToListAsync(token);
        }, cancellationToken);

    public Task<MeasurementDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) => await DescribeAsync(
                active.UserId, grants, await FindAsync(ScopeOf(grants), id, token), token),
            cancellationToken);
    }

    /// <summary>The latest reading first. A late one stands where it was read.</summary>
    /// <param name="active">The person.</param>
    /// <param name="id">The measurement.</param>
    /// <param name="isWaiting">True for only those that wait for a planner.</param>
    /// <param name="page">Which part.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public Task<Page<MeasurementReadingItem>> ReadHistoryAsync(
        ActiveSession active, Guid id, bool isWaiting, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = ScopeOf(grants);
            await FindAsync(scope, id, token);
            var matches = (isWaiting ? context.WaitingReadings() : context.MeterReadings).AsNoTracking()
                .Where(row => row.MeterId == id);
            var rows = await matches.OrderByDescending(row => row.ObservedAt).ThenByDescending(row => row.RecordedAt)
                .ThenByDescending(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var ids = rows.ConvertAll(row => row.Id);
            var reviews = await context.MeasurementReviews.AsNoTracking().Where(row => ids.Contains(row.ReadingId))
                .ToDictionaryAsync(row => row.ReadingId, token);
            var users = await names.ReadUsersAsync(
                rows.Select(row => (Guid?)row.RecordedBy).Concat(reviews.Values.Select(row => (Guid?)row.DecidedBy)), token);
            var seen = await ReadWorksAsync(grants, active.UserId, rows.Select(row => row.WorkOrderId), token);
            var devices = await ReadDevicesAsync(scope, rows.Select(row => row.DeviceId), token);
            return new Page<MeasurementReadingItem>(
                rows.ConvertAll(row => new MeasurementReadingItem(
                    row.Id, row.Value, row.ObservedAt, row.RecordedAt, users.GetValueOrDefault(row.RecordedBy), row.Origin,
                    row.ExternalId, row.WorkOrderId is { } work ? seen.GetValueOrDefault(work) : null,
                    row.DeviceId is { } device ? devices.GetValueOrDefault(device) : null, row.ReviewReason,
                    reviews.TryGetValue(row.Id, out var review)
                        ? new MeasurementReviewItem(
                            review.IsAccepted, review.Reason, users.GetValueOrDefault(review.DecidedBy), review.DecidedAt)
                        : null)),
                await matches.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Every version of the limits, the latest first.</summary>
    public Task<Page<MeasurementLimitItem>> ReadLimitsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            await FindAsync(scope, id, token);
            var matches = context.MeasurementLimits.AsNoTracking().Where(row => row.MeterId == id);
            var rows = await matches.OrderByDescending(row => row.Number).Skip(page.Offset).Take(page.Size)
                .ToListAsync(token);
            return new Page<MeasurementLimitItem>(await DescribeLimitsAsync(rows, token), await matches.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The latest alarm first.</summary>
    public Task<Page<MeasurementAlarmItem>> ReadAlarmsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await FindAsync(ScopeOf(grants), id, token);
            var matches = context.MeasurementAlarms.AsNoTracking().Where(row => row.MeterId == id);
            var rows = await matches.OrderByDescending(row => row.StartedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<MeasurementAlarmItem>(
                await DescribeAlarmsAsync(rows, grants, active.UserId, token), await matches.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The measurements whose asset or location stands in a site of the person now.</summary>
    internal IQueryable<Meter> Within(AccessScope scope, Guid? facilityId = null)
    {
        var seenAssets = assets.Within(scope).Where(row => facilityId == null || row.FacilityId == facilityId);
        var seenLocations = context.LocationsWithin(scope).Where(row => facilityId == null || row.FacilityId == facilityId);
        return context.Meters.AsNoTracking().Where(row =>
            context.MeasurementDefinitions.Any(definition => definition.MeterId == row.Id)
            && (seenAssets.Any(asset => asset.Id == row.AssetId) || seenLocations.Any(place => place.Id == row.LocationId)));
    }

    internal static AccessScope ScopeOf(IReadOnlyCollection<AccessGrant> grants) =>
        AccessRules.ScopeOf(grants, Permission.ViewAssets)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");

    internal async Task<Meter> FindAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        await Within(scope).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    internal async Task<MeasurementDetails> DescribeAsync(
        Guid userId, IReadOnlyCollection<AccessGrant> grants, Meter meter, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var item = (await ReadItemsAsync([meter], cancellationToken))[0];
        var definition = await context.MeasurementDefinitions.AsNoTracking()
            .SingleAsync(row => row.MeterId == meter.Id, cancellationToken);
        var type = await context.WorkTypes.AsNoTracking().Where(row => row.Id == meter.ReadingWorkTypeId)
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name)).SingleAsync(cancellationToken);
        var limits = await context.MeasurementLimits.AsNoTracking()
            .Where(row => row.MeterId == meter.Id && row.ValidFrom <= now).OrderByDescending(row => row.ValidFrom)
            .ThenByDescending(row => row.Number).Take(1).ToListAsync(cancellationToken);
        var alarms = await context.MeasurementAlarms.AsNoTracking()
            .Where(row => row.MeterId == meter.Id && row.EndedAt == null).ToListAsync(cancellationToken);
        var unfinished = context.WorkOrders.Unfinished();
        var asked = await context.MeterReadingTasks.AsNoTracking()
            .Where(row => row.MeterId == meter.Id && row.AnsweredAt == null
                && unfinished.Any(work => work.Id == row.WorkOrderId))
            .Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(cancellationToken);
        return new MeasurementDetails(
            item, meter.Version, meter.IntervalDays, meter.ReadingTitle, type,
            (await ReadWorksAsync(grants, userId, [asked], cancellationToken)).Values.SingleOrDefault(),
            (await ReadDevicesAsync(ScopeOf(grants), [definition.DeviceId], cancellationToken)).Values.SingleOrDefault(),
            definition.ReviewsInvalidDevice,
            (await DescribeLimitsAsync(limits, cancellationToken)).SingleOrDefault(),
            (await DescribeAlarmsAsync(alarms, grants, userId, cancellationToken)).SingleOrDefault());
    }

    internal async Task<IReadOnlyList<MeasurementLimitItem>> DescribeLimitsAsync(
        IReadOnlyCollection<MeasurementLimit> rows, CancellationToken cancellationToken)
    {
        var users = await names.ReadUsersAsync(rows.Select(row => (Guid?)row.CreatedBy), cancellationToken);
        return [.. rows.Select(row => new MeasurementLimitItem(
            row.Id, row.Number, row.ValidFrom, row.Operator, row.Lower, row.Upper, row.MakesWork, row.Title, row.Priority,
            users.GetValueOrDefault(row.CreatedBy), row.CreatedAt))];
    }

    internal async Task<IReadOnlyList<MeasurementAlarmItem>> DescribeAlarmsAsync(
        IReadOnlyCollection<MeasurementAlarm> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        CancellationToken cancellationToken)
    {
        var readings = rows.Select(row => row.ReadingId).ToList();
        var values = await context.MeterReadings.Where(row => readings.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Value, cancellationToken);
        var seen = await ReadWorksAsync(grants, userId, rows.Select(row => row.WorkOrderId), cancellationToken);
        return [.. rows.Select(row => new MeasurementAlarmItem(
            row.Id, row.LimitId, row.ReadingId, values[row.ReadingId], row.StartedAt, row.EndingReadingId, row.EndedAt,
            row.WorkOrderId is { } work ? seen.GetValueOrDefault(work) : null))];
    }

    private IQueryable<Meter> Filter(IQueryable<Meter> meters, MeasurementFilter filter)
    {
        var now = clock.GetUtcNow();
        var from = filter.ReadFrom?.ToUniversalTime();
        var to = filter.ReadTo?.ToUniversalTime();
        var kind = FieldChecks.CanBeStored(filter.Kind) ? filter.Kind : "";
        var rows = meters.Where(row =>
            (filter.TeamId == null || row.ReadingTeamId == filter.TeamId)
            && (filter.AssetId == null || row.AssetId == filter.AssetId)
            && (filter.LocationId == null || row.LocationId == filter.LocationId)
            && (kind == null || context.MeasurementDefinitions.Any(
                definition => definition.MeterId == row.Id && definition.Kind == kind)));
        if (filter.IsOverdue is { } isOverdue)
        {
            rows = rows.Where(row => (row.IsActive && row.NextReadingAt <= now) == isOverdue);
        }

        if (filter.HasAlarm is { } hasAlarm)
        {
            rows = rows.Where(row => context.MeasurementAlarms.Any(
                alarm => alarm.MeterId == row.Id && alarm.EndedAt == null) == hasAlarm);
        }

        return from is null && to is null ? rows : rows.Where(row => context.MeterReadings.Any(reading =>
            reading.MeterId == row.Id && (from == null || reading.ObservedAt >= from)
            && (to == null || reading.ObservedAt < to)));
    }

    private IQueryable<Meter> WithText(IQueryable<Meter> meters, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return meters;
        }

        var pattern = SearchPattern.Containing(search);
        return meters.Where(meter =>
            EF.Functions.ILike(meter.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || context.Assets.Any(asset => asset.Id == meter.AssetId
                && (EF.Functions.ILike(asset.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(asset.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)))
            || context.Locations.Any(place => place.Id == meter.LocationId
                && (EF.Functions.ILike(place.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(place.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape))));
    }

    private async Task<List<MeasurementItem>> ReadItemsAsync(List<Meter> rows, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var ids = rows.ConvertAll(row => row.Id);
        var assetIds = rows.Select(row => row.AssetId).OfType<Guid>().ToList();
        var locationIds = rows.Select(row => row.LocationId).OfType<Guid>().ToList();
        var teamIds = rows.ConvertAll(row => row.ReadingTeamId);
        var placed = await names.ReadAssetsAsync(assetIds, cancellationToken);
        var located = await context.Locations.AsNoTracking().Where(row => locationIds.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new { row.FacilityId, Place = new MeasuredLocation(row.Id, row.Code, row.Name) },
            cancellationToken);
        var teams = await context.Teams.AsNoTracking().Where(row => teamIds.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new NamedReference(row.Id, row.Name), cancellationToken);
        var definitions = await context.MeasurementDefinitions.AsNoTracking().Where(row => ids.Contains(row.MeterId))
            .ToDictionaryAsync(row => row.MeterId, cancellationToken);
        var present = await context.ReadPresentAsync(ids, cancellationToken);
        var alarms = await context.MeasurementAlarms.Where(row => ids.Contains(row.MeterId) && row.EndedAt == null)
            .ToDictionaryAsync(row => row.MeterId, row => row.StartedAt, cancellationToken);
        var waiting = await context.WaitingReadings().Where(row => ids.Contains(row.MeterId)).GroupBy(row => row.MeterId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);
        return rows.ConvertAll(row =>
        {
            var asset = row.AssetId is { } assetId ? placed[assetId] : null;
            var location = row.LocationId is { } locationId ? located[locationId] : null;
            var definition = definitions[row.Id];
            return new MeasurementItem(
                row.Id, row.Name, definition.Kind, row.Unit, definition.Decimals, asset?.Reference, location?.Place,
                asset?.FacilityId ?? location!.FacilityId, teams[row.ReadingTeamId], row.IsActive,
                present.GetValueOrDefault(row.Id), row.NextReadingAt, row.IsActive && row.NextReadingAt <= now,
                alarms.TryGetValue(row.Id, out var since) ? since : null, waiting.GetValueOrDefault(row.Id));
        });
    }

    /// <summary>Only the work that the person may open. Work can get a sensitive category later.</summary>
    private async Task<Dictionary<Guid, MeterWork>> ReadWorksAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, IEnumerable<Guid?> workOrderIds, CancellationToken cancellationToken)
    {
        var ids = workOrderIds.OfType<Guid>().Distinct().ToList();
        return (await works.Visible(grants, userId).AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToListAsync(cancellationToken)).ToDictionary(row => row.Id, row => new MeterWork(row.Id, row.Number, row.Status));
    }

    private Task<Dictionary<Guid, AssetReference>> ReadDevicesAsync(
        AccessScope scope, IEnumerable<Guid?> deviceIds, CancellationToken cancellationToken)
    {
        var ids = deviceIds.OfType<Guid>().Distinct().ToList();
        return assets.Within(scope).Where(row => ids.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new AssetReference(row.Id, row.Code, row.Name, row.SampleSetId != null), cancellationToken);
    }
}
