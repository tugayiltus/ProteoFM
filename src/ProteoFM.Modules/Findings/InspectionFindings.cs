using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Findings;

/// <summary>Makes the findings of an inspection, in the transaction that takes the inspection.</summary>
public sealed class InspectionFindings(
    ProteoDbContext context, CorrectiveWork correctiveWork, EventRecorder events, TimeProvider clock)
{
    /// <summary>One finding for each failed item. The place and the asset are those that were inspected.</summary>
    internal async Task RecordAsync(
        Inspection inspection, InspectionForm form, Guid userId, CancellationToken cancellationToken)
    {
        var result = form.Result;
        foreach (var fieldId in result.FailedFieldIds)
        {
            var isCritical = result.CriticalFieldIds.Contains(fieldId);
            var finding = new Finding
            {
                Id = Guid.CreateVersion7(),
                TenantId = inspection.TenantId,
                FacilityId = inspection.FacilityId,
                InspectionId = inspection.Id,
                FieldId = fieldId,
                WorkOrderId = inspection.WorkOrderId,
                AssetId = inspection.AssetId,
                LocationId = inspection.LocationId,
                IsCriticalQuestion = isCritical,
                Title = form.Find(fieldId)!.Label,
                Severity = FindingRules.SeverityOf(isCritical),
                CreatedBy = userId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(finding);
            events.Audit("finding.created", Finding.Subject, finding.Id, userId);
            await correctiveWork.FollowRuleAsync(finding, cancellationToken);
        }
    }
}
