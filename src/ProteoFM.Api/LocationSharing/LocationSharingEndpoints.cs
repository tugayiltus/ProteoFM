using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.LocationSharing;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.LocationSharing;

/// <summary>Positions that people share during their shift. The person decides, within the policy of the organization.</summary>
internal static class LocationSharingEndpoints
{
    public static void MapLocationSharing(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/location-sharing-policy", ReadPolicyAsync).WithName("GetSharingPolicy");
        organization.MapPut("/location-sharing-policy", PublishPolicyAsync).WithName("PublishSharingPolicy");
        organization.MapDelete("/location-sharing-policy", WithdrawPolicyAsync).WithName("WithdrawSharingPolicy")
            .AllowAfterTrial();
        var own = organization.MapGroup("/profile/location-sharing");
        own.MapGet("", ReadOwnAsync).WithName("GetMySharing");
        own.MapPost("/start", StartAsync).WithName("StartSharing");
        own.MapPost("/pause", PauseAsync).WithName("PauseSharing").AllowAfterTrial();
        own.MapPost("/resume", ResumeAsync).WithName("ResumeSharing");
        own.MapPost("/consent", ConsentAsync).WithName("ConsentToSharing");
        own.MapPost("/stop", StopAsync).WithName("StopSharing").AllowAfterTrial();
        own.MapPost("/points", KeepPointAsync).WithName("SharePosition");
        own.MapGet("/sessions", ListSessionsAsync).WithName("ListMySharingSessions");
        own.MapGet("/sessions/{id:guid}/points", ListPointsAsync).WithName("ListMySharedPositions");
    }

    private static async Task<Ok<SharingPolicyItem>> ReadPolicyAsync(
        HttpContext http, SharingPolicyService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SharingPolicyItem>> PublishPolicyAsync(
        SharingPolicyChange change, HttpContext http, SharingPolicyService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.PublishAsync(http.GetSession(), change, cancellationToken));

    private static async Task<Ok<SharingPolicyItem>> WithdrawPolicyAsync(
        int number, HttpContext http, SharingPolicyService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.WithdrawAsync(http.GetSession(), number, cancellationToken));

    private static async Task<Ok<SharingState>> ReadOwnAsync(
        HttpContext http, SharingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SharingState>> StartAsync(
        SharingStart start, HttpContext http, SharingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.StartAsync(http.GetSession(), start, cancellationToken));

    private static async Task<Ok<SharingState>> PauseAsync(
        HttpContext http, SharingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.PauseAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SharingState>> ResumeAsync(
        HttpContext http, SharingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ResumeAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SharingState>> ConsentAsync(
        SharingConsent consent, HttpContext http, SharingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ConsentAsync(http.GetSession(), consent, cancellationToken));

    private static async Task<Ok<SharingState>> StopAsync(
        HttpContext http, SharingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.StopAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SharingReceipt>> KeepPointAsync(
        Position position, HttpContext http, SharingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.KeepAsync(http.GetSession(), position, cancellationToken));

    private static async Task<Ok<Page<SharingSessionItem>>> ListSessionsAsync(
        HttpContext http, SharingHistory history, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await history.ListSessionsAsync(
            http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<SharingPointItem>>> ListPointsAsync(
        Guid id, HttpContext http, SharingHistory history, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await history.ListPointsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));
}
