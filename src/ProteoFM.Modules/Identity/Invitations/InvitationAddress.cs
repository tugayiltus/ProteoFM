using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Invitations;

/// <param name="Code">The secret from the link in the text message.</param>
/// <param name="Email">The address that gets the invitation by mail.</param>
public sealed record InvitationReceiver(string Code, string Email);

/// <summary>
/// The first step of a person who was invited by phone: an account needs an email address, so the person names one.
/// The invitation then goes there and is accepted like every other one. The code of the text message opens nothing else.
/// </summary>
public sealed class InvitationAddress(
    ProteoDbContext context, ITenantSession session, UserManager<User> users, EventRecorder events,
    EarlyMailLimit earlyMail, TimeProvider clock)
{
    private const int MostPerDay = 5;

    /// <summary>
    /// The answer does not tell whether the address is invited already or whether a new organization has used up its
    /// messages, because the caller is a stranger.
    /// </summary>
    public async Task GiveAsync(InvitationReceiver input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (InvitationService.FindEmailProblem(input.Email) is { } problem)
        {
            var errors = new Dictionary<string, string[]> { ["email"] = [problem] };
            RejectedException.ThrowIfAny(errors);
        }

        var email = input.Email.Trim();
        var normalized = users.NormalizeEmail(email)!;
        var hash = LinkCode.Hash(input.Code ?? string.Empty);
        var found = await session.LookUpAsync(LookupKey.InvitationPhoneCodeHash(hash), token =>
            context.Invitations.IgnoreQueryFilters().Where(row => row.PhoneCodeHash == hash)
                .Select(row => new { row.TenantId, row.Id }).SingleOrDefaultAsync(token), cancellationToken)
            ?? throw InvitationAcceptance.Invalid();
        await session.ExecuteAsync(new TenantScope(found.TenantId, null), async token =>
        {
            await context.LockTenantAsync(found.TenantId, token);
            var now = clock.GetUtcNow();
            var invitation = await context.Invitations.SingleOrDefaultAsync(
                row => row.Id == found.Id && row.PhoneCodeHash == hash && row.Status == InvitationStatus.Pending
                    && row.ExpiresAt > now, token) ?? throw InvitationAcceptance.Invalid();
            await RequireRoomAsync(invitation.Id, now, token);
            if (await context.Invitations.AnyAsync(
                    row => row.NormalizedEmail == normalized && row.Status == InvitationStatus.Pending
                        && row.Id != invitation.Id, token)
                || !await earlyMail.HasRoomAsync(1, token))
            {
                return false;
            }

            invitation.Email = email;
            invitation.NormalizedEmail = normalized;
            invitation.CodeHash = null;
            invitation.Version++;
            events.Audit(EarlyMailLimit.AddressGiven, "invitation", invitation.Id, actorUserId: null);
            events.Publish(
                InvitationService.MailRequestedEvent, $"{invitation.Id}:{invitation.Version}",
                new InvitationEvent(invitation.Id, invitation.Version));
            await context.SaveOrRejectAsync("version.conflict", token);
            return true;
        }, cancellationToken);
    }

    private async Task RequireRoomAsync(Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var start = now - SmsLimit.Window;
        var given = await context.AuditEvents
            .Where(row => row.Action == EarlyMailLimit.AddressGiven && row.SubjectId == invitationId
                && row.OccurredAt > start)
            .Select(row => row.OccurredAt).ToListAsync(cancellationToken);
        if (given.Exists(time => time > now - SmsLimit.Interval))
        {
            throw PhoneCodes.TooSoon();
        }

        if (given.Count >= MostPerDay)
        {
            throw PhoneCodes.Limited();
        }
    }
}
