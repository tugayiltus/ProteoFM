using System.Net.Mime;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Api.Procedures;

internal static class ProcedureEndpoints
{
    public static void MapProcedures(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/procedures");
        group.MapGet("", ListAsync).WithName("ListProcedures");
        group.MapPost("", CreateAsync).WithName("CreateProcedure");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetProcedure");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateProcedure");
        group.MapGet("/{id:guid}/draft", GetDraftAsync).WithName("GetProcedureDraft");
        group.MapPut("/{id:guid}/draft", SaveDraftAsync).WithName("SaveProcedureDraft")
            .Accepts<ProcedureDraftChange>(MediaTypeNames.Application.Json)
            .WithMetadata(new RequestSizeLimitAttribute(ProcedureLimits.LargestDraftRequest));
        group.MapPost("/{id:guid}/draft/preview", PreviewDraftAsync).WithName("PreviewProcedureDraft")
            .Accepts<ProcedurePreview>(MediaTypeNames.Application.Json);
        group.MapPost("/{id:guid}/publish", PublishAsync).WithName("PublishProcedure");
        group.MapPost("/{id:guid}/copy", CopyAsync).WithName("CopyProcedure");
        group.MapPost("/{id:guid}/archive", ArchiveAsync).WithName("ArchiveProcedure");
        group.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateProcedure");
        group.MapGet("/{id:guid}/versions", ListVersionsAsync).WithName("ListProcedureVersions");
        group.MapGet("/{id:guid}/versions/{number:int}", GetVersionAsync).WithName("GetProcedureVersion");
        group.MapPost("/{id:guid}/versions/{number:int}/preview", PreviewVersionAsync).WithName("PreviewProcedureVersion")
            .Accepts<ProcedurePreview>(MediaTypeNames.Application.Json);
    }

    internal static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/procedures";

    private static async Task<Ok<Page<ProcedureItem>>> ListAsync(
        HttpContext http, ProcedureService procedures, CancellationToken cancellationToken, string? search = null,
        BusinessSector? sector = null, string? subSector = null, Guid? assetCategoryId = null, Guid? workTypeId = null,
        bool? active = null, bool? published = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("sector", sector));
        var filter = new ProcedureFilter(search, sector, subSector, assetCategoryId, workTypeId, active, published);
        return TypedResults.Ok(await procedures.ListAsync(
            http.GetSession(), filter, new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<ProcedureItem>> GetAsync(
        Guid id, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken) =>
        TypedResults.Ok(await procedures.GetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<ProcedureItem>> CreateAsync(
        NewProcedure request, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken)
    {
        var created = await procedures.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateProcedure", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<ProcedureItem>> UpdateAsync(
        Guid id, ProcedureChange change, HttpContext http, ProcedureService procedures,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await procedures.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateProcedure:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<ProcedureDraft>> GetDraftAsync(
        Guid id, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken) =>
        TypedResults.Ok(await procedures.GetDraftAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<ProcedureDraft>> SaveDraftAsync(
        Guid id, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken)
    {
        await procedures.RequireWriterAsync(http.GetSession(), cancellationToken);
        var change = await ReadBodyAsync<ProcedureDraftChange>(http.Request, cancellationToken);
        return TypedResults.Ok(await procedures.SaveDraftAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"SaveProcedureDraft:{id}", change),
            Collection(http), cancellationToken));
    }

    private static async Task<Ok<ProcedureEvaluation>> PreviewDraftAsync(
        Guid id, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken)
    {
        await procedures.RequireWriterAsync(http.GetSession(), cancellationToken);
        var preview = await ReadBodyAsync<ProcedurePreview>(http.Request, cancellationToken);
        return TypedResults.Ok(await procedures.PreviewDraftAsync(http.GetSession(), id, preview, cancellationToken));
    }

    private static async Task<Ok<ProcedureItem>> PublishAsync(
        Guid id, VersionBody body, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken) =>
        TypedResults.Ok(await procedures.PublishAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"PublishProcedure:{id}", body),
            Collection(http), cancellationToken));

    private static async Task<Created<ProcedureItem>> CopyAsync(
        Guid id, ProcedureCopy copy, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken)
    {
        var created = await procedures.CopyAsync(
            http.GetSession(), id, copy, WriteKeys.Read(http.Request, $"CopyProcedure:{id}", copy), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<ProcedureItem>> ArchiveAsync(
        Guid id, VersionBody body, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken) =>
        TypedResults.Ok(await procedures.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"ArchiveProcedure:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<ProcedureItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken) =>
        TypedResults.Ok(await procedures.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateProcedure:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<Page<PublishedProcedureItem>>> ListVersionsAsync(
        Guid id, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await procedures.ListVersionsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<PublishedProcedureDetail>> GetVersionAsync(
        Guid id, int number, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken) =>
        TypedResults.Ok(await procedures.GetVersionAsync(http.GetSession(), id, number, cancellationToken));

    private static async Task<Ok<ProcedureEvaluation>> PreviewVersionAsync(
        Guid id, int number, HttpContext http, ProcedureService procedures, CancellationToken cancellationToken)
    {
        await procedures.RequireReaderAsync(http.GetSession(), cancellationToken);
        var preview = await ReadBodyAsync<ProcedurePreview>(http.Request, cancellationToken);
        return TypedResults.Ok(await procedures.PreviewVersionAsync(
            http.GetSession(), id, number, preview, cancellationToken));
    }

    /// <summary>
    /// Reads a body with a definition or answers. The binding of the framework drops unknown properties, and it breaks off
    /// with an error of the server when a field names no type.
    /// </summary>
    internal static async Task<T> ReadBodyAsync<T>(HttpRequest request, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await ProcedureJson.ReadRequestAsync<T>(request.Body, cancellationToken);
        }
        catch (JsonException)
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed");
        }
        catch (BadHttpRequestException error) when (error.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw new RejectedException(RejectionKind.TooLarge, "file.too_large");
        }
    }
}
