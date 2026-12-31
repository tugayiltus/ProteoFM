using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <param name="Id">The failure mode.</param>
/// <param name="Name">What the organization calls it.</param>
public sealed record FailureModeReference(Guid Id, string Name);

/// <param name="Id">The work.</param>
/// <param name="Number">What people call it.</param>
/// <param name="Title">What is to be done.</param>
/// <param name="Status">The state of the work. It says nothing about the asset.</param>
public sealed record DowntimeWork(Guid Id, string Number, string Title, WorkOrderStatus Status);

/// <param name="IsPlanned">True when it was known before that the asset would stand still.</param>
/// <param name="StartedAt">When it stopped.</param>
/// <param name="EndedAt">When it ran again, or null while it stands still.</param>
/// <param name="FailureMode">How it broke, if somebody said so.</param>
/// <param name="Reason">Why it stood still.</param>
/// <param name="Effect">What that caused.</param>
/// <param name="RootCause">What was behind it.</param>
/// <param name="Work">The work that belongs to it, or null when there is none that the reader may see.</param>
public sealed record DowntimeValues(
    bool IsPlanned, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, FailureModeReference? FailureMode, string Reason,
    string? Effect, string? RootCause, DowntimeWork? Work);

/// <param name="SourceSystem">The system that sent the alarm.</param>
/// <param name="Device">What this system calls the machine.</param>
/// <param name="Code">The code of the alarm.</param>
public sealed record DowntimeMachine(string SourceSystem, string Device, string Code);

/// <param name="Id">The downtime.</param>
/// <param name="AssetId">The asset that stood still.</param>
/// <param name="Values">What is known about it now.</param>
/// <param name="RecordedByName">Who recorded it, or null when a machine did or the person is not a member any more.</param>
/// <param name="RecordedAt">When it was recorded.</param>
/// <param name="EndedByName">Who ended it, or null when a machine did or it was recorded with its end.</param>
/// <param name="IsCorrected">True when somebody corrected it later.</param>
/// <param name="Version">Has to come back with the next change.</param>
/// <param name="Machine">The machine whose alarm recorded it, or null when a person did.</param>
public sealed record DowntimeItem(
    Guid Id, Guid AssetId, DowntimeValues Values, string? RecordedByName, DateTimeOffset RecordedAt, string? EndedByName,
    bool IsCorrected, int Version, DowntimeMachine? Machine);

/// <param name="Before">The values that were there before.</param>
/// <param name="Reason">Why they were wrong.</param>
/// <param name="CorrectedByName">Who corrected them, or null when the person is not a member any more.</param>
/// <param name="CorrectedAt">When that was.</param>
public sealed record DowntimeCorrectionItem(
    DowntimeValues Before, string Reason, string? CorrectedByName, DateTimeOffset CorrectedAt);

/// <param name="Downtime">What is known now.</param>
/// <param name="Corrections">What was there before, the latest first.</param>
public sealed record DowntimeDetails(DowntimeItem Downtime, IReadOnlyList<DowntimeCorrectionItem> Corrections);

