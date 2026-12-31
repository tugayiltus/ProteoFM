using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Machines;

/// <summary>Shows the messages and the alarms of machines to people who see the asset where it stands now.</summary>
public sealed class MachineEventReader(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, WorkOrderReader works, MaintenanceNames names)
{
    /// <summary>The messages, the latest first by the clock of the machine.</summary>
    public Task<Page<MachineEventItem>> ListAsync(
        ActiveSession active, MachineEventFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var devices = Devices(scope, filter.FacilityId, filter.AssetId);
            var rows = context.MachineEvents.AsNoTracking().Where(row => devices.Any(device => device.Id == row.DeviceId)
                && (filter.NeedsReview == null
                    || (row.Review != null && row.ReviewedAt == null) == filter.NeedsReview));
            var found = await rows.OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<MachineEventItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The machines whose asset stands in a site of the person now.</summary>
    internal IQueryable<MachineDevice> Devices(AccessScope scope, Guid? facilityId = null, Guid? assetId = null)
    {
        var seen = assets.Within(scope);
        return context.MachineDevices.Where(row => seen.Any(asset => asset.Id == row.AssetId
            && (facilityId == null || asset.FacilityId == facilityId) && (assetId == null || asset.Id == assetId)));
    }

    internal async Task<List<MachineEventItem>> DescribeAsync(
        List<MachineEvent> rows, CancellationToken cancellationToken)
    {
        var codes = await ReadCodesAsync(rows.Select(row => row.CodeId), cancellationToken);
        var devices = await ReadDevicesAsync(rows.Select(row => row.DeviceId), cancellationToken);
        var known = await names.ReadAssetsAsync(
            [.. devices.Values.Select(row => row.AssetId).Distinct()], cancellationToken);
        var users = await names.ReadUsersAsync(rows.Select(row => row.ReviewedBy), cancellationToken);
        return rows.ConvertAll(row =>
        {
            var (device, code) = (devices[row.DeviceId], codes[row.CodeId]);
            return new MachineEventItem(
                row.Id, row.MessageId, row.SourceSystem, device.Key, known[device.AssetId].Reference,
                known[device.AssetId].FacilityId, code.Code, code.Meaning, row.Kind, row.State, row.OccurredAt,
                row.ReceivedAt, row.AlarmId, row.Review,
                row.ReviewedBy is { } reviewedBy ? users.GetValueOrDefault(reviewedBy) : null, row.ReviewedAt,
                row.ReviewNote, row.Version);
        });
    }

    /// <summary>Work that the person may not see is left out.</summary>
    internal async Task<List<MachineAlarmItem>> DescribeAsync(
        List<MachineAlarm> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var codes = await ReadCodesAsync(rows.Select(row => row.CodeId), cancellationToken);
        var devices = await ReadDevicesAsync(rows.Select(row => row.DeviceId), cancellationToken);
        var workIds = rows.Select(row => row.WorkOrderId).OfType<Guid>().Distinct().ToList();
        var seen = await works.VisibleOrNone(grants, userId).AsNoTracking().Where(row => workIds.Contains(row.Id))
            .ToDictionaryAsync(
                row => row.Id, row => new DowntimeWork(row.Id, row.Number, row.Title, row.Status), cancellationToken);
        return rows.ConvertAll(row => new MachineAlarmItem(
            row.Id, devices[row.DeviceId].SourceSystem, devices[row.DeviceId].Key, codes[row.CodeId].Code,
            codes[row.CodeId].Meaning, row.Kind, row.OpenedAt, row.EndedAt, row.DowntimeId,
            row.WorkOrderId is { } workId ? seen.GetValueOrDefault(workId) : null, row.Version));
    }

    private Task<Dictionary<Guid, MachineCode>> ReadCodesAsync(
        IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return context.MachineCodes.AsNoTracking().Where(row => wanted.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
    }

    private Task<Dictionary<Guid, MachineDevice>> ReadDevicesAsync(
        IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return context.MachineDevices.AsNoTracking().Where(row => wanted.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
    }
}
