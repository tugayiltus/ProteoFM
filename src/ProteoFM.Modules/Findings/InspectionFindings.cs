using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Quality;

namespace ProteoFM.Modules.Findings;

/// <summary>Makes the findings of an inspection, in the transaction that takes the inspection.</summary>
public sealed class InspectionFindings(
    ProteoDbContext context, CorrectiveWork correctiveWork, CleaningFollowUps followUps, HoldOpening holds,
    EventRecorder events, TimeProvider clock)
{
    /// <summary>
    /// One finding for each failed item. The place and the asset are those that were inspected. In a round of cleaning, one
    /// work follows from all of them, whatever the rule of the organization says (ADR-0053). Elsewhere, the template of the
    /// work says first what follows, and the rule only when the template says nothing (ADR-0072).
    /// </summary>
    internal async Task RecordAsync(
        Inspection inspection, InspectionForm form, IReadOnlyList<FollowUpNeed> needs, Guid userId,
        CancellationToken cancellationToken)
    {
        var result = form.Result;
        var workId = inspection.WorkOrderId ?? await context.LastControls
            .Where(control => control.Id == inspection.LastControlId).Select(control => (Guid?)control.WorkOrderId)
            .SingleOrDefaultAsync(cancellationToken);
        var cleaningProgramId = await context.CleaningProgramOfAsync(inspection.Id, cancellationToken);
        var needed = await context.CheckNeedsAsync(
            inspection, workId, result.FailedFieldIds, needs, userId, cancellationToken);
        var made = new List<Finding>();
        foreach (var fieldId in result.FailedFieldIds)
        {
            var isCritical = result.CriticalFieldIds.Contains(fieldId);
            var need = needed.GetValueOrDefault(fieldId);
            var finding = new Finding
            {
                Id = Guid.CreateVersion7(),
                TenantId = inspection.TenantId,
                FacilityId = inspection.FacilityId,
                InspectionId = inspection.Id,
                FieldId = fieldId,
                WorkOrderId = workId,
                AssetId = inspection.AssetId,
                LocationId = inspection.LocationId,
                IsCriticalQuestion = isCritical,
                Title = form.Find(fieldId)!.Label,
                SerialNumber = need?.Serial,
                NeedsService = need?.NeedsService ?? false,
                Severity = FindingRules.SeverityOf(isCritical),
                CreatedBy = userId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(finding);
            events.Audit("finding.created", Finding.Subject, finding.Id, userId);
            made.Add(finding);
            if (cleaningProgramId is null)
            {
                await correctiveWork.FollowAsync(finding, userId, cancellationToken);
            }
        }

        if (cleaningProgramId is { } programId)
        {
            await followUps.ReportAsync(programId, made, userId, inspection.HandedInAt!.Value, cancellationToken);
        }

        await holds.OpenAsync(inspection, form, made, userId, cancellationToken);
    }
}
