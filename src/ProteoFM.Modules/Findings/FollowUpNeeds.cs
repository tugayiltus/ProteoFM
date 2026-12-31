using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Findings;

/// <summary>Checks what a person says about the work that follows the failed items.</summary>
internal static class FollowUpNeeds
{
    private const string Field = "followUps";

    /// <param name="context">The database.</param>
    /// <param name="inspection">With the asset that was inspected.</param>
    /// <param name="workId">The work during which it was inspected.</param>
    /// <param name="failed">The items that failed.</param>
    /// <param name="needs">What the person sent.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The needs by the item, with each number in the form that comparisons use.</returns>
    public static async Task<Dictionary<Guid, FollowUpNeed>> CheckNeedsAsync(
        this ProteoDbContext context, Inspection inspection, Guid? workId, IReadOnlyCollection<Guid> failed,
        IReadOnlyList<FollowUpNeed> needs, Guid userId, CancellationToken cancellationToken)
    {
        var checkedNeeds = new Dictionary<Guid, FollowUpNeed>();
        foreach (var need in needs)
        {
            var serial = string.IsNullOrWhiteSpace(need?.Serial) ? null : PartService.Normalize(need.Serial);
            if (need is null || !failed.Contains(need.FieldId) || (serial is null && !need.NeedsService)
                || serial?.Length > Lengths.Name || !FieldChecks.CanBeStored(serial)
                || !checkedNeeds.TryAdd(need.FieldId, need with { Serial = serial }))
            {
                throw FieldChecks.NotSupported(Field);
            }

            if (serial is not null
                && !await context.HasPieceAsync(inspection.AssetId, workId, serial, userId, cancellationToken))
            {
                throw InspectionRefusals.WrongSerial();
            }
        }

        return checkedNeeds;
    }

    /// <summary>
    /// Whether the number is that of the asset, or of a piece that this work or other work about the asset took out of a store
    /// and did not bring back. A piece of work that is hidden from the person counts as unknown.
    /// </summary>
    private static async Task<bool> HasPieceAsync(
        this ProteoDbContext context, Guid? assetId, Guid? workId, string serial, Guid userId,
        CancellationToken cancellationToken)
    {
        var ofAsset = await context.Assets.Where(asset => asset.Id == assetId).Select(asset => asset.SerialNumber)
            .SingleOrDefaultAsync(cancellationToken);
        if (ofAsset is not null && PartService.Normalize(ofAsset) == serial)
        {
            return true;
        }

        var known = context.WorkOrders.Within(context, userId);
        var works = context.WorkOrders.Where(work => work.Id == workId
            || (assetId != null && work.AssetId == assetId && known.Any(seen => seen.Id == work.Id)));
        return await context.SerialUses.AnyAsync(
            use => use.Serial == serial && use.ReturnId == null && context.StockMovements.Any(
                issue => issue.Id == use.IssueId && works.Any(work => work.Id == issue.WorkOrderId)),
            cancellationToken);
    }
}
