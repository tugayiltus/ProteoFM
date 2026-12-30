using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Parts;

/// <summary>Whether the parts of the work are there, and what else its template brought.</summary>
/// <param name="IsEnough">
/// Whether nothing is missing. It counts what the work holds and what is free at the site. Null when the person may not see
/// its stock.
/// </param>
/// <param name="RequiresParts">Whether the work cannot start while something is missing.</param>
/// <param name="ExpectedCost">What somebody expected, never a cost. Null as well when the person may not see costs.</param>
/// <param name="ProcedureId">The procedure that has the document.</param>
/// <param name="Document">
/// Null as well after the work got another procedure, because its people cannot open the file then.
/// </param>
/// <param name="Vendor">Null as well when the person may not see the vendor.</param>
/// <param name="CanRequestPurchase">
/// Whether the person may ask for the missing quantity to be bought. Nothing is asked for without the person, and nothing
/// while a request still waits for its approval.
/// </param>
/// <param name="FollowUp">
/// What the work follows from. Null for work that no finding made, and when the person may not see that finding.
/// </param>
public sealed record WorkMaterialItem(
    bool? IsEnough, bool RequiresParts, IReadOnlyList<WorkMaterialPart> Parts, decimal? ExpectedCost, string? Currency,
    Guid? ProcedureId, NamedReference? Document, NamedReference? Vendor, bool CanRequestPurchase,
    WorkFollowUp? FollowUp);

/// <summary>What the inspection before this work said about it.</summary>
/// <param name="Reason">The item that failed, or what was found.</param>
/// <param name="Serial">The piece that the work is about.</param>
/// <param name="NeedsService">Whether a company from outside is needed. Somebody has to ask for it.</param>
/// <param name="Origin">The work before this one, by its number. Null as well when the person may not see it.</param>
public sealed record WorkFollowUp(string Reason, string? Serial, bool NeedsService, NamedReference? Origin);

/// <param name="Spare">What the person takes along as well.</param>
/// <param name="NotReserved">What of the need and the spare parts the work neither holds nor used.</param>
/// <param name="Available">What is free at the site. Null when the person may not see its stock.</param>
/// <param name="Missing">What the free stock does not cover either. Null when the person may not see it.</param>
public sealed record WorkMaterialPart(
    Guid PartId, string Sku, string Name, PartUnit Unit, decimal Needed, decimal Spare, bool NeedsSerial,
    decimal Reserved, decimal Used, decimal NotReserved, decimal? Available, decimal? Missing);

