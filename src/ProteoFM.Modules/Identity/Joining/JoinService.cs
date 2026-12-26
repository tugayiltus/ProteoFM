using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Joining;

/// <param name="Code">The secret from the link or from the message.</param>
public sealed record JoinCode(string Code);

/// <param name="Organization">The name of the organization.</param>
/// <param name="Facility">The name of the site.</param>
/// <param name="HasAccount">Whether the proven address has an account. Null for a code that proves no address.</param>
/// <param name="OffersPhone">Whether a guest may confirm a phone number too.</param>
public sealed record JoinPreview(string Organization, string Facility, bool? HasAccount, bool OffersPhone);

/// <param name="Code">The secret from the link.</param>
/// <param name="Email">The address that the message goes to.</param>
/// <param name="Language">The language of the page. Null means that of the organization.</param>
public sealed record JoinAccount(string Code, string Email, string? Language = null);

/// <param name="Code">The secret from the message, or from the link for a person who is signed in.</param>
/// <param name="DisplayName">The name of a person without an account.</param>
/// <param name="Password">The password of a person without an account. An existing account keeps its own.</param>
/// <param name="Language">The choice of a person without an account. An existing account keeps its own.</param>
/// <param name="Phone">A phone number of a guest, or null. The administrators see it with the request.</param>
/// <param name="PhoneCode">The code that went to the number.</param>
public sealed record JoinApplication(
    string Code, string? DisplayName, string? Password, string? Language = null, string? Phone = null,
    string? PhoneCode = null);

/// <param name="Code">The secret from the message that proved the address.</param>
/// <param name="Phone">The number with its country, in any usual spelling.</param>
/// <param name="Language">The language of the page. Null means that of the organization.</param>
public sealed record JoinPhone(string Code, string Phone, string? Language = null);

/// <summary>Asks the worker to write the message. A proof that was replaced meanwhile gets none.</summary>
/// <param name="ProofId">The proof.</param>
/// <param name="Language">The language of the message. Null means that of the organization.</param>
public sealed record JoinProofEvent(Guid ProofId, string? Language = null);

