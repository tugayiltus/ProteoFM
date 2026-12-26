using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Phones;

namespace ProteoFM.Modules.Onboarding;

/// <summary>
/// Limits the messages to unconfirmed addresses and numbers of an organization that a person has just opened, so that nobody opens
/// one to write to strangers. Every such message leaves an audit row, and these rows are what counts: they stay when
/// an invitation or a proof is deleted.
/// </summary>
public sealed class EarlyMailLimit(ProteoDbContext context, IOptions<OnboardingOptions> options, TimeProvider clock)
{
    internal const string InvitationCreated = "invitation.created";
    internal const string InvitationResent = "invitation.resent";
    internal const string AddressGiven = "invitation.address_given";
    internal const string ProofRequested = "join.proof_requested";

    /// <summary>The caller holds the lock of the organization, which keeps two requests apart.</summary>
    /// <param name="count">The number of messages that the caller wants to send.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    internal async Task<bool> HasRoomAsync(int count, CancellationToken cancellationToken)
    {
        var limits = options.Value;
        var youngest = clock.GetUtcNow() - TimeSpan.FromDays(limits.EarlyDays);
        return !await context.OnboardingAttempts.AnyAsync(row => row.CreatedAt > youngest, cancellationToken)
            || await context.AuditEvents.CountAsync(
                row => row.Action == InvitationCreated || row.Action == InvitationResent
                    || row.Action == ProofRequested || row.Action == AddressGiven
                    || row.Action == SmsLimit.CodeRequested,
                cancellationToken) + count <= limits.MostEarlyMessages;
    }
}
