using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Vendors;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Phones;

namespace ProteoFM.Api.Profile;

internal static class ProfileEndpoints
{
    private const string Location = "/api/v1/profile";

    public static void MapProfile(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/profile", GetAsync).WithName("GetProfile").OpenForVendors();
        routes.MapPut("/profile", UpdateAsync).WithName("UpdateProfile").OpenForVendors();
        routes.MapPut("/profile/language", ChangeLanguageAsync).WithName("ChangeLanguage").OpenForVendors();
        routes.MapGet("/profile/phone", GetPhoneAsync).WithName("GetPhone").OpenForVendors();
        routes.MapPut("/profile/phone", ChangePhoneAsync).WithName("ChangePhone").OpenForVendors();
        routes.MapPost("/profile/phone/confirm", ConfirmPhoneAsync).WithName("ConfirmPhone").OpenForVendors();
        routes.MapDelete("/profile/phone", RemovePhoneAsync).WithName("RemovePhone").OpenForVendors();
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

    private static async Task<Ok<PhoneState>> GetPhoneAsync(
        HttpContext http, PhoneService phones, CancellationToken cancellationToken) =>
        TypedResults.Ok(await phones.ReadAsync(http.GetSession(), cancellationToken));

    // Without an Idempotency-Key, because that would keep a hash of the number. A repeat is refused as too soon.
    private static async Task<Ok<PhoneState>> ChangePhoneAsync(
        PhoneChange change, HttpContext http, PhoneService phones, CancellationToken cancellationToken) =>
        TypedResults.Ok(await phones.ChangeAsync(http.GetSession(), change, cancellationToken));

    private static async Task<Ok<PhoneState>> ConfirmPhoneAsync(
        PhoneConfirmation confirmation, HttpContext http, PhoneService phones, CancellationToken cancellationToken) =>
        TypedResults.Ok(await phones.ConfirmAsync(http.GetSession(), confirmation, cancellationToken));

    private static async Task<Ok<PhoneState>> RemovePhoneAsync(
        HttpContext http, PhoneService phones, CancellationToken cancellationToken) =>
        TypedResults.Ok(await phones.RemoveAsync(http.GetSession(), cancellationToken));
}
