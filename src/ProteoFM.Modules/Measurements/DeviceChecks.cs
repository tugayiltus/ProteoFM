using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;

namespace ProteoFM.Modules.Measurements;

/// <summary>
/// One reason why the values of a measuring device are not trusted. Every registered check is asked, so the calibrations
/// only add another one (ADR-0057).
/// </summary>
public interface IDeviceCheck
{
    /// <param name="deviceId">The asset with which somebody measured.</param>
    /// <param name="observedAt">When it was used.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>Null when nothing speaks against the reading.</returns>
    Task<ReviewReason?> FindReasonAsync(Guid deviceId, DateTimeOffset observedAt, CancellationToken cancellationToken);
}

/// <summary>A device that is out of use, down or faulty now. Nobody keeps since when, so an older reading waits too.</summary>
public sealed class DeviceInUseCheck(ProteoDbContext context) : IDeviceCheck
{
    public async Task<ReviewReason?> FindReasonAsync(
        Guid deviceId, DateTimeOffset observedAt, CancellationToken cancellationToken) =>
        await context.Assets.AnyAsync(
            row => row.Id == deviceId && row.IsActive && row.OperatingStatus != OperatingStatus.Down
                && row.OperatingStatus != OperatingStatus.Faulty,
            cancellationToken) ? null : ReviewReason.DeviceOutOfUse;
}