/// <summary>
/// The part of joining that needs no membership: look at a link, prove an address and file the request.
/// Every unusable code gets the same answer.
/// </summary>
public sealed class JoinService(
    ProteoDbContext context, ITenantSession session, UserManager<User> users, NewAccounts accounts,
    EventRecorder events, EarlyMailLimit earlyMail, PhoneCodes phoneCodes, SmsLimit smsLimit, TimeProvider clock)
{
    public const string ProofRequestedEvent = "join.proof_requested";

    public async Task<JoinPreview> PreviewAsync(string? code, CancellationToken cancellationToken)
    {
        var found = await FindAsync(code, cancellationToken);
        return await session.ExecuteAsync(new TenantScope(found.TenantId, null), async token =>
        {
            var link = await ReadOpenLinkAsync(found, token);
            var organization = await context.Tenants.Select(row => row.Name).SingleAsync(token);
            var facility = await context.Facilities.Where(row => row.Id == link.FacilityId).Select(row => row.Name)
                .SingleAsync(token);
            return new JoinPreview(
                organization, facility, found.ProofId is null ? null : found.AccountId is not null, smsLimit.IsOn);
        }, cancellationToken);
    }

    /// <summary>
    /// Mails a link that proves the address. The answer never tells whether a message goes out, so nobody learns
    /// who asked before or whether a new organization has used up its messages. Its administrators see the second.
    /// </summary>
    public async Task RequestProofAsync(JoinAccount input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var found = await FindAsync(input.Code, cancellationToken);
        if (found.ProofId is not null)
        {
            throw Invalid();
        }

        await session.ExecuteAsync(new TenantScope(found.TenantId, null), async token =>
        {
            await context.LockTenantAsync(found.TenantId, token);
            var link = await ReadOpenLinkAsync(found, token);
            var email = ReadAddress(input);
            var normalized = users.NormalizeEmail(email)!;
            var now = clock.GetUtcNow();
            var quietSince = now - JoinProof.MailInterval;
            if (await context.JoinProofs.AnyAsync(
                row => row.NormalizedEmail == normalized && row.CreatedAt > quietSince, token))
            {
                return false;
            }

            if (!await earlyMail.HasRoomAsync(1, token))
            {
                return false;
            }

            await context.JoinProofs.Where(row => row.NormalizedEmail == normalized || row.ExpiresAt <= now)
                .ExecuteDeleteAsync(token);
            var proof = new JoinProof
            {
                Id = Guid.CreateVersion7(),
                TenantId = found.TenantId,
                JoinLinkId = link.Id,
                Email = email,
                NormalizedEmail = normalized,
                CreatedAt = now,
                ExpiresAt = now + JoinProof.Lifetime,
            };
            context.Add(proof);
            events.Audit(EarlyMailLimit.ProofRequested, "join_link", link.Id, actorUserId: null);
            events.Publish(ProofRequestedEvent, $"{proof.Id}", new JoinProofEvent(proof.Id, input.Language));
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Sends a code to the number of a guest whose address is proven. The answer tells about the own requests only, not
    /// about those of others for the same number, link or organization.
    /// </summary>
    public async Task RequestPhoneCodeAsync(JoinPhone input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        phoneCodes.RequireOn();
        var phone = PhoneNumbers.Read("phone", input.Phone);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalLanguage("language", input.Language);
        RejectedException.ThrowIfAny(errors);
        var found = await FindAsync(input.Code, cancellationToken);
        if (found.ProofId is null)
        {
            throw Invalid();
        }

        await session.ExecuteAsync(new TenantScope(found.TenantId, null), async token =>
        {
            await context.LockTenantAsync(found.TenantId, token);
            await ReadOpenLinkAsync(found, token);
            var result = await phoneCodes.RequestAsync(found.TenantId, SubjectOf(found), phone, input.Language, token);
            if (result == PhoneCodeResult.TooSoon)
            {
                throw PhoneCodes.TooSoon();
            }

            if (result == PhoneCodeResult.TooOften)
            {
                throw PhoneCodes.Limited();
            }

            // Also when a limit of others held the message back. The next answer is then the same as after a message.
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    /// <summary>A proven address names the person. Without one, the session does.</summary>
    public async Task ApplyAsync(JoinApplication input, ActiveSession? active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var found = await FindAsync(input.Code, cancellationToken);
        var isProven = found.ProofId is not null;
        if (!isProven)
        {
            active?.RequireVouchedFor(found.TenantId);
        }

        var phone = string.IsNullOrWhiteSpace(input.Phone) ? null : PhoneNumbers.Read("phone", input.Phone);
        if (phone is not null && !isProven)
        {
            throw Invalid();
        }

        var known = isProven ? found.AccountId : active?.UserId;
        var userId = known ?? Guid.CreateVersion7();
        var isFiled = await session.ExecuteAsync(new TenantScope(found.TenantId, userId), async token =>
        {
            await context.LockTenantAsync(found.TenantId, token);
            var link = await ReadOpenLinkAsync(found, token);
            if (!isProven && active is null)
            {
                throw new RejectedException(RejectionKind.Conflict, "join.address_required");
            }

            if (phone is not null
                && !await phoneCodes.ConfirmAsync(SubjectOf(found), phone, input.PhoneCode, token))
            {
                // The wrong code has to count, so this transaction ends well and the refusal comes after it.
                await context.SaveChangesAsync(token);
                return false;
            }

            var person = known is null
                ? await CreateAccountAsync(userId, found, input, phone, token)
                : await context.Users.AsNoTracking().SingleAsync(row => row.Id == userId, token);
            await RequireNewcomerAsync(userId, token);
            if (isProven)
            {
                await context.JoinProofs.Where(row => row.Id == found.ProofId).ExecuteDeleteAsync(token);
            }

            var request = new JoinRequest
            {
                Id = Guid.CreateVersion7(),
                TenantId = found.TenantId,
                JoinLinkId = link.Id,
                UserId = userId,
                FacilityId = link.FacilityId,
                Role = link.Role,
                Email = person.Email!,
                DisplayName = person.DisplayName,
                Phone = phone,
                CreatedAt = clock.GetUtcNow(),
            };
            link.Uses++;
            context.Add(request);
            events.Audit("join_request.filed", "join_request", request.Id, userId, new { JoinLinkId = link.Id });
            await context.SaveForOpenAccountAsync("join.closed", token);
            return true;
        }, cancellationToken);
        if (!isFiled)
        {
            throw PhoneCodes.Invalid();
        }
    }

    /// <summary>The address and not the proof, because each new mail makes a new proof.</summary>
    private static PhoneSubject SubjectOf(FoundCode found) =>
        new(PhoneCode.SubjectOf(found.TenantId, found.NormalizedEmail!), found.ProofId, found.LinkId);

    private static RejectedException Invalid() => new(RejectionKind.Invalid, "join.invalid");

    private static string ReadAddress(JoinAccount input)
    {
        var email = input.Email?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("email", email, Lengths.Email);
        if (errors.Count == 0 && !(MailAddress.TryCreate(email, out var parsed) && parsed.Address == email))
        {
            errors["email"] = ["not_supported"];
        }

        errors.CheckOptionalLanguage("language", input.Language);
        RejectedException.ThrowIfAny(errors);
        return email;
    }

    private Task<FoundCode> FindAsync(string? code, CancellationToken cancellationToken)
    {
        var hash = LinkCode.Hash(code ?? string.Empty);
        return session.LookUpAsync(LookupKey.JoinCodeHash(hash), async token =>
            await context.JoinLinks.IgnoreQueryFilters().Where(row => row.CodeHash == hash)
                .Select(row => new FoundCode(row.TenantId, row.Id, null, null, null)).SingleOrDefaultAsync(token)
            ?? await context.JoinProofs.IgnoreQueryFilters().Where(row => row.CodeHash == hash)
                .Select(row => new FoundCode(
                    row.TenantId, row.JoinLinkId, row.Id, row.NormalizedEmail,
                    context.Users.Where(user => user.NormalizedUserName == row.NormalizedEmail)
                        .Select(user => (Guid?)user.Id).SingleOrDefault()))
                .SingleOrDefaultAsync(token)
            ?? throw Invalid(), cancellationToken);
    }

    /// <summary>Checks everything again inside the organization, after the lock when the caller holds one.</summary>
    private async Task<JoinLink> ReadOpenLinkAsync(FoundCode found, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (found.ProofId is { } proofId
            && !await context.JoinProofs.AnyAsync(row => row.Id == proofId && row.ExpiresAt > now, cancellationToken))
        {
            throw Invalid();
        }

        return await context.JoinLinks.SingleOrDefaultAsync(
            row => row.Id == found.LinkId && row.RevokedAt == null && row.ExpiresAt > now && row.Uses < row.MaxUses
                && context.Facilities.Any(site => site.Id == row.FacilityId && site.IsActive), cancellationToken)
            ?? throw Invalid();
    }

    private async Task<User> CreateAccountAsync(
        Guid userId, FoundCode found, JoinApplication input, string? phone, CancellationToken cancellationToken)
    {
        var email = await context.JoinProofs.Where(row => row.Id == found.ProofId).Select(row => row.Email)
            .SingleAsync(cancellationToken);
        return await accounts.CreateAsync(
            userId, email, input.DisplayName, input.Password, "version.conflict", input.Language, phone);
    }

    private async Task RequireNewcomerAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await context.Memberships.AnyAsync(row => row.UserId == userId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "join.already_member");
        }

        if (await context.JoinRequests.AnyAsync(
            row => row.UserId == userId && row.Status == JoinRequestStatus.Pending, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "join.pending");
        }
    }

    private sealed record FoundCode(
        Guid TenantId, Guid LinkId, Guid? ProofId, string? NormalizedEmail, Guid? AccountId);
}
