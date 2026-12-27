using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api.Members;

/// <summary>How the signed-in person wants to see dates.</summary>
internal static class UserPreferenceEndpoints
{
    public static void MapUserPreferences(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/user-preferences", ReadAsync).WithName("GetUserPreferences");
        organization.MapPut("/user-preferences", UpdateAsync).WithName("UpdateUserPreferences").AllowAfterTrial();
    }

    private static async Task<Ok<UserPreferences>> ReadAsync(
        HttpContext http, UserPreferenceService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<UserPreferences>> UpdateAsync(
        UserPreferences preferences, HttpContext http, UserPreferenceService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdateAsync(http.GetSession(), preferences, cancellationToken));
}
