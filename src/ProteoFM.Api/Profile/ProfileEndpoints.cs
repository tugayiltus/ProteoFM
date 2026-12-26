using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api.Profile;

internal static class ProfileEndpoints
{
    private const string Location = "/api/v1/profile";

    public static void MapProfile(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/profile", GetAsync).WithName("GetProfile");
        routes.MapPut("/profile", UpdateAsync).WithName("UpdateProfile");
        routes.MapPut("/profile/language", ChangeLanguageAsync).WithName("ChangeLanguage");
    }

    private static async Task<Ok<Modules.Identity.Profile>> GetAsync(
        HttpContext http, ProfileService profiles, CancellationToken cancellationToken) =>
        TypedResults.Ok(await profiles.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<Modules.Identity.Profile>> UpdateAsync(
        ProfileChange change, HttpContext http, ProfileService profiles, CancellationToken cancellationToken) =>
        TypedResults.Ok(await profiles.UpdateAsync(
            http.GetSession(), change, WriteKeys.Read(http.Request, "UpdateProfile", change), Location,
            cancellationToken));

    private static async Task<Ok<Modules.Identity.Profile>> ChangeLanguageAsync(
        LanguageChange change, HttpContext http, ProfileService profiles, CancellationToken cancellationToken) =>
        TypedResults.Ok(await profiles.ChangeLanguageAsync(http.GetSession(), change, cancellationToken));
}
