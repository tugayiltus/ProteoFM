using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Importing;

namespace ProteoFM.Modules.Organizations;

public enum TourStep
{
    Locations,
    People,
    Import,
    Labels,
}

/// <param name="IsDone">Follows from the records of the organization. Nobody can tick a step off.</param>
public sealed record TourStepItem(TourStep Step, bool IsDone);

/// <param name="IsOpen">Whether the start page shows the tour. The steps are there in both cases.</param>
public sealed record SetupTour(bool IsOpen, IReadOnlyList<TourStepItem> Steps);

public sealed record SetupTourChange(bool IsOpen);

/// <summary>The next steps after an organization was opened. All its administrators share the tour.</summary>
public sealed class SetupTourService(ProteoDbContext context, OrganizationAccess access)
{
    public Task<SetupTour> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageOrgSettings, token => DescribeAsync(active, token), cancellationToken);

    /// <summary>Closes the tour or opens it again. The version stays, so an open settings form can still be saved.</summary>
    public Task<SetupTour> ChangeAsync(
        ActiveSession active, SetupTourChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await context.Tenants.Where(row => row.Id == active.TenantId)
                .ExecuteUpdateAsync(row => row.SetProperty(item => item.IsTourOpen, change.IsOpen), token);
            return await DescribeAsync(active, token);
        }, cancellationToken);
    }

    private async Task<SetupTour> DescribeAsync(ActiveSession active, CancellationToken cancellationToken) => new(
        await context.Tenants.Where(row => row.Id == active.TenantId).Select(row => row.IsTourOpen)
            .SingleAsync(cancellationToken),
        [
            new(TourStep.Locations, await context.Locations.AnyAsync(
                row => row.IsActive && row.SampleSetId == null, cancellationToken)),
            new(TourStep.People, await context.Memberships.CountAsync(
                row => row.IsActive && row.VendorId == null, cancellationToken) > 1),
            new(TourStep.Import, await context.ImportBatches.AnyAsync(
                row => row.Status == ImportStatus.Applied, cancellationToken)),
            new(TourStep.Labels, await context.AssetLabels.AnyAsync(cancellationToken)
                || await context.LocationLabels.AnyAsync(cancellationToken)),
        ]);
}
