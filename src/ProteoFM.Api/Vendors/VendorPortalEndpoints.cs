using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Api.Vendors;

/// <summary>The part of an organization that a person of a vendor reaches. Everything else refuses them.</summary>
internal static class VendorPortalEndpoints
{
    public static void MapVendorPortal(this IEndpointRouteBuilder organization)
    {
        var jobs = organization.MapGroup("/vendor-portal/jobs").OpenForVendors();
        jobs.MapGet("", ListAsync).WithName("ListPortalJobs");
        jobs.MapGet("/{id:guid}", ReadAsync).WithName("GetPortalJob");
        jobs.MapPost("/{id:guid}/updates", UpdateAsync).WithName("UpdatePortalJob");
        jobs.MapPost("/{id:guid}/files", UploadAsync).WithName("UploadPortalFile")
            .Accepts<Stream>(FileEndpoints.EveryType);
        jobs.MapGet("/{id:guid}/files/{fileId:guid}/content", ReadFileAsync).WithName("GetPortalFileContent")
            .Produces<Stream>(StatusCodes.Status200OK, FileEndpoints.AnyType);
    }

    private static string Location(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/vendor-portal/jobs/{id}";

    private static async Task<Ok<Page<VendorPortalJob>>> ListAsync(
        HttpContext http, VendorPortalService portal, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await portal.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<VendorPortalJob>> ReadAsync(
        Guid id, HttpContext http, VendorPortalService portal, CancellationToken cancellationToken) =>
        TypedResults.Ok(await portal.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<VendorPortalJob>> UpdateAsync(
        Guid id, NewVendorPortalUpdate body, HttpContext http, VendorPortalService portal,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await portal.UpdateAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"UpdatePortalJob:{id}", body), Location(http, id),
            cancellationToken));

    private static async Task<Created<VendorPortalFile>> UploadAsync(
        Guid id, string name, HttpContext http, VendorPortalService portal, CancellationToken cancellationToken)
    {
        var created = await portal.AddFileAsync(
            http.GetSession(), id, FileEndpoints.ReadUpload(http.Request, name),
            FileEndpoints.ReadKey(http.Request, $"UploadPortalFile:{id}", name), Location(http, id), cancellationToken);
        return TypedResults.Created($"{Location(http, id)}/files/{created.Id}/content", created);
    }

    private static async Task<IResult> ReadFileAsync(
        Guid id, Guid fileId, HttpContext http, VendorPortalService portal, CancellationToken cancellationToken) =>
        FileEndpoints.Send(http, await portal.OpenFileAsync(http.GetSession(), id, fileId, cancellationToken));
}
