using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Compliance;

internal static class ComplianceQueries
{
    public static IQueryable<ComplianceDocument> OfSource(
        this IQueryable<ComplianceDocument> rows, ComplianceSource source, Guid id) =>
        source == ComplianceSource.WorkOrder
            ? rows.Where(row => row.WorkOrderId == id)
            : rows.Where(row => row.InspectionId == id);

    public static Task LockComplianceDocumentAsync(
        this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.compliance_documents WHERE id = {id} FOR UPDATE", cancellationToken);
}

internal static class ComplianceRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>The record names a form or a finding that the person may not see. It does not say what, or how much.</summary>
    public static RejectedException HiddenContent() =>
        new(RejectionKind.Forbidden, "compliance_document.hidden_content");

    /// <summary>The worker has not made the file yet.</summary>
    public static RejectedException NotReady() => new(RejectionKind.Conflict, "compliance_document.not_ready");

    /// <summary>The file is there, or the worker still tries.</summary>
    public static RejectedException NothingToRepeat() =>
        new(RejectionKind.Conflict, "compliance_document.nothing_to_repeat");
}
