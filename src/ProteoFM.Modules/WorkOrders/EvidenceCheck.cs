using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What the category of the work asks for before the work is delivered.</summary>
public sealed record EvidenceRule(bool RequiresPhoto, bool RequiresClosureCode, int? LeastMinutes);

/// <summary>Decides whether work can be delivered with what is there.</summary>
public sealed class EvidenceCheck(ProteoDbContext context)
{
    /// <summary>The first requirement that is missing refuses the delivery. The timer has to be stopped before.</summary>
    internal async Task RequireAsync(
        WorkOrder work, Guid userId, Guid? closureCodeId, CancellationToken cancellationToken)
    {
        if (closureCodeId is { } id
            && !await context.ClosureCodes.AnyAsync(row => row.Id == id && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("closureCodeId");
        }

        // A form that nobody began asks for nothing. One that was begun is handed in or cancelled first.
        if (await context.Inspections.AnyAsync(
            row => row.WorkOrderId == work.Id && row.Status == InspectionStatus.Open, cancellationToken))
        {
            throw Missing("work_order.inspection_open");
        }

        if (await context.WorkOrderDependencies.AnyAsync(
            link => link.MainWorkOrderId == work.Id && link.IsRequired && context.WorkOrders.Any(
                other => other.Id == link.WorkOrderId && other.Status != WorkOrderStatus.Closed
                    && other.Status != WorkOrderStatus.Cancelled && other.Status != WorkOrderStatus.Rejected),
            cancellationToken))
        {
            throw Missing("work_order.dependent_open");
        }

        var category = await context.RequestCategories.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == work.CategoryId, cancellationToken);
        if (category is null)
        {
            return;
        }

        if (category.RequiresPhoto && !await HasPhotoAsync(work, userId, cancellationToken))
        {
            throw Missing("work_order.photo_required");
        }

        if (category.RequiresClosureCode && closureCodeId is null)
        {
            throw Missing("work_order.closure_code_required");
        }

        if (category.LeastMinutes is { } least)
        {
            // Read as records and not as a sum, because the timer that was just stopped is not in the database yet.
            var entries = await context.TimeEntries.Where(entry => entry.WorkOrderId == work.Id)
                .ToListAsync(cancellationToken);
            if (entries.Sum(entry => entry.Minutes ?? 0) < least)
            {
                throw Missing("work_order.time_required");
            }
        }
    }

    private Task<bool> HasPhotoAsync(WorkOrder work, Guid userId, CancellationToken cancellationToken)
    {
        var signatures = context.SignaturesOf(work.Id);
        return context.Files.AnyAsync(
            file => file.WorkOrderId == work.Id && file.Purpose == FilePurpose.Work && file.CreatedBy == userId
                && file.CreatedAt >= work.RoundStartedAt && FileKinds.Images.Contains(file.ContentType)
                && !signatures.Contains(file.Id)
                && file.ScanState != FileScanState.Refused && file.ScanState != FileScanState.Uncheckable,
            cancellationToken);
    }

    private static RejectedException Missing(string code) => new(RejectionKind.Mismatch, code);
}
