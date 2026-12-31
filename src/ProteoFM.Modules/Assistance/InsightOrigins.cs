using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.Translations;

namespace ProteoFM.Modules.Assistance;

/// <summary>What decides whether data is sensitive.</summary>
/// <param name="WorkIds">All work that the numbers can come from.</param>
/// <param name="ProcedureIds">The procedures of the inspections among them.</param>
/// <param name="IsKnown">False when the work behind the numbers cannot be found. Then they count as sensitive.</param>
internal sealed record InsightOrigin(Guid[] WorkIds, Guid[] ProcedureIds, bool IsKnown = true)
{
    public static readonly InsightOrigin Unknown = new([], [], IsKnown: false);
}

/// <summary>Tells whether the data of a run is sensitive, before it is sent and again after the answer (ADR-0085).</summary>
public sealed class InsightOrigins(ProteoDbContext context, TranslationSources sensitivity)
{
    /// <summary>
    /// Tells whether nothing sensitive is in it. A work that is gone cannot be judged any more, so it counts as sensitive.
    /// </summary>
    internal async Task<bool> IsOpenAsync(InsightOrigin origin, CancellationToken cancellationToken)
    {
        var works = context.WorkOrders.Where(work => origin.WorkIds.Contains(work.Id));
        if (!origin.IsKnown || await works.CountAsync(cancellationToken) != origin.WorkIds.Length
            || await sensitivity.IsAnySensitiveAsync(works, cancellationToken))
        {
            return false;
        }

        foreach (var procedureId in origin.ProcedureIds)
        {
            if (await sensitivity.IsProcedureSensitiveAsync(procedureId, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Finds the work behind the rows of a report. It rather finds too much: all work of a machine, not only the work of the
    /// chosen days. A subject that is not named here counts as sensitive, also one that is added later.
    /// </summary>
    internal async Task<InsightOrigin> FindAsync(ReportSubject subject, Guid[] ids, CancellationToken cancellationToken)
    {
        var inspections = context.Inspections.Where(row => false);
        var versions = context.PublishedProcedures.Where(version => false).Select(version => version.Id);
        IQueryable<Guid?> works;
        switch (subject)
        {
            case ReportSubject.WorkOrder:
                return Whole([.. ids], []);

            // A date on a paper of a machine. It has no work, no category and no procedure.
            case ReportSubject.Certificate:
                return new([], []);

            case ReportSubject.Inspection:
                inspections = context.Inspections.Where(row => ids.Contains(row.Id));
                works = inspections.Select(row => row.WorkOrderId);
                break;

            case ReportSubject.InspectionRound:
                var checkpoints = context.InspectionRoundCheckpoints.Where(row => ids.Contains(row.RoundId));
                versions = checkpoints.Select(row => row.ProcedureVersionId);
                inspections = context.Inspections.Where(
                    row => checkpoints.Any(checkpoint => checkpoint.Id == row.RoundCheckpointId));
                works = inspections.Select(row => row.WorkOrderId);
                break;

            case ReportSubject.Finding:
                // A repeated finding stands in the report only as the newest of its group, so the others are looked at too.
                var listed = context.Findings.Where(row => ids.Contains(row.Id));
                var findings = context.Findings.Where(row => ids.Contains(row.Id)
                    || (row.AssetId != null && row.FieldId != null && listed.Any(
                        one => one.AssetId == row.AssetId && one.FieldId == row.FieldId && one.FacilityId == row.FacilityId)));
                inspections = context.Inspections.Where(row => findings.Any(finding => finding.InspectionId == row.Id));
                works = findings.Select(row => row.WorkOrderId).Concat(findings.Select(row => row.CorrectiveWorkOrderId))
                    .Concat(findings.Select(row => row.OriginWorkOrderId))
                    .Concat(inspections.Select(row => row.WorkOrderId));
                break;

            case ReportSubject.Asset:
                works = context.Downtimes.Where(row => ids.Contains(row.AssetId)).Select(row => row.WorkOrderId)
                    .Concat(context.CostEntries.Where(row => ids.Contains(row.AssetId!.Value)).Select(row => row.WorkOrderId))
                    .Concat(context.WorkOrders.Where(row => ids.Contains(row.AssetId!.Value)).Select(row => (Guid?)row.Id));
                break;

            case ReportSubject.Meter:
                works = context.MeterReadings.Where(row => ids.Contains(row.MeterId)).Select(row => row.WorkOrderId);
                break;

            case ReportSubject.Vendor:
                works = context.VendorJobs.Where(row => ids.Contains(row.VendorId)).Select(row => (Guid?)row.WorkOrderId);
                break;

            // A period that is still to come has no work yet, but the plan already names its category.
            case ReportSubject.MaintenancePlan:
                if (await sensitivity.IsAnySensitiveAsync(
                    context.MaintenancePlanRevisions.Where(row => ids.Contains(row.PlanId)), cancellationToken))
                {
                    return InsightOrigin.Unknown;
                }

                works = context.MaintenanceOccurrences.Where(row => ids.Contains(row.PlanId)).Select(row => row.WorkOrderId);
                break;

            // The hours of a person, the stock of a part, an order and a budget sum up work that their rows do not name.
            case ReportSubject.Person:
            case ReportSubject.ControlPlan:
            case ReportSubject.Part:
            case ReportSubject.PurchaseOrder:
            case ReportSubject.Budget:
            default:
                return InsightOrigin.Unknown;
        }

        var workIds = await works.Where(id => id != null).Select(id => id!.Value).Distinct()
            .Take(InsightSources.MostSources + 1).ToListAsync(cancellationToken);
        var procedureIds = await context.PublishedProcedures
            .Where(version => versions.Contains(version.Id)
                || inspections.Any(row => row.ProcedureVersionId == version.Id))
            .Select(version => version.ProcedureId).Distinct().ToListAsync(cancellationToken);
        return Whole(workIds, procedureIds);
    }

    /// <summary>With more work than this nothing is looked at, so nothing is known.</summary>
    private static InsightOrigin Whole(List<Guid> workIds, List<Guid> procedureIds) =>
        workIds.Count > InsightSources.MostSources ? InsightOrigin.Unknown : new([.. workIds], [.. procedureIds]);
}
