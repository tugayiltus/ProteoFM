using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Api.Procedures;

internal static class GalleryEndpoints
{
    public static void MapProcedureGallery(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/procedure-gallery");
        group.MapGet("", ListAsync).WithName("ListReadyForms");
        group.MapGet("/{code}", GetAsync).WithName("GetReadyForm");
        group.MapPost("/{code}/preview", PreviewAsync).WithName("PreviewReadyForm")
            .Accepts<ProcedurePreview>(MediaTypeNames.Application.Json);
        group.MapPost("/{code}/copy", CopyAsync).WithName("CopyReadyForm");
    }

    private static async Task<Ok<Page<GalleryItem>>> ListAsync(
        HttpContext http, GalleryService gallery, CancellationToken cancellationToken, string? search = null,
        string? suggestFor = null, BusinessSector? sector = null, string? subSector = null, string? equipmentKind = null,
        string? workKind = null, string? language = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("sector", sector));
        var filter = new GalleryFilter(search, suggestFor, sector, subSector, equipmentKind, workKind);
        return TypedResults.Ok(await gallery.ListAsync(
            http.GetSession(), filter, language, new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<GalleryDetail>> GetAsync(
        string code, HttpContext http, GalleryService gallery, CancellationToken cancellationToken,
        string? language = null) =>
        TypedResults.Ok(await gallery.GetAsync(http.GetSession(), code, language, cancellationToken));

    private static async Task<Ok<ProcedureEvaluation>> PreviewAsync(
        string code, HttpContext http, ProcedureService procedures, GalleryService gallery,
        CancellationToken cancellationToken)
    {
        await procedures.RequireReaderAsync(http.GetSession(), cancellationToken);
        var preview = await ProcedureEndpoints.ReadBodyAsync<ProcedurePreview>(http.Request, cancellationToken);
        return TypedResults.Ok(await gallery.PreviewAsync(http.GetSession(), code, preview, cancellationToken));
    }

    private static async Task<Created<ProcedureItem>> CopyAsync(
        string code, GalleryCopy copy, HttpContext http, GalleryService gallery, CancellationToken cancellationToken)
    {
        var procedures = ProcedureEndpoints.Collection(http);
        var created = await gallery.CopyAsync(
            http.GetSession(), code, copy, WriteKeys.Read(http.Request, $"CopyReadyForm:{code}", copy), procedures,
            cancellationToken);
        return TypedResults.Created($"{procedures}/{created.Id}", created);
    }
}
