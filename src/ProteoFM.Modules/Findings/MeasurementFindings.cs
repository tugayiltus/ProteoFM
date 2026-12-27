using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Findings;

/// <summary>Makes the finding of a measurement outside its limits, in the transaction that records the measurement.</summary>
public sealed class MeasurementFindings(ProteoDbContext context, CorrectiveWork correctiveWork, EventRecorder events)
{
    /// <summary>
    /// The place and the asset are those of the work. The title comes from the rule and the numbers, never from the person
    /// who measured. The caller holds the work and makes sure that this happens once for each condition.
    /// </summary>
    internal async Task<Finding> RecordAsync(
        WorkOrder work, FieldCondition condition, FieldProof proof, CancellationToken cancellationToken)
    {
        var finding = new Finding
        {
            Id = Guid.CreateVersion7(),
            TenantId = work.TenantId,
            FacilityId = work.FacilityId,
            WorkOrderId = work.Id,
            AssetId = work.AssetId,
            LocationId = work.LocationId,
            Title = string.IsNullOrWhiteSpace(condition.Subject)
                ? MeasuredUnits.Write(proof.Value!.Value, proof.Unit!.Value)
                : condition.Subject.Trim(),
            Severity = FindingSeverity.Medium,
            CreatedBy = proof.RecordedBy,
            CreatedAt = proof.RecordedAt,
        };
        context.Add(finding);
        events.Audit("finding.created", Finding.Subject, finding.Id, proof.RecordedBy);
        await correctiveWork.FollowRuleAsync(finding, cancellationToken);
        return finding;
    }

    /// <summary>A later value inside the limits closes nothing. The finding only shows that it was measured.</summary>
    internal void NoteInside(Guid findingId, Guid userId) =>
        events.Audit("finding.measured_inside", Finding.Subject, findingId, userId);
}
