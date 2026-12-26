using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Invitations;

/// <param name="InvitedBy">The name of the person who answers for the invitation.</param>
public sealed record InvitationItem(
    Guid Id, string Email, InvitationStatus Status, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    string InvitedBy, int Version, IReadOnlyList<Grant> Grants);

/// <param name="Search">A part of the email address.</param>
/// <param name="Status">Only invitations in this state.</param>
public sealed record InvitationFilter(string? Search, InvitationStatus? Status);

public sealed record NewInvitation(string Email, IReadOnlyList<Grant> Grants);

/// <summary>Asks the worker to write the message. An older version of the invitation gets no message.</summary>
public sealed record InvitationEvent(Guid InvitationId, int Version);

/// <summary>Invites people, sends an invitation again and takes it back.</summary>
public sealed class InvitationService(
    ProteoDbContext context, OrganizationAccess access, UserManager<User> users, IdempotencyGuard idempotency,
    EventRecorder events, IOptions<OnboardingOptions> onboarding, TimeProvider clock)
{
    public const string MailRequestedEvent = "invitation.mail_requested";
    private const string Subject = "invitation";
    private const string CreatedAction = "invitation.created";
    private const string ResentAction = "invitation.resent";
    private const string PendingCode = "invitation.pending";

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

        await context.RequireActiveFacilitiesAsync(allGrants, cancellationToken);
        if ((await FindMembersAsync([.. people.Select(person => person.Input.Email)], cancellationToken)).Count > 0)
        {
            throw new RejectedException(RejectionKind.Conflict, "invitation.already_member");
        }

        var membershipId = await ReadMembershipAsync(active, cancellationToken);
        var now = clock.GetUtcNow();
        await RequireEarlyQuotaAsync(people.Count, now, cancellationToken);
        var added = new List<Invitation>();
        foreach (var (id, (email, grants)) in people)
        {
            var invitation = new Invitation
            {
                Id = id,
                TenantId = active.TenantId,
                Email = email,
                NormalizedEmail = Normalize(email),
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
            RequestMail(invitation);

            // The address is personal data, so the audit row names the invitation only.
            events.Audit(CreatedAction, Subject, id, active.UserId, new { Grants = grants });
            added.Add(invitation);
        }

        return added;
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
            invitation.Status = InvitationStatus.Revoked;
            invitation.CodeHash = null;
            events.Audit("invitation.revoked", Subject, id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>Sends a new code for another full period. The code before stops working at once.</summary>
    public Task<InvitationItem> ResendAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        ChangeAsync(active, id, version, key, collection, async (invitation, token) =>
        {
            var grants = await context.ReadGrantsOfAsync(id, token);
            if (!await context.HaveActiveFacilitiesAsync(grants, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "invitation.facility_inactive");
            }

            await RequireEarlyQuotaAsync(1, clock.GetUtcNow(), token);
            invitation.CodeHash = null;
            invitation.ExpiresAt = clock.GetUtcNow() + Invitation.Lifetime;
            invitation.InvitedByMembershipId = await ReadMembershipAsync(active, token);
            RequestMail(invitation);
            events.Audit(ResentAction, Subject, id, active.UserId);
        }, cancellationToken);

    /// <summary>
    /// Limits the messages of an organization that a person has just opened, so that nobody opens one to send mail to
    /// strangers. The audit rows count every message, and the lock of the organization keeps two requests apart.
    /// </summary>
    private async Task RequireEarlyQuotaAsync(int count, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var limits = onboarding.Value;
        var youngest = now - TimeSpan.FromDays(limits.EarlyDays);
        if (await context.OnboardingAttempts.AnyAsync(row => row.CreatedAt > youngest, cancellationToken)
            && await context.AuditEvents.CountAsync(
                row => row.SubjectType == Subject && (row.Action == CreatedAction || row.Action == ResentAction),
                cancellationToken) + count > limits.MostEarlyInvitations)
        {
            throw new RejectedException(RejectionKind.Conflict, "invitation.early_limit");
        }
    }

    private static (string Email, HashSet<Grant> Grants) Validate(NewInvitation input)
    {
        var email = input.Email?.Trim() ?? string.Empty;
        var errors = CheckEmail(email);
        if (input.Grants is { Count: 0 })
        {
            errors["grants"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
        return (email, GrantRules.Validate(input.Grants));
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

    /// <summary>Shows a site administrator no invitation that also reaches beyond the own sites.</summary>
    private IQueryable<Invitation> Visible(AccessScope scope) => scope.FacilityIds is { } facilities
        ? context.Invitations.Where(row => !context.InvitationGrants.Any(grant =>
            grant.InvitationId == row.Id
            && (grant.FacilityId == null || !facilities.Contains(grant.FacilityId.Value))))
        : context.Invitations;

    private IQueryable<Invitation> Apply(InvitationFilter filter, AccessScope scope)
    {
        var rows = Visible(scope).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = SearchPattern.Containing(filter.Search);
            rows = rows.Where(row => EF.Functions.ILike(row.Email, pattern, SearchPattern.Escape));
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
            row.Id, row.Email,
            row.Status == InvitationStatus.Pending && row.ExpiresAt <= now ? InvitationStatus.Expired : row.Status,
            row.CreatedAt, row.ExpiresAt, names[row.InvitedByMembershipId], row.Version,
            [.. grants[row.Id].OrderBy(grant => grant.Role).ThenBy(grant => grant.FacilityId)]))];
    }

    private Task<Guid> ReadMembershipAsync(ActiveSession active, CancellationToken cancellationToken) =>
        context.Memberships.Where(row => row.UserId == active.UserId).Select(row => row.Id)
            .SingleAsync(cancellationToken);

    private void RequestMail(Invitation invitation) => events.Publish(
        MailRequestedEvent, $"{invitation.Id}:{invitation.Version}",
        new InvitationEvent(invitation.Id, invitation.Version));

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
