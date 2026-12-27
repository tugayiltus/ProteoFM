using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Invitations;

/// <param name="Email">Empty for an invitation by phone whose person has not named an address yet.</param>
/// <param name="InvitedBy">The name of the person who answers for the invitation.</param>
public sealed record InvitationItem(
    Guid Id, string Email, InvitationStatus Status, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    string InvitedBy, int Version, IReadOnlyList<Grant> Grants, string? Phone);

/// <param name="ByPhone">Whether this installation can send text messages.</param>
public sealed record InvitationOptions(bool ByPhone);

/// <param name="Search">A part of the email address or of the phone number.</param>
/// <param name="Status">Only invitations in this state.</param>
public sealed record InvitationFilter(string? Search, InvitationStatus? Status);

/// <param name="Email">The address, or an empty text for an invitation by phone.</param>
/// <param name="Grants">The roles that the person gets by accepting.</param>
/// <param name="Phone">The number with its country instead of an address.</param>
public sealed record NewInvitation(string Email, IReadOnlyList<Grant> Grants, string? Phone = null);

/// <summary>Asks the worker to write the message. An older version of the invitation gets no message.</summary>
public sealed record InvitationEvent(Guid InvitationId, int Version);

/// <summary>Invites people, sends an invitation again and takes it back.</summary>
public sealed class InvitationService(
    ProteoDbContext context, OrganizationAccess access, UserManager<User> users, IdempotencyGuard idempotency,
    EventRecorder events, EarlyMailLimit earlyMail, SmsLimit smsLimit, TimeProvider clock)
{
    public const string MailRequestedEvent = "invitation.mail_requested";
    public const string SmsRequestedEvent = "invitation.sms_requested";
    private const string Subject = "invitation";
    internal const string PendingCode = "invitation.pending";

    public Task<Page<InvitationItem>> ListAsync(
        ActiveSession active, InvitationFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (scope, token) =>
        {
            var rows = Apply(filter, scope);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<InvitationItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>What the form for a new invitation may offer.</summary>
    public Task<InvitationOptions> ReadOptionsAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.AssignRoles, (_, _) => Task.FromResult(new InvitationOptions(smsLimit.IsOn)),
            cancellationToken);

    public Task<InvitationItem> CreateAsync(
        ActiveSession active, NewInvitation input, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        Validate(input);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var added = await AddAsync(active, [(Guid.CreateVersion7(), input)], token);
            return await SaveAsync(added[0], key, collection, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Invites people with the rules of a single invitation, inside the work of the caller, who also saves. The rights
    /// are read again after the lock.
    /// </summary>
    internal async Task<List<Invitation>> AddAsync(
        ActiveSession active, IReadOnlyList<(Guid Id, NewInvitation Input)> items, CancellationToken cancellationToken)
    {
        var people = items.Select(item => (item.Id, Input: Validate(item.Input))).ToList();
        var scope = await access.LockAsync(active, Permission.AssignRoles, cancellationToken);
        var allGrants = people.SelectMany(person => person.Input.Grants).ToHashSet();
        if (!allGrants.All(scope.Covers))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }

        await access.RequireHeldAsync(active, allGrants, cancellationToken);
        await context.RequireActiveFacilitiesAsync(allGrants, cancellationToken);
        string[] emails = [.. people.Select(person => person.Input.Email).OfType<string>()];
        if ((await FindMembersAsync(emails, cancellationToken)).Count > 0)
        {
            throw new RejectedException(RejectionKind.Conflict, "invitation.already_member");
        }

        var membershipId = await ReadMembershipAsync(active, cancellationToken);
        var now = clock.GetUtcNow();
        await RequireEarlyQuotaAsync(people.Count, cancellationToken);
        var added = new List<Invitation>();
        foreach (var (id, (email, phone, grants)) in people)
        {
            var invitation = new Invitation
            {
                Id = id,
                TenantId = active.TenantId,
                Email = email,
                NormalizedEmail = email is null ? null : Normalize(email),
                Phone = phone,
                InvitedByMembershipId = membershipId,
                CreatedAt = now,
                ExpiresAt = now + Invitation.Lifetime,
            };
            context.Add(invitation);
            context.AddRange(grants.Select(grant => new InvitationGrant
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                InvitationId = id,
                FacilityId = grant.FacilityId,
                Role = grant.Role,
            }));
            if (phone is not null && await context.Invitations.AnyAsync(
                row => row.Phone == phone && row.Status == InvitationStatus.Pending, cancellationToken))
            {
                throw new RejectedException(RejectionKind.Conflict, "invitation.pending");
            }

            await RequestMessageAsync(invitation, active.UserId, cancellationToken);

            // The address or number is personal data, so the audit row names the invitation only.
            events.Audit(EarlyMailLimit.InvitationCreated, Subject, id, active.UserId, new { Grants = grants });
            added.Add(invitation);
        }

        return added;
    }

    /// <summary>
    /// Invites a person of a vendor by mail, inside the work of the caller, who holds the organization, has checked the
    /// right and also saves.
    /// </summary>
    internal async Task<Invitation> AddForVendorAsync(
        ActiveSession active, Guid vendorId, string? address, DateTimeOffset validUntil,
        CancellationToken cancellationToken)
    {
        var email = address?.Trim() ?? string.Empty;
        RejectedException.ThrowIfAny(CheckEmail(email));
        if ((await FindMembersAsync([email], cancellationToken)).Count > 0)
        {
            throw new RejectedException(RejectionKind.Conflict, "invitation.already_member");
        }

        await RequireEarlyQuotaAsync(1, cancellationToken);
        var now = clock.GetUtcNow();
        var latest = now + Invitation.Lifetime;
        var invitation = new Invitation
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            Email = email,
            NormalizedEmail = Normalize(email),
            InvitedByMembershipId = await ReadMembershipAsync(active, cancellationToken),
            CreatedAt = now,
            ExpiresAt = validUntil < latest ? validUntil : latest,
            VendorId = vendorId,
        };
        context.Add(invitation);
        await RequestMessageAsync(invitation, active.UserId, cancellationToken);
        events.Audit(EarlyMailLimit.InvitationCreated, Subject, invitation.Id, active.UserId, new { vendorId });
        return invitation;
    }

    /// <summary>
    /// Sends a new code to a person of a vendor, inside the work of the caller. The code before stops working at once.
    /// </summary>
    internal async Task ResendForVendorAsync(
        ActiveSession active, Guid id, DateTimeOffset validUntil, CancellationToken cancellationToken)
    {
        var invitation = await context.Invitations.SingleAsync(row => row.Id == id, cancellationToken);
        if (invitation.Status != InvitationStatus.Pending)
        {
            throw new RejectedException(RejectionKind.Conflict, "invitation.closed");
        }

        await RequireEarlyQuotaAsync(1, cancellationToken);
        var latest = clock.GetUtcNow() + Invitation.Lifetime;
        invitation.CodeHash = null;
        invitation.ExpiresAt = validUntil < latest ? validUntil : latest;
        invitation.InvitedByMembershipId = await ReadMembershipAsync(active, cancellationToken);
        invitation.Version++;
        await RequestMessageAsync(invitation, active.UserId, cancellationToken);
        events.Audit(EarlyMailLimit.InvitationResent, Subject, id, active.UserId);
    }

    /// <summary>Takes an invitation of a vendor back, inside the work of the caller. One that was answered stays as it is.</summary>
    internal async Task RevokeForVendorAsync(Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        var invitation = await context.Invitations.SingleAsync(row => row.Id == id, cancellationToken);
        if (invitation.Status == InvitationStatus.Pending)
        {
            invitation.Version++;
            Revoke(invitation, actorId);
        }
    }

    /// <summary>The form in which two spellings of one address are the same.</summary>
    internal string Normalize(string email) => users.NormalizeEmail(email)!;

    /// <returns>The normalized addresses and names of the members that one of the addresses belongs to.</returns>
    internal async Task<HashSet<string>> FindMembersAsync(
        IReadOnlyCollection<string> emails, CancellationToken cancellationToken)
    {
        var normalized = emails.Select(Normalize).ToArray();
        var same = emails.Select(SearchPattern.Exactly).ToArray();
        var found = await context.MemberProfiles
            .Where(row => normalized.Contains(row.NormalizedUserName)
                || same.Any(pattern => EF.Functions.ILike(row.Email!, pattern)))
            .Select(row => new { row.NormalizedUserName, row.Email }).ToListAsync(cancellationToken);
        return [.. found.SelectMany(row => new[] { row.NormalizedUserName, row.Email is { } email ? Normalize(email) : null })
            .OfType<string>()];
    }

    /// <summary>Why nobody can be invited at this address, or null.</summary>
    internal static string? FindEmailProblem(string? email)
    {
        var errors = CheckEmail(email?.Trim() ?? string.Empty);
        return errors.Count == 0 ? null : errors["email"][0];
    }

    public Task<InvitationItem> RevokeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        ChangeAsync(active, id, version, key, collection, (invitation, _) =>
        {
            Revoke(invitation, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>
    /// Sends a new code for another full period. The code before stops working at once. A person who was invited by phone
    /// names the email address again.
    /// </summary>
    public Task<InvitationItem> ResendAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        ChangeAsync(active, id, version, key, collection, async (invitation, token) =>
        {
            var grants = await context.ReadGrantsOfAsync(id, token);
            await access.RequireHeldAsync(active, grants, token);
            if (!await context.HaveActiveFacilitiesAsync(grants, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "invitation.facility_inactive");
            }

            await RequireEarlyQuotaAsync(1, token);
            invitation.CodeHash = null;
            invitation.ExpiresAt = clock.GetUtcNow() + Invitation.Lifetime;
            invitation.InvitedByMembershipId = await ReadMembershipAsync(active, token);
            await RequestMessageAsync(invitation, active.UserId, token);
            events.Audit(EarlyMailLimit.InvitationResent, Subject, id, active.UserId);
        }, cancellationToken);

    private void Revoke(Invitation invitation, Guid actorId)
    {
        invitation.Status = InvitationStatus.Revoked;
        invitation.CodeHash = null;
        invitation.PhoneCodeHash = null;
        events.Audit("invitation.revoked", Subject, invitation.Id, actorId);
    }

    private async Task RequireEarlyQuotaAsync(int count, CancellationToken cancellationToken)
    {
        if (!await earlyMail.HasRoomAsync(count, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "invitation.early_limit");
        }
    }

    private (string? Email, string? Phone, HashSet<Grant> Grants) Validate(NewInvitation input)
    {
        var email = input.Email?.Trim() ?? string.Empty;
        var isByPhone = !string.IsNullOrWhiteSpace(input.Phone);
        var phone = isByPhone ? PhoneNumbers.Normalize(input.Phone) : null;
        var errors = isByPhone ? [] : CheckEmail(email);
        if (isByPhone && (phone is null || email.Length > 0))
        {
            errors["phone"] = [phone is null ? PhoneNumbers.NoNumber : "not_supported"];
        }

        if (input.Grants is { Count: 0 })
        {
            errors["grants"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
        if (isByPhone && !smsLimit.IsOn)
        {
            throw PhoneCodes.Unavailable();
        }

        return (isByPhone ? null : email, phone, GrantRules.Validate(input.Grants));
    }

    private static Dictionary<string, string[]> CheckEmail(string email)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("email", email, Lengths.Email);
        if (errors.Count == 0 && !(MailAddress.TryCreate(email, out var parsed) && parsed.Address == email))
        {
            errors["email"] = ["not_supported"];
        }

        return errors;
    }

    private Task<InvitationItem> ChangeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        Func<Invitation, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.AssignRoles, token);
            var invitation = await Visible(scope).SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "invitation.not_found");
            if (invitation.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (invitation.Status != InvitationStatus.Pending)
            {
                throw new RejectedException(RejectionKind.Conflict, "invitation.closed");
            }

            invitation.Version++;
            await change(invitation, token);
            return await SaveAsync(invitation, key, collection, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Shows a site administrator no invitation that also reaches beyond the own sites. Those of vendors stand with the
    /// vendor (ADR-0063).
    /// </summary>
    private IQueryable<Invitation> Visible(AccessScope scope) => scope.FacilityIds is { } facilities
        ? context.Invitations.Where(row => row.VendorId == null && !context.InvitationGrants.Any(grant =>
            grant.InvitationId == row.Id
            && (grant.FacilityId == null || !facilities.Contains(grant.FacilityId.Value))))
        : context.Invitations.Where(row => row.VendorId == null);

    private IQueryable<Invitation> Apply(InvitationFilter filter, AccessScope scope)
    {
        var rows = Visible(scope).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = SearchPattern.Containing(filter.Search);
            rows = rows.Where(row =>
                EF.Functions.ILike(row.Email!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                || EF.Functions.ILike(row.Phone!, pattern, SearchPattern.Escape));
        }

        var now = clock.GetUtcNow();
        return filter.Status switch
        {
            null => rows,
            InvitationStatus.Pending => rows.Where(row =>
                row.Status == InvitationStatus.Pending && row.ExpiresAt > now),
            InvitationStatus.Expired => rows.Where(row =>
                row.Status == InvitationStatus.Pending && row.ExpiresAt <= now),
            { } status => rows.Where(row => row.Status == status),
        };
    }

    private async Task<List<InvitationItem>> DescribeAsync(
        List<Invitation> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var grants = (await context.InvitationGrants.AsNoTracking().Where(row => ids.Contains(row.InvitationId))
            .ToListAsync(cancellationToken)).ToLookup(row => row.InvitationId, row => new Grant(row.Role, row.FacilityId));
        var inviters = rows.Select(row => row.InvitedByMembershipId).Distinct().ToArray();
        var names = await context.Memberships.Where(row => inviters.Contains(row.Id))
            .Join(context.MemberProfiles, member => member.UserId, profile => profile.UserId,
                (member, profile) => new { member.Id, profile.DisplayName })
            .ToDictionaryAsync(row => row.Id, row => row.DisplayName, cancellationToken);
        var now = clock.GetUtcNow();
        return [.. rows.Select(row => new InvitationItem(
            row.Id, row.Email ?? string.Empty,
            row.Status == InvitationStatus.Pending && row.ExpiresAt <= now ? InvitationStatus.Expired : row.Status,
            row.CreatedAt, row.ExpiresAt, names[row.InvitedByMembershipId], row.Version,
            [.. grants[row.Id].OrderBy(grant => grant.Role).ThenBy(grant => grant.FacilityId)], row.Phone))];
    }

    private Task<Guid> ReadMembershipAsync(ActiveSession active, CancellationToken cancellationToken) =>
        context.Memberships.Where(row => row.UserId == active.UserId).Select(row => row.Id)
            .SingleAsync(cancellationToken);

    private async Task RequestMessageAsync(Invitation invitation, Guid actorId, CancellationToken cancellationToken)
    {
        if (invitation.Phone is { } phone)
        {
            if (!smsLimit.IsOn)
            {
                throw PhoneCodes.Unavailable();
            }

            var latest = clock.GetUtcNow() - SmsLimit.Interval;
            if (await context.AuditEvents.AnyAsync(
                row => row.Action == SmsLimit.InvitationRequested && row.SubjectId == invitation.Id
                    && row.OccurredAt > latest, cancellationToken))
            {
                throw PhoneCodes.TooSoon();
            }

            if (!await smsLimit.HasRoomAsync(phone, cancellationToken))
            {
                throw PhoneCodes.Limited();
            }

            invitation.Email = null;
            invitation.NormalizedEmail = null;
            invitation.PhoneCodeHash = null;
            events.Audit(SmsLimit.InvitationRequested, Subject, invitation.Id, actorId);
        }

        events.Publish(
            invitation.Phone is null ? MailRequestedEvent : SmsRequestedEvent, $"{invitation.Id}:{invitation.Version}",
            new InvitationEvent(invitation.Id, invitation.Version));
    }

    private async Task<InvitationItem> SaveAsync(
        Invitation invitation, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        idempotency.Complete(key, $"{collection}/{invitation.Id}");
        await context.SaveOrRejectAsync(PendingCode, cancellationToken);
        return (await DescribeAsync([invitation], cancellationToken))[0];
    }
}

internal static class InvitationQueries
{
    public static Task<List<Grant>> ReadGrantsOfAsync(
        this ProteoDbContext context, Guid invitationId, CancellationToken cancellationToken) =>
        context.InvitationGrants.Where(row => row.InvitationId == invitationId)
            .Select(row => new Grant(row.Role, row.FacilityId)).ToListAsync(cancellationToken);
}
