using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Controls;

/// <param name="IsWithinTolerance">Only those inside, or only those outside.</param>
public sealed record CalibrationFilter(Guid? FacilityId, Guid? AssetId, bool? IsWithinTolerance);

/// <summary>Shows the calibrations to people who may see the device.</summary>
public sealed class CalibrationReader(ProteoDbContext context, OrganizationAccess access, ControlAssets assets)
{
    /// <summary>The latest first.</summary>
    public Task<Page<CalibrationItem>> ListAsync(
        ActiveSession active, CalibrationFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var rows = Within(scope, filter.FacilityId, filter.AssetId).Where(row =>
                filter.IsWithinTolerance == null || row.IsWithinTolerance == filter.IsWithinTolerance);
            var found = await rows.OrderByDescending(row => row.MeasuredAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<CalibrationItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<CalibrationItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ViewAssets,
            async (scope, token) => await DescribeAsync(
                await Within(scope).SingleOrDefaultAsync(row => row.Id == id, token) ?? throw ControlRefusals.NotFound(),
                token),
            cancellationToken);

    internal async Task<CalibrationItem> DescribeAsync(Calibration calibration, CancellationToken cancellationToken) =>
        (await DescribeAsync([calibration], cancellationToken))[0];

    private IQueryable<Calibration> Within(AccessScope scope, Guid? facilityId = null, Guid? assetId = null)
    {
        var places = assets.Within(scope, facilityId, assetId);
        return context.Calibrations.AsNoTracking().Where(row => places.Any(asset => asset.Id == row.AssetId));
    }

    private async Task<IReadOnlyList<CalibrationItem>> DescribeAsync(
        List<Calibration> calibrations, CancellationToken cancellationToken)
    {
        var places = await assets.ReadAsync([.. calibrations.Select(row => row.AssetId).Distinct()], cancellationToken);
        var users = await assets.ReadUsersAsync(
            [.. calibrations.Select(row => row.CreatedBy).Distinct()], cancellationToken);
        return calibrations.ConvertAll(row =>
        {
            var (reference, facilityId, _) = places[row.AssetId];
            return new CalibrationItem(
                row.Id, reference, facilityId, row.Name, row.ReferenceValue, row.Tolerance, row.MeasuredValue, row.Unit,
                row.IsWithinTolerance, row.MeasuredAt, row.Note, row.FindingId, users.GetValueOrDefault(row.CreatedBy),
                row.CreatedAt);
        });
    }
}