/// <summary>Reads what work needs to begin. It holds nothing and orders nothing.</summary>
public sealed class WorkMaterialService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders, FindingReader findings)
{
    public Task<WorkMaterialItem> ReadAsync(ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await workOrders.FindAsync(grants, active.UserId, workOrderId, token);
            var supplies = (await context.FindSuppliesAsync(work, token)).ToDictionary(row => row.PartId);
            var ids = supplies.Keys.ToList();
            var parts = await context.Parts.Where(row => ids.Contains(row.Id)).OrderBy(row => row.Sku)
                .Select(row => new { row.Id, row.Sku, row.Name, row.Unit }).ToListAsync(token);
            var seesStock = AccessRules.IsAllowed(grants, Permission.ViewStock, work.FacilityId);
            var seesCosts = AccessRules.IsAllowed(grants, Permission.ViewStockCosts, work.FacilityId);
            var vendors = AccessRules.ScopeOf(grants, Permission.ViewVendors) is { } scope && scope.Includes(work.FacilityId)
                ? context.VendorsIn(scope)
                : context.Vendors.Where(_ => false);
            var materials = await context.WorkMaterials.Where(row => row.WorkOrderId == workOrderId)
                .Select(row => new
                {
                    row.RequiresParts,
                    row.ExpectedCost,
                    row.Currency,
                    ProcedureId = context.PublishedProcedures
                        .Where(version => version.Id == row.ProcedureVersionId && version.Id == work.ProcedureVersionId)
                        .Select(version => (Guid?)version.ProcedureId).FirstOrDefault(),
                    Document = context.Files
                        .Where(file => file.Id == row.DocumentId && row.ProcedureVersionId == work.ProcedureVersionId)
                        .Select(file => new NamedReference(file.Id, file.Name)).FirstOrDefault(),
                    Vendor = vendors.Where(vendor => vendor.Id == row.VendorId)
                        .Select(vendor => new NamedReference(vendor.Id, vendor.Name)).FirstOrDefault(),
                }).SingleOrDefaultAsync(token);
            var finding = await findings.Visible(grants, active.UserId)
                .Where(row => row.CorrectiveWorkOrderId == workOrderId)
                .Select(row => new { row.Title, row.SerialNumber, row.NeedsService, row.WorkOrderId })
                .SingleOrDefaultAsync(token);
            var origin = finding?.WorkOrderId is { } originId
                ? await workOrders.Visible(grants, active.UserId).SingleOrDefaultAsync(row => row.Id == originId, token)
                : null;
            return new WorkMaterialItem(
                seesStock ? supplies.Values.All(row => row.Missing == 0) : null, materials?.RequiresParts ?? false,
                [.. parts.Select(part =>
                {
                    var supply = supplies[part.Id];
                    return new WorkMaterialPart(
                        part.Id, part.Sku, part.Name, part.Unit, supply.Needed, supply.Spare, supply.NeedsSerial,
                        supply.Held, supply.Used, supply.NotReserved, seesStock ? supply.Free : null,
                        seesStock ? supply.Missing : null);
                })],
                seesCosts ? materials?.ExpectedCost : null, seesCosts ? materials?.Currency : null,
                materials?.ProcedureId, materials?.Document, materials?.Vendor,
                AccessRules.IsAllowed(grants, Permission.RequestPurchases, work.FacilityId)
                    && WorkOrderRules.Allows(work.Status, WorkOrderAction.AddFile),
                finding is null
                    ? null
                    : new WorkFollowUp(
                        finding.Title, finding.SerialNumber, finding.NeedsService,
                        origin is null ? null : new NamedReference(origin.Id, origin.Number)));
        }, cancellationToken);
    }
}

/// <summary>One need of work beside what covers it.</summary>
/// <param name="Free">On hand less reserved at the site. Two works that hold nothing yet both count it.</param>
internal sealed record PartSupply(
    Guid PartId, decimal Needed, decimal Spare, bool NeedsSerial, decimal Held, decimal Used, decimal Free)
{
    public decimal NotReserved => Math.Max(0, Wanted(Needed, Spare) - Held - Used);

    public decimal Missing => Math.Max(0, NotReserved - Free);

    /// <summary>A part that the work does not need after all needs no spare one either.</summary>
    public static decimal Wanted(decimal needed, decimal spare) => needed == 0 ? 0 : needed + spare;
}

internal static class PartSupplies
{
    public static async Task<List<PartSupply>> FindSuppliesAsync(
        this ProteoDbContext context, WorkOrder work, CancellationToken cancellationToken) =>
        await context.PartNeeds.Where(need => need.WorkOrderId == work.Id)
            .Select(need => new PartSupply(
                need.PartId, need.Quantity, need.SpareQuantity, need.NeedsSerial,
                context.StockReservations
                    .Where(line => line.WorkOrderId == work.Id && line.PartId == need.PartId && line.ClosedAt == null)
                    .Sum(line => line.Remaining),
                -context.StockMovements.Where(line => line.WorkOrderId == work.Id && line.PartId == need.PartId)
                    .Sum(line => line.Quantity),
                context.StockBalances
                    .Where(line => line.PartId == need.PartId && line.FacilityId == work.FacilityId)
                    .Sum(line => line.OnHand - line.Reserved)))
            .ToListAsync(cancellationToken);

    /// <summary>Refuses to start work whose template asks for its parts first, while one of them is missing.</summary>
    public static async Task RequirePartsAsync(
        this ProteoDbContext context, WorkOrder work, CancellationToken cancellationToken)
    {
        if (await context.WorkMaterials.AnyAsync(row => row.WorkOrderId == work.Id && row.RequiresParts, cancellationToken)
            && (await context.FindSuppliesAsync(work, cancellationToken)).Exists(row => row.Missing > 0))
        {
            throw new RejectedException(RejectionKind.Conflict, "work_order.parts_missing");
        }
    }
}
