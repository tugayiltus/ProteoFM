using Microsoft.AspNetCore.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>What follows from every change to a password or a second factor.</summary>
public sealed class AccountChanges(SessionService sessions, EventRecorder events)
{
    public const string ChangedEvent = "account.security_changed";
    private const string PasswordField = "newPassword";

    /// <summary>Ends the other sessions, records the change and tells the person by mail.</summary>
    /// <param name="user">The person whose account changed.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="keptSessionId">The session that made the change, or null to end all of them.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    public async Task RecordAsync(User user, string action, Guid? keptSessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var sessionsEnded = await sessions.EndAllOfAsync(user.Id, keptSessionId, cancellationToken);
        events.Audit(action, "user", user.Id, user.Id, new { sessionsEnded });
        events.Publish(ChangedEvent, $"{Guid.CreateVersion7()}", new AccountEvent(user.Id));
    }

    /// <summary>Reports a password that the policy refuses.</summary>
    public static void RequireAccepted(IdentityResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Succeeded)
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed")
            {
                Errors = new Dictionary<string, string[]>
                {
                    [PasswordField] = [.. result.Errors.Select(error => error.Code switch
                    {
                        nameof(IdentityErrorDescriber.PasswordTooShort) => "too_short",
                        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => "too_simple",
                        _ => "not_accepted",
                    })],
                },
            };
        }
    }
}

/// <summary>The content of an event about one account.</summary>
public sealed record AccountEvent(Guid UserId)
{
    public int Schema { get; init; } = 1;
}
