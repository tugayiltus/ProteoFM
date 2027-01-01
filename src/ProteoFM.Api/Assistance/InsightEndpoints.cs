using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Assistance;

namespace ProteoFM.Api.Assistance;

/// <summary>Possible explanations of data that the person can see. A person decides whether one becomes a note (ADR-0085).</summary>
internal static class InsightEndpoints
{
    public static void MapInsights(this IEndpointRouteBuilder organization)
    {
        var insights = organization.MapGroup("/insights");
        insights.MapPost("/preview", PreviewAsync).WithName("PreviewInsight");
        insights.MapPost("", StartAsync).WithName("StartInsight");
        insights.MapGet("/offer", ReadOfferAsync).WithName("GetInsightOffer");
        insights.MapGet("/notes", ListNotesAsync).WithName("ListInsightNotes");
        insights.MapGet("/{id:guid}", ReadAsync).WithName("GetInsight");
        insights.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateInsight");
        insights.MapPost("/{id:guid}/accept", AcceptAsync).WithName("AcceptInsight");
        insights.MapPost("/{id:guid}/reject", RejectAsync).WithName("RejectInsight");
    }

    private static async Task<Ok<InsightPreview>> PreviewAsync(
        InsightOrder request, HttpContext http, InsightService insights, CancellationToken cancellationToken) =>
        TypedResults.Ok(await insights.PreviewAsync(http.GetSession(), request, cancellationToken));

    private static async Task<Created<InsightItem>> StartAsync(
        NewInsight request, HttpContext http, InsightService insights, CancellationToken cancellationToken)
    {
        var collection = CollectionOf(http);
        var created = await insights.StartAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "StartInsight", request), collection, cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<InsightOffer>> ReadOfferAsync(
        HttpContext http, InsightService insights, CancellationToken cancellationToken) =>
        TypedResults.Ok(await insights.ReadOfferAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<IReadOnlyList<InsightNote>>> ListNotesAsync(
        HttpContext http, InsightService insights, CancellationToken cancellationToken, Guid? meterId = null,
        Guid? inspectionId = null, string? reportId = null) =>
        TypedResults.Ok(await insights.ListNotesAsync(
            http.GetSession(), meterId, inspectionId, reportId, cancellationToken));

    private static async Task<Ok<InsightItem>> ReadAsync(
        Guid id, HttpContext http, InsightService insights, CancellationToken cancellationToken) =>
        TypedResults.Ok(await insights.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<InsightItem>> UpdateAsync(
        Guid id, InsightChange request, HttpContext http, InsightService insights, CancellationToken cancellationToken) =>
        TypedResults.Ok(await insights.UpdateAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"UpdateInsight:{id}", request),
            $"{CollectionOf(http)}/{id}", cancellationToken));

    private static async Task<Ok<InsightItem>> AcceptAsync(
        Guid id, InsightConsent request, HttpContext http, InsightService insights, CancellationToken cancellationToken) =>
        TypedResults.Ok(await insights.AcceptAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"AcceptInsight:{id}", request),
            $"{CollectionOf(http)}/{id}", cancellationToken));

    private static async Task<Ok<InsightItem>> RejectAsync(
        Guid id, InsightRefusalReason request, HttpContext http, InsightService insights,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await insights.RejectAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"RejectInsight:{id}", request),
            $"{CollectionOf(http)}/{id}", cancellationToken));

    private static string CollectionOf(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/insights";
}
