using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

/// <summary>Which meters a person asks for. The text is looked for in the name of the meter and in the asset.</summary>
/// <param name="Search">Any part of the name, the asset name or the asset code.</param>
/// <param name="FacilityId">Only one site.</param>
/// <param name="AssetId">Only one asset.</param>
/// <param name="IsOverdue">True for the meters whose next reading is late, false for the others, null for all.</param>
public sealed record MeterFilter(string? Search, Guid? FacilityId, Guid? AssetId, bool? IsOverdue);

/// <summary>What a meter showed at one time.</summary>
public sealed record MeterValue(decimal Value, DateTimeOffset ObservedAt);

/// <param name="Id">The meter.</param>
/// <param name="Name">What is measured.</param>
/// <param name="Unit">The unit of every value.</param>
/// <param name="Kind">A counter only rises. A gauge shows a value of the moment.</param>
/// <param name="Asset">Where it is.</param>
/// <param name="FacilityId">The present site of the asset.</param>
/// <param name="IsActive">False when it is out of use.</param>
/// <param name="Present">The reading that was taken last. Null before the first one.</param>
/// <param name="NextReadingAt">When the next reading is due.</param>
/// <param name="IsOverdue">The next reading is late, so the present value is not up to date.</param>
public sealed record MeterItem(
    Guid Id, string Name, string Unit, MeterKind Kind, AssetReference Asset, Guid FacilityId, bool IsActive,
    MeterValue? Present, DateTimeOffset NextReadingAt, bool IsOverdue);

public sealed record MeterWork(Guid Id, string Number, WorkOrderStatus Status);

/// <summary>Where a rule by use stands.</summary>
/// <param name="LastValue">What the counter showed at the last maintenance.</param>
/// <param name="LastAt">When this was read. Null when a planner named the value.</param>
/// <param name="Target">What the present counter shows when the next maintenance is due.</param>
/// <param name="Remaining">The units of use until then, negative when it is late. Null before the first reading.</param>
public sealed record MeterUseState(decimal LastValue, DateTimeOffset? LastAt, decimal Target, decimal? Remaining);

/// <param name="Id">The rule.</param>
/// <param name="Version">Send it back with a change.</param>
/// <param name="Condition">What is compared.</param>
/// <param name="Threshold">The limit, or the units of use between two maintenances.</param>
/// <param name="IsActive">False when it makes no work.</param>
/// <param name="Title">The title of the work.</param>
/// <param name="Description">What has to be done.</param>
/// <param name="WorkType">The type of the work.</param>
/// <param name="Category">The category of the work, if any.</param>
/// <param name="Priority">How urgent the work is.</param>
/// <param name="Team">The team that gets the work.</param>
/// <param name="Use">Only for a rule by use.</param>
/// <param name="OpenWork">Work of this rule that is not finished.</param>
public sealed record MeterRuleDetails(
    Guid Id, int Version, MeterCondition Condition, decimal Threshold, bool IsActive, string Title, string Description,
    WorkTypeReference WorkType, NamedReference? Category, WorkPriority Priority, NamedReference Team, MeterUseState? Use,
    MeterWork? OpenWork);

/// <param name="Meter">What the list shows.</param>
/// <param name="Version">Send it back with a change or a reset.</param>
/// <param name="IntervalDays">So many days after a reading the next one is due.</param>
/// <param name="ReadingTitle">The title of the work that asks for a reading.</param>
/// <param name="ReadingWorkType">The type of this work.</param>
/// <param name="ReadingTeam">The team that reads the meter.</param>
/// <param name="ReadingWork">The work that asks for a reading and has no answer yet.</param>
/// <param name="Rules">The oldest first.</param>
public sealed record MeterDetails(
    MeterItem Meter, int Version, int IntervalDays, string ReadingTitle, WorkTypeReference ReadingWorkType,
    NamedReference ReadingTeam, MeterWork? ReadingWork, IReadOnlyList<MeterRuleDetails> Rules);

/// <param name="Id">The line.</param>
/// <param name="Kind">A reading, or a reset after which the counter starts again.</param>
/// <param name="Epoch">The number of resets before it.</param>
/// <param name="Value">In the unit of the meter.</param>
/// <param name="ObservedAt">When the meter was read.</param>
/// <param name="RecordedAt">When it was written down.</param>
/// <param name="RecordedBy">Who wrote it down.</param>
/// <param name="Work">The work during which it was read.</param>
/// <param name="CorrectsId">The line whose place it takes.</param>
/// <param name="CorrectedById">The line that takes its place. It no longer counts then.</param>
/// <param name="Reason">For a correction and a reset.</param>
public sealed record MeterHistoryItem(
    Guid Id, MeterReadingKind Kind, int Epoch, decimal Value, DateTimeOffset ObservedAt, DateTimeOffset RecordedAt,
    string? RecordedBy, MeterWork? Work, Guid? CorrectsId, Guid? CorrectedById, string? Reason);

