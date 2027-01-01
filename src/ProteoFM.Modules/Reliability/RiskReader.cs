using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <param name="Reason">Why the confidence is what it is.</param>
/// <param name="Method">The written method (ADR-0084) that found it, with its version.</param>
/// <param name="HorizonDays">How many days ahead the sign is about.</param>
/// <param name="Sources">The records that were counted, as far as the reader may see them.</param>
/// <param name="CheckedAt">When the worker looked at it last.</param>
/// <param name="EndedAt">When enough data showed that the sign is over.</param>
public sealed record RiskItem(
    Guid Id, AssetReference Asset, Guid FacilityId, RiskKind Kind, RiskConfidence Confidence, RiskReason Reason,
    string Method, int MethodVersion, int HorizonDays, RiskAction Action, IReadOnlyList<RiskFactor> Factors,
    IReadOnlyList<RiskSource> Sources, DateTimeOffset ObservedAt, DateTimeOffset CheckedAt, DateTimeOffset? EndedAt);

/// <param name="IsOpen">Only the open ones, only the ended ones, or both.</param>
public sealed record RiskFilter(
    Guid? FacilityId, Guid? AssetId, RiskKind? Kind, RiskConfidence? Confidence, bool? IsOpen);

/// <summary>The state of an asset in one word.</summary>
public enum AssetHealthState
{
    /// <summary>There is too little data to say anything. It is never the same as good.</summary>
    Unknown,
    Good,

    /// <summary>There is one sign.</summary>
    Watch,

    /// <summary>There are more signs, or one that rests on much data.</summary>
    Poor,
}

/// <summary>What the method says about one kind at the moment of the reading.</summary>
public sealed record HealthBasis(
    RiskKind Kind, bool IsSign, RiskConfidence Confidence, RiskReason Reason, int HorizonDays,
    IReadOnlyList<RiskFactor> Factors);

/// <param name="LastValueAt">The last value of a sensor that is compared, or null.</param>
/// <param name="Basis">What the word rests on, also what is missing.</param>
/// <param name="Risks">The open observations.</param>
public sealed record AssetHealth(
    AssetReference Asset, AssetHealthState State, RiskConfidence Confidence, DateTimeOffset AssessedAt,
    DateTimeOffset? LastValueAt, string Method, int MethodVersion, IReadOnlyList<HealthBasis> Basis,
    IReadOnlyList<RiskItem> Risks);

