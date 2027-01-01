using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Platform;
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
        var suggestions = organization.MapGroup("/suggestions");
        suggestions.MapPost("", CreateSuggestionAsync).WithName("CreateSuggestion");
        suggestions.MapGet("", ListSuggestionsAsync).WithName("ListSuggestions");
        suggestions.MapGet("/{id:guid}", ReadSuggestionAsync).WithName("GetSuggestion");
        suggestions.MapPut("/{id:guid}", UpdateSuggestionAsync).WithName("UpdateSuggestion");
        suggestions.MapGet("/{id:guid}/preview", PreviewSuggestionAsync).WithName("PreviewSuggestion");
        suggestions.MapPost("/{id:guid}/approve", ApproveSuggestionAsync).WithName("ApproveSuggestion");
        suggestions.MapPost("/{id:guid}/reject", RejectSuggestionAsync).WithName("RejectSuggestion");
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

    private static async Task<Results<Ok<TranscriptItem>, NoContent>> ReadWorkTranscriptAsync(
        Guid id, HttpContext http, TranscriptService transcripts, CancellationToken cancellationToken) =>
        await transcripts.ReadOfWorkAsync(http.GetSession(), id, cancellationToken) is { } transcript
            ? TypedResults.Ok(transcript)
            : TypedResults.NoContent();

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

    /// <summary>Answers 200 with the work when the finding or the alarm has work already. Then there is no suggestion.</summary>
    private static async Task<Results<Created<SuggestionItem>, Ok<SuggestionWork>>> CreateSuggestionAsync(
        NewSuggestion request, HttpContext http, SuggestionService suggestions, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var collection = $"/api/v1/orgs/{session.TenantId}/suggestions";
        var start = await suggestions.CreateAsync(
            session, request, WriteKeys.Read(http.Request, "CreateSuggestion", request), collection, cancellationToken);
        return start.Suggestion is { } created
            ? TypedResults.Created($"{collection}/{created.Id}", created)
            : TypedResults.Ok(start.ExistingWork);
    }

    private static async Task<Ok<Page<SuggestionListItem>>> ListSuggestionsAsync(
        HttpContext http, SuggestionReader suggestions, CancellationToken cancellationToken, SuggestionState? state = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await suggestions.ListAsync(
            http.GetSession(), state, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<SuggestionItem>> ReadSuggestionAsync(
        Guid id, HttpContext http, SuggestionReader suggestions, CancellationToken cancellationToken) =>
        TypedResults.Ok(await suggestions.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<SuggestionPreview>> PreviewSuggestionAsync(
        Guid id, HttpContext http, SuggestionReader suggestions, CancellationToken cancellationToken) =>
        TypedResults.Ok(await suggestions.PreviewAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<SuggestionItem>> UpdateSuggestionAsync(
        Guid id, SuggestionChange request, HttpContext http, SuggestionService suggestions,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await suggestions.UpdateAsync(
            session, id, request, WriteKeys.Read(http.Request, $"UpdateSuggestion:{id}", request),
            $"/api/v1/orgs/{session.TenantId}/suggestions/{id}", cancellationToken));
    }

    private static async Task<Ok<SuggestionItem>> ApproveSuggestionAsync(
        Guid id, SuggestionConsent request, HttpContext http, SuggestionApproval approval,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var named = request with { Proof = request.Proof?.WithoutPosition() };
        return TypedResults.Ok(await approval.ApproveAsync(
            session, id, request, WriteKeys.Read(http.Request, $"ApproveSuggestion:{id}", named),
            $"/api/v1/orgs/{session.TenantId}/work-orders", cancellationToken));
    }

    private static async Task<Ok<SuggestionItem>> RejectSuggestionAsync(
        Guid id, SuggestionRefusal request, HttpContext http, SuggestionApproval approval,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await approval.RejectAsync(
            session, id, request, WriteKeys.Read(http.Request, $"RejectSuggestion:{id}", request),
            $"/api/v1/orgs/{session.TenantId}/suggestions/{id}", cancellationToken));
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
