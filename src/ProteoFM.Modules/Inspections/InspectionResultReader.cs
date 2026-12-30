using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>
/// Brings the result of an inspection together. Whoever sees the inspection reads it, with those findings and the work that
/// they see anyway.
/// </summary>
public sealed class InspectionResultReader(
    ProteoDbContext context, OrganizationAccess access, InspectionReader inspections, InspectionForms forms,
    FindingReader findings, WorkOrderReader workOrders)
{
    public Task<InspectionResultPage> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await inspections.FindAsync(grants, active.UserId, id, token);
            var form = await forms.ReadAsync(row, token);
            var solution = await workOrders.Visible(grants, active.UserId).Where(work => work.Id == row.WorkOrderId)
                .Select(work => work.Solution).SingleOrDefaultAsync(token);
            return new InspectionResultPage(
                await inspections.DescribeAsync(row, grants, active.UserId, token), InspectionSummary.Of(form),
                form.Result.Score, form.Result.IsNonconforming, await ReadFindingsAsync(row, grants, active.UserId, token),
                solution, DurationOf(row));
        }, cancellationToken);
    }

    /// <summary>Both times are those of the server.</summary>
    internal static int? DurationOf(Inspection row) =>
        row is { StartedAt: { } startedAt, HandedInAt: { } handedInAt } ? (int)(handedInAt - startedAt).TotalMinutes : null;

    private async Task<IReadOnlyList<ResultFinding>> ReadFindingsAsync(
        Inspection row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await findings.Visible(grants, userId).AsNoTracking().Where(finding => finding.InspectionId == row.Id)
            .OrderBy(finding => finding.Id).ToListAsync(cancellationToken);
        var ids = rows.Select(finding => finding.Id).ToList();
        var corrections = (await context.FindingCorrections.AsNoTracking().Where(entry => ids.Contains(entry.FindingId))
            .OrderByDescending(entry => entry.CorrectedAt).ThenByDescending(entry => entry.Id)
            .ToListAsync(cancellationToken)).ToLookup(entry => entry.FindingId);
        var items = await findings.ToItemsAsync(rows, grants, userId, cancellationToken);
        return
        [
            .. items.Select(item => new ResultFinding(
                item,
                [.. corrections[item.Id].Select(entry => new ResultCorrection(
                    entry.RootCause, entry.Correction, entry.Prevention, entry.CorrectedAt))])),
        ];
    }
}
