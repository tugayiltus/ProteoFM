using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Identity;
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
        own.MapGet("/looks", ListLooksAsync).WithName("ListMySharingLooks");
        organization.MapGet("/dispatch/live", ReadBoardAsync).WithName("GetLiveBoard");
        organization.MapGet("/dispatch/live/stream", FollowAsync).WithName("FollowLiveBoard");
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

    private static async Task<Ok<Page<SharingLookItem>>> ListLooksAsync(
        HttpContext http, SharingHistory history, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await history.ListLooksAsync(
            http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<LiveBoard>> ReadBoardAsync(
        Guid facilityId, HttpContext http, SharingBoard board, CancellationToken cancellationToken) =>
        TypedResults.Ok(await board.ReadAsync(http.GetSession(), facilityId, cancellationToken));

    /// <summary>Stays open as server-sent events. The end of the server ends it too, so a restart waits for nobody.</summary>
    private static async Task<ServerSentEventsResult<SharingSignal>> FollowAsync(
        Guid facilityId, HttpContext http, LiveSharing live, LiveConnections connections,
        IHostApplicationLifetime lifetime, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        await live.RequireAsync(session, facilityId, cancellationToken);
        http.Response.RegisterForDispose(connections.Enter(session, "sharing.too_many_connections"));
        var end = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.ApplicationStopping);
        http.Response.RegisterForDispose(end);
        return TypedResults.ServerSentEvents(live.FollowAsync(session, facilityId, end.Token));
    }
}
