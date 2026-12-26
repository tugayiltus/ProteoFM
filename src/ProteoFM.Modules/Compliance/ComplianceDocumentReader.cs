using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Compliance;

/// <param name="SourceId">The work or the inspection.</param>
/// <param name="Number">Counts the approvals of the same source from 1.</param>
/// <param name="PreviousId">The record of the approval before.</param>
/// <param name="ApprovedByName">Null when the person is not a member any more.</param>
/// <param name="Size">The bytes of the file, or null while it is made.</param>
/// <param name="CanRetry">The worker gave up, and the person may ask again.</param>
public sealed record ComplianceDocumentItem(
    Guid Id, ComplianceSource Source, Guid SourceId, int Number, Guid? PreviousId, DateTimeOffset ApprovedAt,
    string? ApprovedByName, long? Size, DateTimeOffset? StoredAt, bool CanRetry);

/// <summary>Gives the records to whoever sees the work or the inspection, and asks for the rights each time.</summary>
public sealed class ComplianceDocumentReader(
    ProteoDbContext context, OrganizationAccess access, InspectionReader inspections, WorkOrderReader works,
    ComplianceRecorder recorder, EventRecorder events, IObjectStorage storage, TimeProvider clock)
{
    /// <summary>Longer than all attempts of the worker together.</summary>
    internal static readonly TimeSpan AttemptsEnd = TimeSpan.FromHours(1);

    /// <summary>The newest first. Exactly one source is given.</summary>
    public Task<Page<ComplianceDocumentItem>> ListAsync(
        ActiveSession active, Guid? inspectionId, Guid? workOrderId, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        if (inspectionId is null == workOrderId is null)
        {
            throw FieldChecks.NotSupported(nameof(inspectionId));
        }

        var source = workOrderId is null ? ComplianceSource.Inspection : ComplianceSource.WorkOrder;
        var sourceId = (workOrderId ?? inspectionId)!.Value;
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var facilityId = await FindFacilityAsync(source, sourceId, grants, active.UserId, token);
            var mayRetry = AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId);
            var rows = context.ComplianceDocuments.AsNoTracking().OfSource(source, sourceId);
            var before = clock.GetUtcNow() - AttemptsEnd;
            var items = await rows.OrderByDescending(row => row.Number).Skip(page.Offset).Take(page.Size)
                .Select(row => new ComplianceDocumentItem(
                    row.Id, source, sourceId, row.Number, row.PreviousId, row.ApprovedAt,
                    context.MemberProfiles.Where(profile => profile.UserId == row.ApprovedBy)
                        .Select(profile => profile.DisplayName).SingleOrDefault(),
                    row.Size, row.StoredAt, mayRetry && row.StoredAt == null && row.RequestedAt < before))
                .ToListAsync(token);
            return new Page<ComplianceDocumentItem>(items, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public async Task<FileContent> OpenAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var (key, name) = await access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await FindAsync(id, token);
            await FindFacilityAsync(row.Source, row.SourceId, grants, active.UserId, token);
            return row.StoredAt is null
                ? throw ComplianceRefusals.NotReady()
                : (row.StorageKey, $"compliance-{row.SourceId}-{row.Number}.pdf");
        }, cancellationToken);
        var content = await storage.OpenAsync(key, cancellationToken) ?? throw ComplianceRefusals.NotFound();
        return new FileContent(content, CompliancePdf.ContentType, name);
    }

    /// <summary>Asks the worker again after it gave up. A second click finds the first one and is refused.</summary>
    public Task<bool> RetryAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockComplianceDocumentAsync(id, token);
            var row = await FindAsync(id, token);
            var facilityId = await FindFacilityAsync(row.Source, row.SourceId, grants, active.UserId, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId))
            {
                throw ComplianceRefusals.Forbidden();
            }

            if (row.StoredAt is not null || row.RequestedAt >= clock.GetUtcNow() - AttemptsEnd)
            {
                throw ComplianceRefusals.NothingToRepeat();
            }

            recorder.Request(row);
            events.Audit("compliance_document.requested_again", ComplianceDocument.Subject, id, active.UserId);
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    private async Task<ComplianceDocument> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await context.ComplianceDocuments.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw ComplianceRefusals.NotFound();

    /// <summary>Refuses whoever does not see the source now, whatever they saw before.</summary>
    private async Task<Guid> FindFacilityAsync(
        ComplianceSource source, Guid id, IReadOnlyCollection<Grant> grants, Guid userId,
        CancellationToken cancellationToken) =>
        source == ComplianceSource.WorkOrder
            ? (await works.FindAsync(grants, userId, id, cancellationToken)).FacilityId
            : (await inspections.FindAsync(grants, userId, id, cancellationToken)).FacilityId;
}
