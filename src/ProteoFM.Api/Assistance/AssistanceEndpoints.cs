using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Assistance;

/// <summary>Drafts of requests and work. A person decides about each of them (ADR-0080).</summary>
internal static class AssistanceEndpoints
{
    public static void MapAssistance(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/settings/assistance", ReadSettingsAsync).WithName("GetAssistanceSettings");
        organization.MapPut("/settings/assistance", UpdateSettingsAsync).WithName("UpdateAssistanceSettings");
        var transcripts = organization.MapGroup("/transcripts");
        transcripts.MapPost("", AddTranscriptAsync).WithName("AddTranscript").Accepts<Stream>(FileEndpoints.EveryType);
        transcripts.MapGet("/{id:guid}", ReadTranscriptAsync).WithName("GetTranscript");
        transcripts.MapPut("/{id:guid}", UpdateTranscriptAsync).WithName("UpdateTranscript");
        transcripts.MapDelete("/{id:guid}", DeleteTranscriptAsync).WithName("DeleteTranscript");
        transcripts.MapPost("/{id:guid}/confirm", ConfirmTranscriptAsync).WithName("ConfirmTranscript");
        organization.MapGet("/work-orders/{id:guid}/transcript", ReadWorkTranscriptAsync).WithName("GetWorkOrderTranscript");
    }

    private static async Task<Created<TranscriptItem>> AddTranscriptAsync(
        string name, string? language, HttpContext http, TranscriptService transcripts, CancellationToken cancellationToken,
        Guid? categoryId = null)
    {
        var session = http.GetSession();
        var collection = $"/api/v1/orgs/{session.TenantId}/transcripts";
        var created = await transcripts.AddAsync(
            session, FileEndpoints.ReadUpload(http.Request, name), language, categoryId,
            FileEndpoints.ReadKey(http.Request, $"AddTranscript:{language}:{categoryId}", name), collection, cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<TranscriptItem>> ReadTranscriptAsync(
        Guid id, HttpContext http, TranscriptService transcripts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await transcripts.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<TranscriptItem>> ReadWorkTranscriptAsync(
        Guid id, HttpContext http, TranscriptService transcripts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await transcripts.ReadOfWorkAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<TranscriptItem>> UpdateTranscriptAsync(
        Guid id, TranscriptChange request, HttpContext http, TranscriptService transcripts,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await transcripts.UpdateAsync(
            session, id, request, WriteKeys.Read(http.Request, $"UpdateTranscript:{id}", request),
            $"/api/v1/orgs/{session.TenantId}/transcripts/{id}", cancellationToken));
    }

    private static async Task<NoContent> DeleteTranscriptAsync(
        Guid id, HttpContext http, TranscriptService transcripts, CancellationToken cancellationToken)
    {
        await transcripts.DeleteAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Created<PortalRequest>> ConfirmTranscriptAsync(
        Guid id, TranscriptConfirmation request, HttpContext http, TranscriptService transcripts,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var collection = $"/api/v1/orgs/{session.TenantId}/requests/mine";
        var created = await transcripts.ConfirmAsync(
            session, id, request, WriteKeys.Read(http.Request, $"ConfirmTranscript:{id}", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<AssistanceSettingsItem>> ReadSettingsAsync(
        HttpContext http, AssistanceSettingsService settings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await settings.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<AssistanceSettingsItem>> UpdateSettingsAsync(
        AssistanceSettingsChange request, HttpContext http, AssistanceSettingsService settings,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await settings.UpdateAsync(
            session, request, WriteKeys.Read(http.Request, "UpdateAssistanceSettings", request),
            $"/api/v1/orgs/{session.TenantId}/settings/assistance", cancellationToken));
    }
}
