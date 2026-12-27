using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Compliance;

/// <summary>
/// Writes down what an approval says and asks the worker for the file, in the transaction of the approval. A fault of the
/// store therefore never touches the approval itself.
/// </summary>
public sealed class ComplianceRecorder(
    ProteoDbContext context, InspectionReader inspections, FindingReader findings, WorkOrderPdfService works,
    EventRecorder events, TimeProvider clock)
{
    internal const string RequestedEvent = "compliance_document.requested";

    /// <summary>What is no maintenance: work that somebody asked for, and an emergency.</summary>
    private static readonly string[] OtherKinds = ["emergency", WorkType.ServiceRequest];

    /// <summary>For an inspection that was handed in. The hand-in has to be stored, because the record reads it.</summary>
    /// <param name="details">The inspection after its hand-in.</param>
    internal async Task RecordAsync(
        Inspection row, InspectionDetails details, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        CancellationToken cancellationToken)
    {
        var form = await ReadFormAsync(row, details, cancellationToken);
        var found = context.Findings.Where(finding => finding.InspectionId == row.Id);
        await AddAsync(
            ComplianceSource.Inspection, row.TenantId, row.Id, row.HandedInAt!.Value, form.Heading.TimeZone, null, [], [form],
            await DescribeAsync(found, grants, userId, cancellationToken), userId, cancellationToken);
    }

    /// <summary>For work that was closed. Work that is no maintenance gets no record.</summary>
    internal async Task RecordAsync(
        WorkOrder row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        if (!await IsMaintenanceAsync(row, cancellationToken))
        {
            return;
        }

        var filled = await context.Inspections.AsNoTracking()
            .Where(form => form.WorkOrderId == row.Id && form.Status == InspectionStatus.HandedIn)
            .OrderBy(form => form.HandedInAt).ThenBy(form => form.Id).ToListAsync(cancellationToken);
        var forms = new List<ComplianceForm>();
        foreach (var form in filled)
        {
            var details = await inspections.DescribeAsync(form, grants, userId, cancellationToken);
            forms.Add(await ReadFormAsync(form, details, cancellationToken));
        }

        var formIds = filled.Select(form => form.Id).ToList();
        var found = context.Findings.Where(finding => finding.WorkOrderId == row.Id
            || finding.CorrectiveWorkOrderId == row.Id || formIds.Any(id => id == finding.InspectionId));
        var sheet = await works.ReadAsync(row, cancellationToken);
        var files = await context.Files
            .Where(file => file.WorkOrderId == row.Id && file.Purpose == FilePurpose.Work
                && file.ScanState != FileScanState.Refused)
            .OrderBy(file => file.CreatedAt).ThenBy(file => file.Id)
            .Select(file => new ComplianceFile(file.Id, file.Name, file.CreatedAt)).ToListAsync(cancellationToken);
        await AddAsync(
            ComplianceSource.WorkOrder, row.TenantId, row.Id, row.ClosedAt!.Value, sheet.TimeZone, sheet, files, forms,
            await DescribeAsync(found, grants, userId, cancellationToken), userId, cancellationToken);
    }

    /// <summary>Asks for the file again.</summary>
    internal void Request(ComplianceDocument row)
    {
        row.RequestedAt = clock.GetUtcNow();
        events.Publish(RequestedEvent, $"{row.Id}:{row.RequestedAt.UtcTicks}", new { schema = 1, documentId = row.Id });
    }

    /// <summary>Work of a maintenance plan, and work of a kind that keeps something in order or checks it.</summary>
    private async Task<bool> IsMaintenanceAsync(WorkOrder row, CancellationToken cancellationToken) =>
        await context.WorkTypes.AnyAsync(
            type => type.Id == row.WorkTypeId && type.Key != null && !OtherKinds.Contains(type.Key), cancellationToken)
        || await context.MaintenanceOccurrences.AnyAsync(period => period.WorkOrderId == row.Id, cancellationToken);

    private async Task<ComplianceForm> ReadFormAsync(
        Inspection row, InspectionDetails details, CancellationToken cancellationToken)
    {
        var definition = await context.PublishedProcedures.Where(version => version.Id == row.ProcedureVersionId)
            .Select(version => version.Definition).SingleAsync(cancellationToken);
        return new ComplianceForm(
            row.Heading ?? await inspections.ReadHeadingAsync(row, cancellationToken), definition, details);
    }

    private async Task<IReadOnlyList<FindingDetails>> DescribeAsync(
        IQueryable<Finding> found, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await found.AsNoTracking().OrderBy(row => row.Id).ToListAsync(cancellationToken);
        var described = new List<FindingDetails>();
        foreach (var row in rows)
        {
            described.Add(await findings.DescribeAsync(row, grants, userId, cancellationToken));
        }

        return described;
    }

    /// <summary>The lock of the work or the inspection keeps two approvals from taking the same number.</summary>
    private async Task AddAsync(
        ComplianceSource source, Guid tenantId, Guid sourceId, DateTimeOffset approvedAt, string timeZone,
        WorkOrderSheet? sheet, IReadOnlyList<ComplianceFile> files, IReadOnlyList<ComplianceForm> forms,
        IReadOnlyList<FindingDetails> described, Guid userId, CancellationToken cancellationToken)
    {
        var last = await context.ComplianceDocuments.AsNoTracking().OfSource(source, sourceId)
            .OrderByDescending(row => row.Number).Select(row => new { row.Id, row.Number })
            .FirstOrDefaultAsync(cancellationToken);
        var tenant = await context.Tenants.Select(row => new { row.Name, row.DefaultLocale })
            .SingleAsync(cancellationToken);
        var approver = await context.MemberProfiles.Where(profile => profile.UserId == userId)
            .Select(profile => profile.DisplayName).SingleOrDefaultAsync(cancellationToken);
        var number = (last?.Number ?? 0) + 1;
        var snapshot = new ComplianceSnapshot(
            tenant.Name, tenant.DefaultLocale, timeZone, source, sourceId, number, last?.Id, approver, approvedAt, sheet,
            files, forms, described);
        var row = new ComplianceDocument
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            InspectionId = source == ComplianceSource.Inspection ? sourceId : null,
            WorkOrderId = source == ComplianceSource.WorkOrder ? sourceId : null,
            Number = number,
            PreviousId = last?.Id,
            Snapshot = snapshot.Write(),
            FormIds = [.. forms.Select(form => form.Inspection.Id)],
            FindingIds = [.. described.Select(finding => finding.Id)],
            ApprovedBy = userId,
            ApprovedAt = approvedAt,
            RequestedAt = clock.GetUtcNow(),
        };
        context.Add(row);
        Request(row);
        await context.SaveChangesAsync(cancellationToken);
    }
}
