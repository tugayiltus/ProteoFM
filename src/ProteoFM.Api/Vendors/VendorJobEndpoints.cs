using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Api.Vendors;

/// <summary>Gives work to a vendor and follows it. All of it is for the organization, nothing for the vendor.</summary>
internal static class VendorJobEndpoints
{
    public static void MapVendorJobs(this IEndpointRouteBuilder organization)
    {
        var work = organization.MapGroup("/work-orders/{id:guid}/vendor-jobs");
        work.MapGet("", ListAsync).WithName("ListVendorJobs");
        work.MapPost("", DispatchAsync).WithName("DispatchToVendor");

        var job = organization.MapGroup("/vendor-jobs/{id:guid}");
        job.MapPut("/internal-note", SetInternalNoteAsync).WithName("SetVendorJobNote");
        job.MapPost("/service-notes", AddServiceNoteAsync).WithName("AddVendorServiceNote");
        job.MapPost("/return", ReturnAsync).WithName("ReturnVendorJob");
        job.MapPost("/complete", CompleteAsync).WithName("CompleteVendorJob");
        job.MapPost("/cancel", CancelAsync).WithName("CancelVendorJob").AllowAfterTrial();
        job.MapPost("/files", ShareFileAsync).WithName("ShareFileWithVendor");
        job.MapDelete("/files/{fileId:guid}", StopSharingAsync).WithName("StopSharingWithVendor").AllowAfterTrial();
        job.MapPost("/rating", RateAsync).WithName("RateVendorJob");
    }

    private static string WorkLocation(HttpContext http, Guid workOrderId) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/work-orders/{workOrderId}/vendor-jobs";

    private static string Location(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/vendor-jobs/{id}";

    private static async Task<Ok<IReadOnlyList<VendorJobItem>>> ListAsync(
        Guid id, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.ListAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<VendorJobItem>> DispatchAsync(
        Guid id, NewVendorJob body, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Created(
            WorkLocation(http, id),
            await jobs.DispatchAsync(
                http.GetSession(), id, body, WriteKeys.Read(http.Request, $"DispatchToVendor:{id}", body),
                WorkLocation(http, id), cancellationToken));

    private static async Task<Ok<VendorJobItem>> SetInternalNoteAsync(
        Guid id, VendorJobNote body, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.SetInternalNoteAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"SetVendorJobNote:{id}", body), Location(http, id),
            cancellationToken));

    private static async Task<Ok<VendorJobItem>> AddServiceNoteAsync(
        Guid id, NewServiceNote body, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.AddServiceNoteAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AddVendorServiceNote:{id}", body),
            Location(http, id), cancellationToken));

    private static async Task<Ok<VendorJobItem>> ReturnAsync(
        Guid id, VendorEnd body, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.ReturnAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ReturnVendorJob:{id}", body), Location(http, id),
            cancellationToken));

    private static async Task<Ok<VendorJobItem>> CompleteAsync(
        Guid id, VendorVersion body, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.CompleteAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"CompleteVendorJob:{id}", body),
            Location(http, id), cancellationToken));

    private static async Task<Ok<VendorJobItem>> CancelAsync(
        Guid id, VendorEnd body, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.CancelAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"CancelVendorJob:{id}", body), Location(http, id),
            cancellationToken));

    private static async Task<Ok<VendorJobItem>> ShareFileAsync(
        Guid id, VendorFileShare body, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.ShareFileAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ShareFileWithVendor:{id}", body),
            Location(http, id), cancellationToken));

    private static async Task<Ok<VendorJobItem>> StopSharingAsync(
        Guid id, Guid fileId, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.StopSharingAsync(http.GetSession(), id, fileId, cancellationToken));

    private static async Task<Ok<VendorJobItem>> RateAsync(
        Guid id, NewVendorRating body, HttpContext http, VendorJobService jobs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await jobs.RateAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"RateVendorJob:{id}", body), Location(http, id),
            cancellationToken));
}
