using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.LocationSharing;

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
}