/// <summary>Reads the risks and the health of assets. A number that repairs went into needs the view of all repairs.</summary>
public sealed class RiskReader(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, MaintenanceNames names, WorkOrderReader work,
    RiskHistory history, TimeProvider clock)
{
    public Task<Page<RiskItem>> ListAsync(
        ActiveSession active, RiskFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return ExecuteAsync(active, async (view, token) =>
        {
            var rows = Visible(view).Where(row => (filter.Kind == null || row.Kind == filter.Kind)
                && (filter.Confidence == null || row.Confidence == filter.Confidence)
                && (filter.IsOpen == null || (row.EndedAt == null) == filter.IsOpen)
                && (filter.AssetId == null || row.AssetId == filter.AssetId)
                && (filter.FacilityId == null
                    || context.Assets.Any(asset => asset.Id == row.AssetId && asset.FacilityId == filter.FacilityId)));
            var found = await rows.OrderByDescending(row => row.ObservedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<RiskItem>(await DescribeAsync(found, view, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<RiskItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        ExecuteAsync(active, async (view, token) =>
        {
            var row = await Visible(view).SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            return (await DescribeAsync([row], view, token))[0];
        }, cancellationToken);

    public Task<AssetHealth> ReadHealthAsync(ActiveSession active, Guid assetId, CancellationToken cancellationToken) =>
        ExecuteAsync(active, async (view, token) =>
        {
            var asset = await assets.FindAsync(view.Scope, assetId, token);
            var now = clock.GetUtcNow();
            var records = await history.ReadAsync(assetId, view.SeesRepairsOf(asset.FacilityId), isPast: false, token);
            var past = await history.ReadPastAsync(records, now, token);
            var results = Enum.GetValues<RiskKind>().Select(kind => RiskMethod.Assess(kind, past, now)).ToList();
            var open = await Visible(view).Where(row => row.AssetId == assetId && row.EndedAt == null)
                .OrderBy(row => row.Kind).ToListAsync(token);
            var state = StateOf(results, open);
            var sensors = records.Sensors.Select(row => row.Id).ToList();
            var last = await context.Samples.AsNoTracking().Where(row => sensors.Contains(row.ChannelId))
                .MaxAsync(row => (DateTimeOffset?)row.ObservedAt, token);
            return new AssetHealth(
                new(asset.Id, asset.Code, asset.Name, asset.SampleSetId is not null), state, ConfidenceOf(state, results, open),
                now, last, RiskMethod.Name, RiskMethod.Version,
                results.ConvertAll(row => new HealthBasis(
                    row.Kind, row.IsSign, row.Confidence, row.Reason, RiskMethod.HorizonDaysOf(row.Kind), row.Factors)),
                await DescribeAsync(open, view, token));
        }, cancellationToken);

    /// <summary>A sensor that is silent leaves the state unknown, also when nothing else is wrong.</summary>
    public static AssetHealthState StateOf(
        IReadOnlyCollection<RiskAssessment> results, IReadOnlyCollection<AssetRisk> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        var signs = results.Where(row => row.IsSign).Select(row => row.Kind).Concat(open.Select(row => row.Kind))
            .Distinct().Count();
        if (signs > 0)
        {
            return signs > 1 || results.Any(row => row is { IsSign: true, Confidence: RiskConfidence.High })
                ? AssetHealthState.Poor
                : AssetHealthState.Watch;
        }

        return results.All(row => row.Confidence is RiskConfidence.Insufficient)
            || results.Any(row => row.Reason is RiskReason.SensorGap)
                ? AssetHealthState.Unknown
                : AssetHealthState.Good;
    }

    private static RiskConfidence ConfidenceOf(
        AssetHealthState state, List<RiskAssessment> results, List<AssetRisk> open) =>
        state is AssetHealthState.Unknown
            ? RiskConfidence.Insufficient
            : results.Select(row => row.Confidence).Where(row => row is not RiskConfidence.Insufficient)
                .Concat(open.Select(row => row.Confidence)).Min();

    private Task<T> ExecuteAsync<T>(
        ActiveSession active, Func<RiskView, CancellationToken, Task<T>> read, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(
            active,
            async (grants, token) => await read(await ViewOfAsync(grants, active.UserId, token), token),
            cancellationToken);

    /// <exception cref="RejectedException">The person may not see assets.</exception>
    private async Task<RiskView> ViewOfAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        new(
            AccessRules.ScopeOf(grants, Permission.ViewAssets)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden"),
            await context.ReadLimitsAsync(userId, cancellationToken) is null
                ? AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)
                : null,
            grants, userId);

    private IQueryable<AssetRisk> Visible(RiskView view)
    {
        var seen = assets.Within(view.Scope);
        var seesAll = view.Repairs is { IsWholeOrganization: true };
        var facilities = view.Repairs?.FacilityIds ?? [];
        return context.AssetRisks.AsNoTracking().Where(row => seen.Any(asset => asset.Id == row.AssetId
            && (!row.CountsWork || seesAll || facilities.Contains(asset.FacilityId))));
    }

    private async Task<List<RiskItem>> DescribeAsync(
        List<AssetRisk> rows, RiskView view, CancellationToken cancellationToken)
    {
        var known = await names.ReadAssetsAsync(
            [.. rows.Select(row => row.AssetId).Distinct()], cancellationToken);
        var ids = rows.SelectMany(row => row.Sources).Where(row => row.Kind is RiskSourceKind.WorkOrder)
            .Select(row => row.Id).Distinct().ToList();
        var repairs = await work.VisibleOrNone(view.Grants, view.UserId).AsNoTracking().Where(row => ids.Contains(row.Id))
            .Select(row => row.Id).ToHashSetAsync(cancellationToken);
        return rows.ConvertAll(row => new RiskItem(
            row.Id, known[row.AssetId].Reference, known[row.AssetId].FacilityId, row.Kind, row.Confidence, row.Reason,
            row.Method, row.MethodVersion, row.HorizonDays, row.Action, row.Factors,
            [.. row.Sources.Where(source => source.Kind is not RiskSourceKind.WorkOrder || repairs.Contains(source.Id))],
            row.ObservedAt, row.CheckedAt, row.EndedAt));
    }

    /// <param name="Scope">The sites whose assets the person sees.</param>
    /// <param name="Repairs">The sites whose repairs the person sees all of, or null.</param>
    private sealed record RiskView(
        AccessScope Scope, AccessScope? Repairs, IReadOnlyCollection<AccessGrant> Grants, Guid UserId)
    {
        public bool SeesRepairsOf(Guid facilityId) => Repairs?.Includes(facilityId) is true;
    }
}
