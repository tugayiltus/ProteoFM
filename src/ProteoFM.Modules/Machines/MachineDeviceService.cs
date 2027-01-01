using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Machines;

/// <summary>Says which asset a machine of an outside system is. Whoever plans work at the site of the asset may do it.</summary>
public sealed class MachineDeviceService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, IdempotencyGuard idempotency,
    EventRecorder events, MaintenanceNames names, TimeProvider clock)
{
    private const string Taken = "machine_device.exists";

    public Task<Page<MachineDeviceItem>> ListAsync(
        ActiveSession active, Guid? assetId, Guid? facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var seen = assets.Within(scope);
            var rows = context.MachineDevices.AsNoTracking().Where(row => seen.Any(asset => asset.Id == row.AssetId
                && (assetId == null || asset.Id == assetId) && (facilityId == null || asset.FacilityId == facilityId)));
            var found = await rows.OrderByDescending(row => row.IsActive).ThenBy(row => row.SourceSystem)
                .ThenBy(row => row.Key).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<MachineDeviceItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<MachineDeviceItem> CreateAsync(
        ActiveSession active, NewMachineDevice request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        request.Check();
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            var asset = await assets.Within(scope).Where(row => row.Id == request.AssetId && row.IsActive)
                .Select(row => new { row.Id, IsSample = row.SampleSetId != null }).SingleOrDefaultAsync(token)
                ?? throw WorkOrderRefusals.WrongTarget("assetId");
            if (asset.IsSample)
            {
                throw WorkOrderRefusals.SampleNotAllowed();
            }

            var device = new MachineDevice
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                SourceSystem = request.SourceSystem.Trim(),
                Key = request.Key.Trim(),
                AssetId = asset.Id,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(device);
            events.Audit("machine_device.created", MachineDevice.Subject, device.Id, active.UserId, new { assetId = asset.Id });
            return device;
        }, cancellationToken);
    }

    public Task<MachineDeviceItem> ChangeAsync(
        ActiveSession active, Guid id, MachineDeviceChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            var seen = assets.Within(scope);
            // What is seen is only read. Without AsTracking this row would be too, and its change would not be saved.
            var device = await context.MachineDevices
                .Where(row => row.Id == id && seen.Any(asset => asset.Id == row.AssetId))
                .AsTracking().SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (device.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            device.IsActive = change.IsActive;
            device.Version++;
            events.Audit(
                "machine_device.changed", MachineDevice.Subject, id, active.UserId, new { isActive = change.IsActive });
            return device;
        }, cancellationToken);
    }

    private Task<MachineDeviceItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection,
        Func<AccessScope, CancellationToken, Task<MachineDevice>> write, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageWorkOrders, token);
            var device = await write(scope, token);
            idempotency.Complete(key, $"{collection}/{device.Id}");
            await context.SaveOrRejectAsync(Taken, token);
            return (await DescribeAsync([device], token))[0];
        }, cancellationToken);

    private async Task<List<MachineDeviceItem>> DescribeAsync(
        List<MachineDevice> rows, CancellationToken cancellationToken)
    {
        var known = await names.ReadAssetsAsync([.. rows.Select(row => row.AssetId).Distinct()], cancellationToken);
        return rows.ConvertAll(row => new MachineDeviceItem(
            row.Id, row.SourceSystem, row.Key, known[row.AssetId].Reference, known[row.AssetId].FacilityId, row.IsActive,
            row.CreatedAt, row.Version));
    }
}