/// <summary>Shows when an asset stood still, to everybody who may see the asset.</summary>
public sealed class DowntimeReader(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, WorkOrderReader work)
{
    /// <summary>The downtimes of one asset, the latest first.</summary>
    public Task<Page<DowntimeItem>> ListAsync(
        ActiveSession active, Guid assetId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return ExecuteAsync(active, async (scope, grants, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var rows = context.Downtimes.AsNoTracking().Where(row => row.AssetId == asset.Id);
            var found = await rows.OrderByDescending(row => row.StartedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<DowntimeItem>(
                await ToItemsAsync(found, grants, active.UserId, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<DowntimeDetails> ReadAsync(
        ActiveSession active, Guid assetId, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return ExecuteAsync(active, async (scope, grants, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var downtime = await context.Downtimes.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == id && row.AssetId == asset.Id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            var corrections = await context.DowntimeCorrections.AsNoTracking().Where(row => row.DowntimeId == id)
                .OrderByDescending(row => row.CorrectedAt).ThenByDescending(row => row.Id).ToListAsync(token);
            var values = await ReadValuesAsync(
                [Known(downtime), .. corrections.Select(Known)], grants, active.UserId, token);
            var names = await ReadNamesAsync(
                [downtime.RecordedBy, downtime.EndedBy, .. corrections.Select(row => (Guid?)row.CorrectedBy)], token);
            var machines = await ReadMachinesAsync([downtime.Id], token);
            return new DowntimeDetails(
                Describe(downtime, values[0], names, corrections.Count > 0, machines),
                [
                    .. corrections.Select((row, index) => new DowntimeCorrectionItem(
                        values[index + 1], row.CorrectionReason, names.GetValueOrDefault(row.CorrectedBy),
                        row.CorrectedAt)),
                ]);
        }, cancellationToken);
    }

    internal async Task<List<DowntimeItem>> ToItemsAsync(
        List<Downtime> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var corrected = await context.DowntimeCorrections.Where(row => ids.Contains(row.DowntimeId))
            .Select(row => row.DowntimeId).Distinct().ToListAsync(cancellationToken);
        var values = await ReadValuesAsync([.. rows.Select(Known)], grants, userId, cancellationToken);
        var names = await ReadNamesAsync(
            [.. rows.Select(row => (Guid?)row.RecordedBy), .. rows.Select(row => row.EndedBy)], cancellationToken);
        var machines = await ReadMachinesAsync(ids, cancellationToken);
        return
        [
            .. rows.Select((row, index) => Describe(row, values[index], names, corrected.Contains(row.Id), machines)),
        ];
    }

    private Task<Dictionary<Guid, DowntimeMachine>> ReadMachinesAsync(
        List<Guid> ids, CancellationToken cancellationToken) => (
        from alarm in context.MachineAlarms
        join device in context.MachineDevices on alarm.DeviceId equals device.Id
        join code in context.MachineCodes on alarm.CodeId equals code.Id
        where alarm.OpenedDowntime && ids.Contains(alarm.DowntimeId!.Value)
        select new { alarm.DowntimeId, device.SourceSystem, device.Key, code.Code })
        .ToDictionaryAsync(
            row => row.DowntimeId!.Value, row => new DowntimeMachine(row.SourceSystem, row.Key, row.Code),
            cancellationToken);

    private Task<T> ExecuteAsync<T>(
        ActiveSession active,
        Func<AccessScope, IReadOnlyCollection<AccessGrant>, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(
            active,
            (grants, token) => AccessRules.ScopeOf(grants, Permission.ViewAssets) is { } scope
                ? read(scope, grants, token)
                : throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden"),
            cancellationToken);

    private static DowntimeItem Describe(
        Downtime row, DowntimeValues values, Dictionary<Guid, string> names, bool isCorrected,
        Dictionary<Guid, DowntimeMachine> machines)
    {
        var machine = machines.GetValueOrDefault(row.Id);
        return new DowntimeItem(
            row.Id, row.AssetId, values, machine is null ? names.GetValueOrDefault(row.RecordedBy) : null, row.RecordedAt,
            row.EndedBy is { } endedBy ? names.GetValueOrDefault(endedBy) : null, isCorrected, row.Version, machine);
    }

    private static KnownValues Known(Downtime row) => new(
        row.IsPlanned, row.StartedAt, row.EndedAt, row.FailureModeId, row.Reason, row.Effect, row.RootCause,
        row.WorkOrderId);

    private static KnownValues Known(DowntimeCorrection row) => new(
        row.IsPlanned, row.StartedAt, row.EndedAt, row.FailureModeId, row.Reason, row.Effect, row.RootCause,
        row.WorkOrderId);

    /// <summary>Gives the names to the identifiers. Work that the person may not see is left out.</summary>
    private async Task<List<DowntimeValues>> ReadValuesAsync(
        List<KnownValues> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var modeIds = rows.Select(row => row.FailureModeId).OfType<Guid>().Distinct().ToList();
        var modes = await context.FailureModes.AsNoTracking().Where(row => modeIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => new FailureModeReference(row.Id, row.Name), cancellationToken);
        var workIds = rows.Select(row => row.WorkOrderId).OfType<Guid>().Distinct().ToList();
        var known = await work.Visible(grants, userId).AsNoTracking().Where(row => workIds.Contains(row.Id))
            .ToDictionaryAsync(
                row => row.Id, row => new DowntimeWork(row.Id, row.Number, row.Title, row.Status), cancellationToken);
        return rows.ConvertAll(row => new DowntimeValues(
            row.IsPlanned, row.StartedAt, row.EndedAt,
            row.FailureModeId is { } mode ? modes[mode] : null, row.Reason, row.Effect, row.RootCause,
            row.WorkOrderId is { } workId ? known.GetValueOrDefault(workId) : null));
    }

    private Task<Dictionary<Guid, string>> ReadNamesAsync(
        IEnumerable<Guid?> people, CancellationToken cancellationToken)
    {
        var ids = people.OfType<Guid>().Distinct().ToList();
        return context.MemberProfiles.AsNoTracking().Where(row => ids.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
    }

    private sealed record KnownValues(
        bool IsPlanned, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, Guid? FailureModeId, string Reason,
        string? Effect, string? RootCause, Guid? WorkOrderId);
}
