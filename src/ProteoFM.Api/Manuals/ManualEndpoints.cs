using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Manuals;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Manuals;

/// <summary>The manuals of the manufacturers, and the steps that a person takes from them (ADR-0086).</summary>
internal static class ManualEndpoints
{
    public static void MapManuals(this IEndpointRouteBuilder organization)
    {
        var manuals = organization.MapGroup("/manuals");
        manuals.MapGet("", ListAsync).WithName("ListManuals");
        manuals.MapPost("", CreateAsync).WithName("CreateManual");
        manuals.MapGet("/{id:guid}", GetAsync).WithName("GetManual");
        manuals.MapPost("/{id:guid}/editions", AddEditionAsync).WithName("AddManualEdition");
        manuals.MapPost("/{id:guid}/withdraw", WithdrawAsync).WithName("WithdrawManual");
        manuals.MapPost("/{id:guid}/files", AddFileAsync).WithName("AddManualFile")
            .Accepts<Stream>(FileEndpoints.EveryType);
        organization.MapGet("/assets/{id:guid}/manuals", ListForAssetAsync).WithName("ListAssetManuals");

        var suggestions = organization.MapGroup("/manual-suggestions");
        suggestions.MapPost("", SuggestAsync).WithName("CreateManualSuggestion");
        suggestions.MapGet("/{id:guid}", GetSuggestionAsync).WithName("GetManualSuggestion");
        suggestions.MapPost("/{id:guid}/copy", CopyAsync).WithName("CopyManualSteps");

        organization.MapGet("/procedures/{id:guid}/manual-sources", ListSourcesAsync).WithName("ListProcedureSources");
        organization.MapPost("/procedures/{id:guid}/manual-review", ReviewAsync).WithName("ReviewProcedureSources");
        organization.MapGet("/manuals/{id:guid}/procedures", ListProceduresAsync).WithName("ListManualProcedures");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/manuals";

    private static async Task<Ok<Page<ManualItem>>> ListAsync(
        HttpContext http, ManualService manuals, CancellationToken cancellationToken, string? search = null,
        string? manufacturer = null, string? model = null, Guid? seriesId = null, bool? isInForce = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await manuals.ListAsync(
            http.GetSession(), new ManualFilter(search, manufacturer, model, seriesId, isInForce),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<ManualItem>> GetAsync(
        Guid id, HttpContext http, ManualService manuals, CancellationToken cancellationToken) =>
        TypedResults.Ok(await manuals.GetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<AssetManuals>> ListForAssetAsync(
        Guid id, HttpContext http, ManualService manuals, CancellationToken cancellationToken) =>
        TypedResults.Ok(await manuals.ListForAssetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<ManualItem>> CreateAsync(
        NewManual request, HttpContext http, ManualService manuals, CancellationToken cancellationToken)
    {
        var created = await manuals.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateManual", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Created<ManualItem>> AddEditionAsync(
        Guid id, NewManualEdition request, HttpContext http, ManualService manuals, CancellationToken cancellationToken)
    {
        var created = await manuals.AddEditionAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"AddManualEdition:{id}", request),
            Collection(http), cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<ManualItem>> WithdrawAsync(
        Guid id, ManualWithdrawal request, HttpContext http, ManualService manuals, CancellationToken cancellationToken) =>
        TypedResults.Ok(await manuals.WithdrawAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"WithdrawManual:{id}", request),
            Collection(http), cancellationToken));

    private static async Task<Created<ManualSuggestionItem>> SuggestAsync(
        NewManualSuggestion request, HttpContext http, ManualSuggestionService suggestions,
        CancellationToken cancellationToken)
    {
        var collection = $"/api/v1/orgs/{http.GetSession().TenantId}/manual-suggestions";
        var created = await suggestions.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateManualSuggestion", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<ManualSuggestionItem>> GetSuggestionAsync(
        Guid id, HttpContext http, ManualSuggestionService suggestions, CancellationToken cancellationToken) =>
        TypedResults.Ok(await suggestions.GetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<CopiedManualSteps>> CopyAsync(
        Guid id, ManualStepCopy copy, HttpContext http, ManualCopyService copies, CancellationToken cancellationToken) =>
        TypedResults.Ok(await copies.CopyAsync(
            http.GetSession(), id, copy, WriteKeys.Read(http.Request, $"CopyManualSteps:{id}", copy),
            $"/api/v1/orgs/{http.GetSession().TenantId}/procedures", cancellationToken));

    private static async Task<Ok<ProcedureSources>> ListSourcesAsync(
        Guid id, HttpContext http, ProcedureSourceService sources, CancellationToken cancellationToken) =>
        TypedResults.Ok(await sources.ListAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<ProcedureSources>> ReviewAsync(
        Guid id, ManualReview review, HttpContext http, ProcedureSourceService sources,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sources.ReviewAsync(
            http.GetSession(), id, review, WriteKeys.Read(http.Request, $"ReviewProcedureSources:{id}", review),
            $"/api/v1/orgs/{http.GetSession().TenantId}/procedures/{id}", cancellationToken));

    private static async Task<Ok<IReadOnlyList<ManualProcedure>>> ListProceduresAsync(
        Guid id, HttpContext http, ProcedureSourceService sources, CancellationToken cancellationToken) =>
        TypedResults.Ok(await sources.ListProceduresAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<FileItem>> AddFileAsync(
        Guid id, string name, HttpContext http, ManualService manuals, CancellationToken cancellationToken)
    {
        var created = await manuals.AddFileAsync(
            http.GetSession(), id, FileEndpoints.ReadUpload(http.Request, name),
            FileEndpoints.ReadKey(http.Request, $"UploadManualFile:{id}", name), $"{Collection(http)}/{id}",
            cancellationToken);
        return TypedResults.Created($"/api/v1/orgs/{http.GetSession().TenantId}/files/{created.Id}/content", created);
    }
}
