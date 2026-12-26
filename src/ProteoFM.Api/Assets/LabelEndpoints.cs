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
        api.MapGet("/labels/{code}", ResolveAssetAsync).WithName("ResolveLabel");
        api.MapGet("/labels/{code}/target", ResolveAsync).WithName("ResolveLabelTarget");
        organization.MapPost("/assets/{id:guid}/labels", CreateForAssetAsync).WithName("CreateAssetLabel");
        organization.MapGet("/assets/{id:guid}/labels/current", ReadCurrentOfAssetAsync).WithName("GetCurrentLabel");
        organization.MapGet("/assets/{id:guid}/labels/current/svg", DrawCurrentOfAssetAsync).WithName("GetCurrentLabelSvg")
            .Produces<string>(contentType: Svg);
        organization.MapPost("/locations/{id:guid}/labels", CreateForLocationAsync).WithName("CreateLocationLabel");
        organization.MapGet("/locations/{id:guid}/labels/current", ReadCurrentOfLocationAsync)
            .WithName("GetCurrentLocationLabel");
        organization.MapGet("/locations/{id:guid}/labels/current/svg", DrawCurrentOfLocationAsync)
            .WithName("GetCurrentLocationLabelSvg").Produces<string>(contentType: Svg);
        organization.MapPost("/labels/{id:guid}/revoke", RevokeAsync).WithName("RevokeLabel").AllowAfterTrial();
    }

    private static string Root(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}";

    /// <summary>For pages from before the labels of locations. They know no other target than an asset.</summary>
    private static async Task<Ok<LabelTarget>> ResolveAssetAsync(
        string code, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        TypedResults.Ok(await labels.ResolveAssetAsync(http.GetSession(), code, cancellationToken));

    private static async Task<Ok<LabelDestination>> ResolveAsync(
        string code, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        TypedResults.Ok(await labels.ResolveAsync(http.GetSession(), code, cancellationToken));

    private static Task<Created<LabelItem>> CreateForAssetAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        CreateAsync(LabelKind.Asset, id, $"{Root(http)}/assets/{id}/labels/current", http, labels, cancellationToken);

    private static Task<Created<LabelItem>> CreateForLocationAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        CreateAsync(
            LabelKind.Location, id, $"{Root(http)}/locations/{id}/labels/current", http, labels, cancellationToken);

    private static async Task<Created<LabelItem>> CreateAsync(
        LabelKind kind, Guid id, string location, HttpContext http, LabelService labels,
        CancellationToken cancellationToken) =>
        TypedResults.Created(location, await labels.CreateAsync(
            http.GetSession(), kind, id, WriteKeys.Read(http.Request, $"Create{kind}Label:{id}", new { id }), location,
            cancellationToken));

    private static Task<Results<Ok<LabelItem>, NoContent>> ReadCurrentOfAssetAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        ReadCurrentAsync(LabelKind.Asset, id, http, labels, cancellationToken);

    private static Task<Results<Ok<LabelItem>, NoContent>> ReadCurrentOfLocationAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        ReadCurrentAsync(LabelKind.Location, id, http, labels, cancellationToken);

    private static async Task<Results<Ok<LabelItem>, NoContent>> ReadCurrentAsync(
        LabelKind kind, Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        await labels.ReadCurrentAsync(http.GetSession(), kind, id, cancellationToken) is { } label
            ? TypedResults.Ok(label)
            : TypedResults.NoContent();

    private static Task<FileContentHttpResult> DrawCurrentOfAssetAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        DrawCurrentAsync(LabelKind.Asset, id, http, labels, cancellationToken);

    private static Task<FileContentHttpResult> DrawCurrentOfLocationAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        DrawCurrentAsync(LabelKind.Location, id, http, labels, cancellationToken);

    /// <summary>A download, so that the drawing never opens as a page of this address.</summary>
    private static async Task<FileContentHttpResult> DrawCurrentAsync(
        LabelKind kind, Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken)
    {
        var drawing = await labels.DrawCurrentAsync(http.GetSession(), kind, id, cancellationToken);
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(Encoding.UTF8.GetBytes(drawing), Svg, "label.svg");
    }

    private static async Task<Ok<LabelItem>> RevokeAsync(
        Guid id, HttpContext http, LabelService labels, CancellationToken cancellationToken) =>
        TypedResults.Ok(await labels.RevokeAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"RevokeLabel:{id}", new { id }), Root(http),
            cancellationToken));
}
