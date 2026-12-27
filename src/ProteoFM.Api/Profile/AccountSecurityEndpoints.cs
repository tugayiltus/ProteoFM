using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Vendors;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api.Profile;

internal sealed record ChangePasswordRequest(
    string CurrentPassword, string NewPassword, string? Code, string? RecoveryCode);

internal sealed record EnableMfaRequest(string Code);

internal sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

internal static class AccountSecurityEndpoints
{
    public static void MapAccountSecurity(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/profile");
        group.MapGet("/security", ReadAsync).WithName("GetAccountSecurity").OpenForVendors();
        group.MapPut("/password", ChangePasswordAsync).WithName("ChangePassword").OpenForVendors();
        group.MapPost("/mfa/setup", SetUpAsync).WithName("SetUpMfa").OpenForVendors();
        group.MapPost("/mfa/enable", EnableAsync).WithName("EnableMfa").OpenForVendors();
        group.MapPost("/mfa/disable", DisableAsync).WithName("DisableMfa").OpenForVendors();
        group.MapPost("/mfa/recovery-codes", ReplaceCodesAsync).WithName("ReplaceRecoveryCodes").OpenForVendors();
    }

    private static async Task<Ok<AccountSecurity>> ReadAsync(
        HttpContext http, AccountSecurityService security, CancellationToken cancellationToken) =>
        TypedResults.Ok(await security.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<NoContent> ChangePasswordAsync(
        ChangePasswordRequest request, HttpContext http, AccountSecurityService security,
        CancellationToken cancellationToken)
    {
        await security.ChangePasswordAsync(
            http.GetSession(), new Credentials(request.CurrentPassword, request.Code, request.RecoveryCode),
            request.NewPassword, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<MfaSetup>> SetUpAsync(
        Credentials credentials, HttpContext http, AccountSecurityService security,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await security.SetUpMfaAsync(http.GetSession(), credentials, cancellationToken));

    private static async Task<Ok<RecoveryCodesResponse>> EnableAsync(
        EnableMfaRequest request, HttpContext http, AccountSecurityService security,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(new RecoveryCodesResponse(
            await security.EnableMfaAsync(http.GetSession(), request.Code, cancellationToken)));

    private static async Task<NoContent> DisableAsync(
        Credentials credentials, HttpContext http, AccountSecurityService security,
        CancellationToken cancellationToken)
    {
        await security.DisableMfaAsync(http.GetSession(), credentials, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<RecoveryCodesResponse>> ReplaceCodesAsync(
        Credentials credentials, HttpContext http, AccountSecurityService security,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(new RecoveryCodesResponse(
            await security.ReplaceRecoveryCodesAsync(http.GetSession(), credentials, cancellationToken)));
}
