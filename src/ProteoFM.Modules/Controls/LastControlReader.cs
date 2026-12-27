using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>Shows the last controls. Those of work in a sensitive category stay with its teams.</summary>
public sealed class LastControlReader(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders, InspectionReader inspections,
    ControlAssets people)
{
    /// <summary>Those without a result, for the people who plan. The oldest first.</summary>
    public Task<Page<LastControlItem>> ListAsync(
        ActiveSession active, Guid? facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var rows = Within(scope, active.UserId).WithoutResult(context)
                .Where(row => facilityId == null || row.FacilityId == facilityId).AsNoTracking();
            var found = await rows.OrderBy(row => row.FinishedAt).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size)
                .ToListAsync(token);
            return new Page<LastControlItem>(
                await DescribeAsync(found, scope, active.UserId, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// Every control of one work, the oldest first: what failed, what was done about it, and the control that came after.
    /// Whoever sees the work sees it.
    /// </summary>
    public Task<IReadOnlyList<LastControlItem>> ReadHistoryAsync(
        ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await workOrders.FindAsync(grants, active.UserId, workOrderId, token);
            var rows = await context.LastControls.AsNoTracking().Where(row => row.WorkOrderId == work.Id)
                .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToListAsync(token);
            return await DescribeAsync(
                rows, AccessRules.ScopeOf(grants, Permission.ManageWorkOrders), active.UserId, token);
        }, cancellationToken);
    }

    internal IQueryable<LastControl> Within(AccessScope scope, Guid userId)
    {
        var all = scope.IsWholeOrganization;
        var facilityIds = scope.FacilityIds ?? [];
        return context.LastControlsKnownTo(userId).Where(row => all || facilityIds.Contains(row.FacilityId));
    }

    /// <param name="scope">Where the reader plans. Null: nowhere.</param>
    internal async Task<IReadOnlyList<LastControlItem>> DescribeAsync(
        IReadOnlyCollection<LastControl> rows, AccessScope? scope, Guid userId, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToList();
        var forms = await context.Inspections.AsNoTracking()
            .Where(form => ids.Any(id => id == form.LastControlId) && form.Status != InspectionStatus.Cancelled)
            .ToListAsync(cancellationToken);
        var controls = forms.ToDictionary(form => form.Id, form => form.LastControlId!.Value);
        var items = (await inspections.ToItemsAsync(forms, cancellationToken)).ToDictionary(item => controls[item.Id]);
        var findings = await ReadFindingsAsync(forms, userId, cancellationToken);
        var workIds = rows.Select(row => row.WorkOrderId).Distinct().ToList();
        var works = (await context.WorkOrders.AsNoTracking().Where(work => workIds.Contains(work.Id))
            .ToListAsync(cancellationToken)).ToDictionary(work => work.Id, NameOf);
        var versionIds = rows.Select(row => row.ProcedureVersionId).Distinct().ToList();
        var versions = await context.PublishedProcedures.Where(version => versionIds.Contains(version.Id))
            .Select(version => new { version.Id, Bound = new BoundProcedure(version.ProcedureId, version.Number, version.Title) })
            .ToDictionaryAsync(version => version.Id, version => version.Bound, cancellationToken);
        return
        [
            .. rows.Select(row =>
            {
                var form = items.GetValueOrDefault(row.Id);
                var found = form is null ? [] : findings[form.Id].ToList();
                var state = StateOf(row, form, found.Count);
                return new LastControlItem(
                    row.Id, state, works[row.WorkOrderId], row.FacilityId, versions[row.ProcedureVersionId], row.FinishedAt,
                    row.PreviousId, form, found, row.CancelledAt, row.CancelReason, row.CreatedAt,
                    state == LastControlState.Open && form is null && Plans(scope, row.FacilityId), row.Version);
            }),
        ];
    }

    private static LastControlState StateOf(LastControl row, InspectionItem? form, int findings) =>
        row.CancelledAt is not null ? LastControlState.Cancelled
        : form is not { Status: InspectionStatus.HandedIn } ? LastControlState.Open
        : findings == 0 ? LastControlState.Passed
        : LastControlState.Failed;

    private static bool Plans(AccessScope? scope, Guid facilityId) =>
        scope is { IsWholeOrganization: true } || scope?.FacilityIds?.Contains(facilityId) == true;

    private static InspectedWork NameOf(WorkOrder work) => new(work.Id, work.Number, work.Title);

    private async Task<ILookup<Guid, LastControlFinding>> ReadFindingsAsync(
        List<Inspection> forms, Guid userId, CancellationToken cancellationToken)
    {
        var formIds = forms.ConvertAll(form => form.Id);
        var findings = await context.Findings.AsNoTracking().Where(row => formIds.Any(id => id == row.InspectionId))
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToListAsync(cancellationToken);
        var findingIds = findings.ConvertAll(row => row.Id);
        var corrections = await context.FindingCorrections.AsNoTracking().Where(entry => findingIds.Contains(entry.FindingId))
            .OrderByDescending(entry => entry.CorrectedAt).ThenByDescending(entry => entry.Id).ToListAsync(cancellationToken);
        var names = await people.ReadUsersAsync(
            [.. corrections.Select(entry => entry.CorrectedBy).Distinct()], cancellationToken);
        var workIds = findings.Select(row => row.CorrectiveWorkOrderId).OfType<Guid>().ToList();
        var works = (await context.WorkOrders.WithoutForeignSensitive(context, userId).AsNoTracking()
            .Where(work => workIds.Contains(work.Id)).ToListAsync(cancellationToken))
            .ToDictionary(work => work.Id, NameOf);
        var ofFinding = corrections.ToLookup(entry => entry.FindingId);
        return findings.ToLookup(
            row => row.InspectionId!.Value,
            row => new LastControlFinding(
                row.Id, row.Title, row.State, row.CorrectiveWorkOrderId is { } workId ? works.GetValueOrDefault(workId) : null,
                [
                    .. ofFinding[row.Id].Select(entry => new FindingCorrectionItem(
                        entry.Id, entry.RootCause, entry.Correction, entry.Prevention,
                        names.GetValueOrDefault(entry.CorrectedBy), entry.CorrectedAt)),
                ]));
    }
}
