using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Api.Vendors;

/// <summary>The vendors of an organization with their documents, contracts and people.</summary>
internal static class VendorEndpoints
{
    public static void MapVendors(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/vendors");
        group.MapGet("", ListAsync).WithName("ListVendors");
        group.MapPost("", CreateAsync).WithName("CreateVendor");
        var vendor = group.MapGroup("/{id:guid}");
        vendor.MapGet("", ReadAsync).WithName("GetVendor");
        vendor.MapPut("", UpdateAsync).WithName("UpdateVendor");
        vendor.MapPost("/activate", ActivateAsync).WithName("ActivateVendor");
        vendor.MapPost("/deactivate", DeactivateAsync).WithName("DeactivateVendor").AllowAfterTrial();
        vendor.MapPost("/clear-contact", ClearContactAsync).WithName("ClearVendorContact").AllowAfterTrial();
        vendor.MapGet("/overview", ReadOverviewAsync).WithName("GetVendorOverview");
        vendor.MapGet("/jobs", ListJobsAsync).WithName("ListJobsOfVendor");

        var documents = vendor.MapGroup("/documents");
        documents.MapGet("", ListDocumentsAsync).WithName("ListVendorDocuments");
        documents.MapPost("", AddDocumentAsync).WithName("AddVendorDocument");
        documents.MapPut("/{documentId:guid}", RenewDocumentAsync).WithName("RenewVendorDocument");
        documents.MapPost("/{documentId:guid}/withdraw", WithdrawDocumentAsync).WithName("WithdrawVendorDocument")
            .AllowAfterTrial();
        documents.MapPost("/{documentId:guid}/files", UploadDocumentFileAsync).WithName("UploadVendorDocumentFile")
            .Accepts<Stream>(FileEndpoints.EveryType);

        var contracts = vendor.MapGroup("/contracts");
        contracts.MapGet("", ListContractsAsync).WithName("ListVendorContracts");
        contracts.MapPost("", AddContractAsync).WithName("AddVendorContract");
        contracts.MapPut("/{contractId:guid}", UpdateContractAsync).WithName("UpdateVendorContract");
        contracts.MapPost("/{contractId:guid}/end", EndContractAsync).WithName("EndVendorContract").AllowAfterTrial();

        var accesses = vendor.MapGroup("/accesses");
        accesses.MapGet("", ListAccessesAsync).WithName("ListVendorAccesses");
        accesses.MapPost("", InviteAsync).WithName("InviteVendorMember");
        accesses.MapPut("/{accessId:guid}", ChangeAccessAsync).WithName("ChangeVendorAccess");
        accesses.MapPost("/{accessId:guid}/end", EndAccessAsync).WithName("EndVendorAccess").AllowAfterTrial();
        accesses.MapPost("/{accessId:guid}/resend", ResendAsync).WithName("ResendVendorInvitation");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/vendors";

    private static async Task<Ok<Page<VendorItem>>> ListAsync(
        HttpContext http, VendorService vendors, CancellationToken cancellationToken, string? search = null,
        bool? isActive = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await vendors.ListAsync(
            http.GetSession(), search, isActive, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<VendorDetails>> CreateAsync(
        VendorValues body, HttpContext http, VendorService vendors, CancellationToken cancellationToken)
    {
        var created = await vendors.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreateVendor", body), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<VendorDetails>> ReadAsync(
        Guid id, HttpContext http, VendorService vendors, CancellationToken cancellationToken) =>
        TypedResults.Ok(await vendors.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<VendorDetails>> UpdateAsync(
        Guid id, VendorChange body, HttpContext http, VendorService vendors, CancellationToken cancellationToken) =>
        TypedResults.Ok(await vendors.UpdateAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"UpdateVendor:{id}", body), Collection(http),
            cancellationToken));

    private static async Task<Ok<VendorDetails>> ActivateAsync(
        Guid id, VendorVersion body, HttpContext http, VendorService vendors, CancellationToken cancellationToken) =>
        TypedResults.Ok(await vendors.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateVendor:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<VendorDetails>> DeactivateAsync(
        Guid id, VendorVersion body, HttpContext http, VendorService vendors, CancellationToken cancellationToken) =>
        TypedResults.Ok(await vendors.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateVendor:{id}", body), Collection(http), cancellationToken));

    private static async Task<NoContent> ClearContactAsync(
        Guid id, VendorVersion body, HttpContext http, VendorService vendors, CancellationToken cancellationToken)
    {
        await vendors.ClearContactAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"ClearVendorContact:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<VendorOverview>> ReadOverviewAsync(
        Guid id, HttpContext http, VendorFigures figures, CancellationToken cancellationToken) =>
        TypedResults.Ok(await figures.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Page<VendorJobSummary>>> ListJobsAsync(
        Guid id, HttpContext http, VendorFigures figures, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await figures.ListJobsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<VendorDocumentItem>>> ListDocumentsAsync(
        Guid id, HttpContext http, VendorPaperService papers, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await papers.ListDocumentsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<VendorDocumentItem>> AddDocumentAsync(
        Guid id, NewVendorDocument body, HttpContext http, VendorPaperService papers, CancellationToken cancellationToken)
    {
        var collection = $"{Collection(http)}/{id}/documents";
        var created = await papers.AddDocumentAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AddVendorDocument:{id}", body), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<VendorDocumentItem>> RenewDocumentAsync(
        Guid id, Guid documentId, VendorDocumentRenewal body, HttpContext http, VendorPaperService papers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await papers.RenewDocumentAsync(
            http.GetSession(), id, documentId, body,
            WriteKeys.Read(http.Request, $"RenewVendorDocument:{documentId}", body), $"{Collection(http)}/{id}/documents",
            cancellationToken));

    private static async Task<Ok<VendorDocumentItem>> WithdrawDocumentAsync(
        Guid id, Guid documentId, VendorVersion body, HttpContext http, VendorPaperService papers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await papers.WithdrawDocumentAsync(
            http.GetSession(), id, documentId, body.Version,
            WriteKeys.Read(http.Request, $"WithdrawVendorDocument:{documentId}", body),
            $"{Collection(http)}/{id}/documents", cancellationToken));

    private static async Task<Created<FileItem>> UploadDocumentFileAsync(
        Guid id, Guid documentId, string name, HttpContext http, VendorPaperService papers,
        CancellationToken cancellationToken)
    {
        var created = await papers.AddFileAsync(
            http.GetSession(), id, documentId, FileEndpoints.ReadUpload(http.Request, name),
            FileEndpoints.ReadKey(http.Request, $"UploadVendorDocumentFile:{documentId}", name),
            $"{Collection(http)}/{id}/documents", cancellationToken);
        return TypedResults.Created(
            $"/api/v1/orgs/{http.GetSession().TenantId}/files/{created.Id}/content", created);
    }

    private static async Task<Ok<Page<VendorContractItem>>> ListContractsAsync(
        Guid id, HttpContext http, VendorPaperService papers, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await papers.ListContractsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<VendorContractItem>> AddContractAsync(
        Guid id, NewVendorContract body, HttpContext http, VendorPaperService papers, CancellationToken cancellationToken)
    {
        var collection = $"{Collection(http)}/{id}/contracts";
        var created = await papers.AddContractAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AddVendorContract:{id}", body), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<VendorContractItem>> UpdateContractAsync(
        Guid id, Guid contractId, VendorContractChange body, HttpContext http, VendorPaperService papers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await papers.UpdateContractAsync(
            http.GetSession(), id, contractId, body,
            WriteKeys.Read(http.Request, $"UpdateVendorContract:{contractId}", body), $"{Collection(http)}/{id}/contracts",
            cancellationToken));

    private static async Task<Ok<VendorContractItem>> EndContractAsync(
        Guid id, Guid contractId, VendorEnd body, HttpContext http, VendorPaperService papers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await papers.EndContractAsync(
            http.GetSession(), id, contractId, body,
            WriteKeys.Read(http.Request, $"EndVendorContract:{contractId}", body), $"{Collection(http)}/{id}/contracts",
            cancellationToken));

    private static async Task<Ok<Page<VendorAccessItem>>> ListAccessesAsync(
        Guid id, HttpContext http, VendorAccessService accesses, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await accesses.ListAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<VendorAccessItem>> InviteAsync(
        Guid id, NewVendorAccess body, HttpContext http, VendorAccessService accesses, CancellationToken cancellationToken)
    {
        var collection = $"{Collection(http)}/{id}/accesses";
        var created = await accesses.InviteAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"InviteVendorMember:{id}", body), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<VendorAccessItem>> ChangeAccessAsync(
        Guid id, Guid accessId, VendorAccessChange body, HttpContext http, VendorAccessService accesses,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await accesses.ChangeAsync(
            http.GetSession(), id, accessId, body,
            WriteKeys.Read(http.Request, $"ChangeVendorAccess:{accessId}", body), $"{Collection(http)}/{id}/accesses",
            cancellationToken));

    private static async Task<Ok<VendorAccessItem>> EndAccessAsync(
        Guid id, Guid accessId, VendorVersion body, HttpContext http, VendorAccessService accesses,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await accesses.EndAsync(
            http.GetSession(), id, accessId, body.Version,
            WriteKeys.Read(http.Request, $"EndVendorAccess:{accessId}", body), $"{Collection(http)}/{id}/accesses",
            cancellationToken));

    private static async Task<Ok<VendorAccessItem>> ResendAsync(
        Guid id, Guid accessId, VendorVersion body, HttpContext http, VendorAccessService accesses,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await accesses.ResendAsync(
            http.GetSession(), id, accessId, body.Version,
            WriteKeys.Read(http.Request, $"ResendVendorInvitation:{accessId}", body), $"{Collection(http)}/{id}/accesses",
            cancellationToken));
}
