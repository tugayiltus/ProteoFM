using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Assets;

namespace ProteoFM.Api.Assets;

internal static class LabelEndpoints
{
    private const string Svg = "image/svg+xml";

    /// <summary>A label does not name its organization, so the code is looked up in the one of the session.</summary>
    public static void MapLabels(this IEndpointRouteBuilder api, IEndpointRouteBuilder organization)
    {
        api.MapGet("/labels/{code}", ResolveAsync).WithName("ResolveLabel");
        organization.MapPost("/assets/{id:guid}/labels", CreateAsync).WithName("CreateAssetLabel");
        organization.MapGet("/assets/{id:guid}/labels/current", ReadCurrentAsync).WithName("GetCurrentLabel");
        organization.MapGet("/assets/{id:guid}/labels/current/svg", DrawCurrentAsync).WithName("GetCurrentLabelSvg")
            .Produces<string>(contentType: Svg);
        organization.MapPost("/labels/{id:guid}/revoke", RevokeAsync).WithName("RevokeLabel").AllowAfterTrial();
    }

    private static string Assets(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/assets";

    private static async Task<Ok<LabelTarget>> ResolveAsync(
        string code, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        TypedResults.Ok(await labels.ResolveAsync(http.GetSession(), code, cancellationToken));

    private static async Task<Created<LabelItem>> CreateAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken)
    {
        var location = $"{Assets(http)}/{id}/labels/current";
        return TypedResults.Created(location, await labels.CreateAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"CreateAssetLabel:{id}", new { id }), location,
            cancellationToken));
    }

    private static async Task<Results<Ok<LabelItem>, NoContent>> ReadCurrentAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        await labels.ReadCurrentAsync(http.GetSession(), id, cancellationToken) is { } label
            ? TypedResults.Ok(label)
            : TypedResults.NoContent();

    /// <summary>A download, so that the drawing never opens as a page of this address.</summary>
    private static async Task<FileContentHttpResult> DrawCurrentAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken)
    {
        var drawing = await labels.DrawCurrentAsync(http.GetSession(), id, cancellationToken);
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(Encoding.UTF8.GetBytes(drawing), Svg, "label.svg");
    }

    private static async Task<Ok<LabelItem>> RevokeAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        TypedResults.Ok(await labels.RevokeAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"RevokeLabel:{id}", new { id }), Assets(http),
            cancellationToken));
}
