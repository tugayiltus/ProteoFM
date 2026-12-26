using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Modules.Compliance;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Compliance;

internal static class ComplianceDocumentEndpoints
{
    public static void MapComplianceDocuments(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/compliance-documents");
        group.MapGet("", ListAsync).WithName("ListComplianceDocuments");
        group.MapGet("/{id:guid}", DownloadAsync).WithName("DownloadComplianceDocument")
            .Produces<byte[]>(contentType: CompliancePdf.ContentType);
        group.MapPost("/{id:guid}/retry", RetryAsync).WithName("RetryComplianceDocument");
    }

    private static async Task<Ok<Page<ComplianceDocumentItem>>> ListAsync(
        HttpContext http, ComplianceDocumentReader documents, CancellationToken cancellationToken,
        Guid? inspectionId = null, Guid? workOrderId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await documents.ListAsync(
            http.GetSession(), inspectionId, workOrderId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<FileStreamHttpResult> DownloadAsync(
        Guid id, HttpContext http, ComplianceDocumentReader documents, CancellationToken cancellationToken) =>
        FileEndpoints.Send(http, await documents.OpenAsync(http.GetSession(), id, cancellationToken));

    private static async Task<NoContent> RetryAsync(
        Guid id, HttpContext http, ComplianceDocumentReader documents, CancellationToken cancellationToken)
    {
        await documents.RetryAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }
}
