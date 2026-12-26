using System.Net.Mime;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>The administration of the request catalog: its services, their drafts and what is published.</summary>
internal static class RequestDefinitionEndpoints
{
    /// <summary>A letter has at most three bytes for each character of the stored text. The rest is room around it.</summary>
    private const int LargestDraft = (3 * ProcedureLimits.LongestDefinition) + 200_000;

    private const int LargestPreview = 1_000_000;

    /// <summary>A definition with the deepest allowed condition needs 14 levels.</summary>
    private const int DeepestJson = 32;

    private static readonly JsonSerializerOptions BodyOptions = new(JsonSerializerOptions.Strict)
    {
        AllowOutOfOrderMetadataProperties = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        MaxDepth = DeepestJson,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static void MapRequestDefinitions(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/request-definitions");
        group.MapGet("", ListAsync).WithName("ListRequestDefinitions");
        group.MapPost("", CreateAsync).WithName("CreateRequestDefinition");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetRequestDefinition");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateRequestDefinition");
        group.MapGet("/{id:guid}/draft", GetDraftAsync).WithName("GetRequestDefinitionDraft");
        group.MapPut("/{id:guid}/draft", SaveDraftAsync).WithName("SaveRequestDefinitionDraft")
            .Accepts<RequestDefinitionDraftChange>(MediaTypeNames.Application.Json)
            .WithMetadata(new RequestSizeLimitAttribute(LargestDraft));
        group.MapPost("/{id:guid}/draft/preview", PreviewAsync).WithName("PreviewRequestDefinition")
            .Accepts<RequestDefinitionPreview>(MediaTypeNames.Application.Json)
            .WithMetadata(new RequestSizeLimitAttribute(LargestPreview));
        group.MapPost("/{id:guid}/publish", PublishAsync).WithName("PublishRequestDefinition");
        group.MapPost("/{id:guid}/archive", ArchiveAsync).WithName("ArchiveRequestDefinition");
        group.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateRequestDefinition");
        group.MapGet("/{id:guid}/versions", ListVersionsAsync).WithName("ListRequestDefinitionVersions");
        group.MapGet("/{id:guid}/versions/{number:int}", GetVersionAsync).WithName("GetRequestDefinitionVersion");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/request-definitions";

    private static async Task<Ok<Page<RequestDefinitionItem>>> ListAsync(
        HttpContext http, RequestDefinitionService definitions, CancellationToken cancellationToken, string? search = null,
        Guid? categoryId = null, bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await definitions.ListAsync(
            http.GetSession(), search, categoryId, active, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<RequestDefinitionItem>> CreateAsync(
        NewRequestDefinition request, HttpContext http, RequestDefinitionService definitions,
        CancellationToken cancellationToken)
    {
        var created = await definitions.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateRequestDefinition", request),
            Collection(http), cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<RequestDefinitionItem>> GetAsync(
        Guid id, HttpContext http, RequestDefinitionService definitions, CancellationToken cancellationToken) =>
        TypedResults.Ok(await definitions.GetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<RequestDefinitionItem>> UpdateAsync(
        Guid id, RequestDefinitionChange change, HttpContext http, RequestDefinitionService definitions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await definitions.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateRequestDefinition:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<RequestDefinitionDraft>> GetDraftAsync(
        Guid id, HttpContext http, RequestDefinitionService definitions, CancellationToken cancellationToken) =>
        TypedResults.Ok(await definitions.GetDraftAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<RequestDefinitionDraft>> SaveDraftAsync(
        Guid id, HttpContext http, RequestDefinitionService definitions, CancellationToken cancellationToken)
    {
        await definitions.RequireWriterAsync(http.GetSession(), cancellationToken);
        var change = await ReadBodyAsync<RequestDefinitionDraftChange>(http.Request, cancellationToken);
        return TypedResults.Ok(await definitions.SaveDraftAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"SaveRequestDefinitionDraft:{id}", change),
            Collection(http), cancellationToken));
    }

    private static async Task<Ok<RequestDefinitionPreviewResult>> PreviewAsync(
        Guid id, HttpContext http, RequestDefinitionService definitions, CancellationToken cancellationToken)
    {
        await definitions.RequireWriterAsync(http.GetSession(), cancellationToken);
        var preview = await ReadBodyAsync<RequestDefinitionPreview>(http.Request, cancellationToken);
        return TypedResults.Ok(await definitions.PreviewAsync(http.GetSession(), id, preview, cancellationToken));
    }

    private static async Task<Ok<RequestDefinitionItem>> PublishAsync(
        Guid id, VersionBody body, HttpContext http, RequestDefinitionService definitions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await definitions.PublishAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"PublishRequestDefinition:{id}", body),
            Collection(http), cancellationToken));

    private static async Task<Ok<RequestDefinitionItem>> ArchiveAsync(
        Guid id, VersionBody body, HttpContext http, RequestDefinitionService definitions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await definitions.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"ArchiveRequestDefinition:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<RequestDefinitionItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, RequestDefinitionService definitions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await definitions.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateRequestDefinition:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<Page<PublishedDefinitionItem>>> ListVersionsAsync(
        Guid id, HttpContext http, RequestDefinitionService definitions, CancellationToken cancellationToken,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await definitions.ListVersionsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<PublishedDefinition>> GetVersionAsync(
        Guid id, int number, HttpContext http, RequestDefinitionService definitions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await definitions.GetVersionAsync(http.GetSession(), id, number, cancellationToken));

    /// <summary>
    /// Reads a body with a definition or answers after the check of the rights. The binding of the framework comes before
    /// it, drops unknown properties, and breaks off with an error of the server when a field names no type.
    /// </summary>
    private static async Task<T> ReadBodyAsync<T>(HttpRequest request, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(request.Body, BodyOptions, cancellationToken)
                ?? throw new JsonException("The body is empty.");
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed");
        }
        catch (BadHttpRequestException error) when (error.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw new RejectedException(RejectionKind.TooLarge, "file.too_large");
        }
    }
}
