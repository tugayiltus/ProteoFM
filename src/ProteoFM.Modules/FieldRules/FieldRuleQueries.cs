using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

internal static class FieldRuleQueries
{
    /// <summary>The version that new work of the type gets. The worker reads no other column of the versions.</summary>
    public static Task<Guid?> NewestFieldRulesAsync(
        this ProteoDbContext context, Guid workTypeId, CancellationToken cancellationToken) =>
        context.FieldRuleVersions.Where(row => row.WorkTypeId == workTypeId).OrderByDescending(row => row.Number)
            .Select(row => (Guid?)row.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>The files of the work that show a signature. They are no evidence of what was done.</summary>
    public static IQueryable<Guid?> SignaturesOf(this ProteoDbContext context, Guid workOrderId) =>
        context.FieldProofs.Where(row => row.WorkOrderId == workOrderId && row.FileId != null
            && row.Kind == FieldConditionKind.ReporterSignature).Select(row => row.FileId)
            .Concat(context.WorkPermits.Where(row => row.WorkOrderId == workOrderId && row.ApprovalFileId != null)
                .Select(row => row.ApprovalFileId))
            .Concat(context.WorkPermits.Where(row => row.WorkOrderId == workOrderId && row.HandBackFileId != null)
                .Select(row => row.HandBackFileId));
}
