using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api.Auth;

internal sealed record AccountMailRequest(string Organization, string Email);

internal sealed record ResetPasswordRequest(string Organization, Guid UserId, string Token, string NewPassword);

internal sealed record ConfirmEmailRequest(string Organization, Guid UserId, string Token);

internal static class AccountRecoveryEndpoints
{
    public static void MapAccountRecovery(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/auth").AllowAnonymous().RequireRateLimiting(SignInRateLimit.PolicyName);
        group.MapPost("/password/forgot", RequestResetAsync).WithName("RequestPasswordReset");
        group.MapPost("/password/reset", ResetAsync).WithName("ResetPassword");
        group.MapPost("/email/request-confirmation", RequestConfirmationAsync).WithName("RequestEmailConfirmation");
        group.MapPost("/email/confirm", ConfirmAsync).WithName("ConfirmEmail");
    }

    // The answer is the same whether or not the account exists.
    private static async Task<Accepted> RequestResetAsync(
        AccountMailRequest request, AccountRecoveryService recovery, CancellationToken cancellationToken)
    {
        await recovery.RequestResetAsync(request.Organization, request.Email, cancellationToken);
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Accepted> RequestConfirmationAsync(
        AccountMailRequest request, AccountRecoveryService recovery, CancellationToken cancellationToken)
    {
        await recovery.RequestConfirmationAsync(request.Organization, request.Email, cancellationToken);
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<NoContent> ResetAsync(
        ResetPasswordRequest request, AccountRecoveryService recovery, CancellationToken cancellationToken)
    {
        await recovery.ResetAsync(
            request.Organization, request.UserId, request.Token, request.NewPassword, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> ConfirmAsync(
        ConfirmEmailRequest request, AccountRecoveryService recovery, CancellationToken cancellationToken)
    {
        await recovery.ConfirmEmailAsync(request.Organization, request.UserId, request.Token, cancellationToken);
        return TypedResults.NoContent();
    }
}