/// <summary>Shows the meters to people who see the assets of the site.</summary>
public sealed class MeterReader(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, MaintenanceNames names, TimeProvider clock)
{
    public Task<Page<MeterItem>> ListAsync(
        ActiveSession active, MeterFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var now = clock.GetUtcNow();
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var matches = WithText(Within(scope, filter.FacilityId, filter.AssetId), filter.Search);
            if (filter.IsOverdue is { } isOverdue)
            {
                matches = matches.Where(row => (row.IsActive && row.NextReadingAt <= now) == isOverdue);
            }

            var rows = await matches.OrderByDescending(row => row.IsActive).ThenBy(row => row.NextReadingAt)
                .ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var places = await names.ReadAssetsAsync(rows.ConvertAll(row => row.AssetId), token);
            var present = await ReadPresentAsync(rows.ConvertAll(row => row.Id), token);
            return new Page<MeterItem>(
                rows.ConvertAll(row => ItemOf(row, places[row.AssetId], present.GetValueOrDefault(row.Id), now)),
                await matches.CountAsync(token));
        }, cancellationToken);
    }

    public Task<MeterDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(
            active, Permission.ViewAssets,
            async (scope, token) => await DescribeAsync(active.UserId, scope, await FindAsync(scope, id, token), token),
            cancellationToken);
    }

    /// <summary>The latest line first. A late reading stands where it was read.</summary>
    public Task<Page<MeterHistoryItem>> ReadHistoryAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            await FindAsync(scope, id, token);
            var matches = context.MeterReadings.AsNoTracking().Where(row => row.MeterId == id);
            var rows = await matches.OrderByDescending(row => row.ObservedAt).ThenByDescending(row => row.RecordedAt)
                .ThenByDescending(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var ids = rows.ConvertAll(row => row.Id);
            var corrections = await context.MeterReadings.AsNoTracking()
                .Where(row => row.CorrectsId != null && ids.Contains(row.CorrectsId.Value))
                .ToDictionaryAsync(row => row.CorrectsId!.Value, row => row.Id, token);
            var users = await names.ReadUsersAsync(rows.Select(row => (Guid?)row.RecordedBy), token);
            var works = await ReadWorksAsync(scope, active.UserId, rows.Select(row => row.WorkOrderId), token);
            return new Page<MeterHistoryItem>(
                rows.ConvertAll(row => new MeterHistoryItem(
                    row.Id, row.Kind, row.Epoch, row.Value, row.ObservedAt, row.RecordedAt,
                    users.GetValueOrDefault(row.RecordedBy),
                    row.WorkOrderId is { } work ? works.GetValueOrDefault(work) : null, row.CorrectsId,
                    corrections.TryGetValue(row.Id, out var by) ? by : null, row.Reason)),
                await matches.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The meters whose asset stands in a site of the person now.</summary>
    internal IQueryable<Meter> Within(AccessScope scope, Guid? facilityId = null, Guid? assetId = null)
    {
        var places = assets.Within(scope)
            .Where(row => (facilityId == null || row.FacilityId == facilityId) && (assetId == null || row.Id == assetId));
        return context.Meters.AsNoTracking().Where(row => places.Any(asset => asset.Id == row.AssetId));
    }

    internal async Task<MeterDetails> DescribeAsync(
        Guid userId, AccessScope scope, Meter meter, CancellationToken cancellationToken)
    {
        var place = (await names.ReadAssetsAsync([meter.AssetId], cancellationToken))[meter.AssetId];
        var present = await context.FindPresentAsync(meter, cancellationToken);
        var rules = await context.MeterRules.AsNoTracking().Where(row => row.MeterId == meter.Id)
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToListAsync(cancellationToken);
        var crossings = await context.ReadCrossingsAsync(rules.ConvertAll(row => row.Id), cancellationToken);
        var unfinished = context.WorkOrders.Unfinished();
        var asked = await context.MeterReadingTasks.AsNoTracking()
            .Where(row => row.MeterId == meter.Id && row.AnsweredAt == null
                && unfinished.Any(work => work.Id == row.WorkOrderId))
            .Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(cancellationToken);
        var open = rules.ToDictionary(
            row => row.Id, row => MeterProgress.Of(row.StartSetAt, [.. crossings[row.Id]]).Open?.WorkOrderId);
        var works = await ReadWorksAsync(scope, userId, open.Values.Append(asked), cancellationToken);
        var types = await ReadWorkTypesAsync(
            [meter.ReadingWorkTypeId, .. rules.Select(row => row.WorkTypeId)], cancellationToken);
        var teams = await ReadTeamsAsync([meter.ReadingTeamId, .. rules.Select(row => row.TeamId)], cancellationToken);
        var categoryIds = rules.Select(row => row.CategoryId).OfType<Guid>().ToList();
        var categories = await context.RequestCategories.AsNoTracking().Where(row => categoryIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => new NamedReference(row.Id, row.Name), cancellationToken);
        var use = await context.ReadUseAsync(meter.Id, cancellationToken);
        var details = new List<MeterRuleDetails>(rules.Count);
        foreach (var rule in rules)
        {
            details.Add(new MeterRuleDetails(
                rule.Id, rule.Version, rule.Condition, rule.Threshold, rule.IsActive, rule.Title, rule.Description,
                types[rule.WorkTypeId], rule.CategoryId is { } category ? categories[category] : null, rule.Priority,
                teams[rule.TeamId],
                rule.Condition is MeterCondition.EveryUse
                    ? await ReadStateAsync(meter, rule, use, present, [.. crossings[rule.Id]], cancellationToken) : null,
                open[rule.Id] is { } work ? works.GetValueOrDefault(work) : null));
        }

        return new MeterDetails(
            ItemOf(meter, place, present is null ? null : new MeterValue(present.Value, present.ObservedAt), clock.GetUtcNow()),
            meter.Version, meter.IntervalDays, meter.ReadingTitle, types[meter.ReadingWorkTypeId],
            teams[meter.ReadingTeamId], asked is { } reading ? works.GetValueOrDefault(reading) : null, details);
    }

    private static MeterItem ItemOf(
        Meter row, MaintenanceNames.PlannedAsset place, MeterValue? present, DateTimeOffset now) => new(
            row.Id, row.Name, row.Unit, row.Kind, place.Reference, place.FacilityId, row.IsActive, present,
            row.NextReadingAt, row.IsActive && row.NextReadingAt <= now);

    private async Task<MeterUseState> ReadStateAsync(
        Meter meter, MeterRule rule, MeterUse use, MeterReading? present, IReadOnlyCollection<CrossingState> crossings,
        CancellationToken cancellationToken)
    {
        var target = await context.ReadTargetAsync(meter, rule, use, crossings, cancellationToken);
        return new MeterUseState(
            target.LastValue, target.LastAt, use.ShownAt(meter.Epoch, target.Total),
            present is null ? null : target.Total - use.TotalOf(present.Epoch, present.Value));
    }

    private async Task<Meter> FindAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        await Within(scope).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    private async Task<Dictionary<Guid, MeterValue>> ReadPresentAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await context.Meters.AsNoTracking().Where(row => ids.Contains(row.Id)).Select(meter => new
        {
            meter.Id,
            Present = context.MeterReadings
                .Where(row => row.MeterId == meter.Id && !context.MeterReadings.Any(other => other.CorrectsId == row.Id))
                .OrderByDescending(row => row.Epoch).ThenByDescending(row => row.ObservedAt)
                .ThenByDescending(row => meter.Kind == MeterKind.Counter ? row.Value : 0)
                .ThenByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id)
                .Select(row => new MeterValue(row.Value, row.ObservedAt)).FirstOrDefault(),
        }).ToListAsync(cancellationToken))
        .Where(row => row.Present is not null).ToDictionary(row => row.Id, row => row.Present!);

    /// <summary>
    /// Work can get a sensitive category later. Then only the people who handle it see it here. It also stays in its site
    /// when the asset moves.
    /// </summary>
    private async Task<Dictionary<Guid, MeterWork>> ReadWorksAsync(
        AccessScope scope, Guid userId, IEnumerable<Guid?> workOrderIds, CancellationToken cancellationToken)
    {
        var ids = workOrderIds.OfType<Guid>().Distinct().ToList();
        return (await context.SeenWork(scope, userId).AsNoTracking()
            .Where(row => ids.Contains(row.Id)).ToListAsync(cancellationToken))
            .ToDictionary(row => row.Id, row => new MeterWork(row.Id, row.Number, row.Status));
    }

    private Task<Dictionary<Guid, WorkTypeReference>> ReadWorkTypesAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        context.WorkTypes.AsNoTracking().Where(row => ids.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new WorkTypeReference(row.Id, row.Key, row.Name), cancellationToken);

    private Task<Dictionary<Guid, NamedReference>> ReadTeamsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        context.Teams.AsNoTracking().Where(row => ids.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new NamedReference(row.Id, row.Name), cancellationToken);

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
                    || EF.Functions.ILike(asset.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape))));
    }
}
