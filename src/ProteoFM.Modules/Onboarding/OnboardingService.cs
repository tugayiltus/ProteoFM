using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Onboarding;

/// <param name="Id">Names the invitation when the person accepts it.</param>
public sealed record OwnInvitation(Guid Id, string Organization, DateTimeOffset ExpiresAt);

/// <param name="Slug">What the person types to sign in.</param>
public sealed record OpenedOrganization(Guid Id, string Slug, string Name);

/// <param name="Email">The confirmed address. It is also the name to sign in with.</param>
/// <param name="Invitations">Open invitations to exactly this address.</param>
/// <param name="Opened">What the attempt has opened already. Null when it has opened nothing.</param>
public sealed record OnboardingState(
    string Email, string DisplayName, IReadOnlyList<OwnInvitation> Invitations, OpenedOrganization? Opened);

/// <param name="Name">The name of the organization.</param>
/// <param name="TimeZone">An IANA name. It holds for the organization and for its first site.</param>
/// <param name="FacilityName">The name of the first site.</param>
public sealed record NewOrganization(string Name, BusinessSector? Sector, string TimeZone, string FacilityName);

/// <summary>Opens an organization for a person, once for each key, and shows the invitations of that person.</summary>
public sealed class OnboardingService(
    ProteoDbContext context, ITenantSession session, InvitationAcceptance acceptance,
    IOptions<OnboardingOptions> options, TimeProvider clock)
{
    private const string FirstFacilityCode = "MAIN";
    private const string FallbackLocale = "en";
    private const string SlugEndingLetters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int SlugEndingLength = 8;
    private const int MostInvitationsShown = 20;

    public Task<OnboardingState> ReadAsync(
        OnboardingPerson person, string? attemptKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!FieldChecks.CanBeStored(attemptKey))
        {
            throw FieldChecks.NotSupported("attempt");
        }

        return session.ExecuteAsync(OnboardingAccess.WithoutOrganization(person.UserId), async token =>
        {
            var user = await context.Users.AsNoTracking().SingleAsync(row => row.Id == person.UserId, token);
            var attempt = attemptKey is null ? null : await FindAttemptAsync(person, attemptKey, token);
            var opened = attempt is null ? null : await ReadOpenedAsync(attempt, token);
            return new OnboardingState(
                user.Email!, user.DisplayName, await ReadInvitationsAsync(user, token), opened);
        }, cancellationToken);
    }

    /// <summary>
    /// Opens the organization and everything that it needs in one transaction. A repeat with the same key gets the
    /// organization of the first request.
    /// </summary>
    public Task<OpenedOrganization> OpenAsync(
        OnboardingPerson person, NewOrganization input, WriteKey? key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(input);
        if (key is null)
        {
            throw new RejectedException(RejectionKind.Invalid, "idempotency.key_required");
        }

        Validate(input);
        var tenantId = Guid.CreateVersion7();
        return session.ExecuteAsync(new TenantScope(tenantId, person.UserId), async token =>
        {
            // All requests of one person wait here, so the second one sees what the first one did.
            var founder = await context.LockUserAsync(person.UserId, token);
            if (founder.ClosedAt is not null)
            {
                // The person closed the account after this request was let in.
                throw OnboardingAccess.AddressRequired();
            }

            if (await FindAttemptAsync(person, key.Key, token) is { } earlier)
            {
                return earlier.RequestHash.AsSpan().SequenceEqual(key.RequestHash)
                    ? await ReadOpenedAsync(earlier, token)
                    : throw new RejectedException(RejectionKind.Mismatch, "idempotency.mismatch");
            }

            var now = clock.GetUtcNow();
            await RequireQuotaAsync(person, now, token);
            var start = new TenantStart(
                tenantId, person.UserId, CreateSlug(input.Name), input.Name.Trim(), FirstFacilityCode,
                input.FacilityName.Trim(), founder.Locale ?? FallbackLocale, input.TimeZone);
            var tenant = context.AddTenant(start, now);
            tenant.Sector = input.Sector;
            tenant.IsTourOpen = true;
            context.Add(new OnboardingAttempt
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                UserId = person.UserId,
                Key = key.Key,
                RequestHash = key.RequestHash,
                CreatedAt = now,
            });

            // The database lets a person become the first administrator only where this attempt exists.
            await context.SaveChangesAsync(token);
            context.AddFoundation(start, now, person.UserId);
            await context.SaveChangesAsync(token);
            return new OpenedOrganization(tenant.Id, tenant.Slug, tenant.Name);
        }, cancellationToken);
    }

    /// <summary>Accepts an invitation to the confirmed address. The link from the message is not needed.</summary>
    public async Task<OpenedOrganization> AcceptAsync(
        OnboardingPerson person, Guid invitationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);
        var tenantId = await session.ExecuteAsync(
            OnboardingAccess.WithoutOrganization(person.UserId), async token =>
            {
                var user = await context.Users.AsNoTracking().SingleAsync(row => row.Id == person.UserId, token);
                return await OpenInvitationsOf(user, await UseAddressAsync(user, token))
                    .Where(row => row.Id == invitationId).Select(row => (Guid?)row.TenantId)
                    .SingleOrDefaultAsync(token) ?? throw InvitationAcceptance.Invalid();
            }, cancellationToken);
        return await session.ExecuteAsync(new TenantScope(tenantId, person.UserId), async token =>
        {
            await acceptance.AcceptOwnAsync(tenantId, invitationId, person.UserId, token);
            return await context.Tenants.Where(row => row.Id == tenantId)
                .Select(row => new OpenedOrganization(row.Id, row.Slug, row.Name)).SingleAsync(token);
        }, cancellationToken);
    }

    private static void Validate(NewOrganization input)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", input.Name, Lengths.Name);
        errors.CheckText("facilityName", input.FacilityName, Lengths.Name);
        if (input.Sector is not { } sector)
        {
            errors["sector"] = ["required"];
        }
        else if (!Enum.IsDefined(sector))
        {
            errors["sector"] = ["not_supported"];
        }

        if (input.TimeZone is null || !TimeZoneNames.IsSupported(input.TimeZone))
        {
            errors["timeZone"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>
    /// The random ending makes a name free that another organization has, without telling that it exists.
    /// </summary>
    private static string CreateSlug(string name)
    {
        var slug = new StringBuilder();
        // U+0131 is the Turkish letter i without a dot. It has no other form, so normalization does not change it.
        foreach (var letter in name.Normalize(NormalizationForm.FormD).ToLowerInvariant().Replace('\u0131', 'i'))
        {
            if (char.IsAsciiLetterOrDigit(letter))
            {
                slug.Append(letter);
            }
            else if (slug.Length > 0 && slug[^1] != '-'
                && CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark)
            {
                slug.Append('-');
            }

            if (slug.Length == Lengths.Code - SlugEndingLength - 1)
            {
                break;
            }
        }

        var ending = RandomNumberGenerator.GetString(SlugEndingLetters, SlugEndingLength);
        var start = slug.ToString().TrimEnd('-');
        return start.Length == 0 ? ending : $"{start}-{ending}";
    }

    private Task<OnboardingAttempt?> FindAttemptAsync(
        OnboardingPerson person, string key, CancellationToken cancellationToken) =>
        context.OnboardingAttempts.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(row => row.UserId == person.UserId && row.Key == key, cancellationToken);

    /// <summary>A person who lost the membership since then learns nothing about the organization.</summary>
    private async Task<OpenedOrganization> ReadOpenedAsync(
        OnboardingAttempt attempt, CancellationToken cancellationToken) =>
        await context.Tenants.Where(row => row.Id == attempt.TenantId)
            .Select(row => new OpenedOrganization(row.Id, row.Slug, row.Name)).SingleOrDefaultAsync(cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    /// <summary>Runs after the lock of the account, so requests at the same time are counted one after another.</summary>
    private async Task RequireQuotaAsync(
        OnboardingPerson person, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var since = now - TimeSpan.FromDays(options.Value.PersonWindowDays);
        if (await context.OnboardingAttempts.IgnoreQueryFilters()
            .CountAsync(row => row.UserId == person.UserId && row.CreatedAt > since, cancellationToken)
            >= options.Value.MostOrganizationsPerPerson)
        {
            throw new RejectedException(RejectionKind.Conflict, "onboarding.limit_reached");
        }
    }

    private async Task<DateTimeOffset> UseAddressAsync(User user, CancellationToken cancellationToken)
    {
        await context.UseLookupAsync(LookupKey.InvitedAddress(user.NormalizedUserName!), cancellationToken);
        return clock.GetUtcNow();
    }

    private IQueryable<Invitation> OpenInvitationsOf(User user, DateTimeOffset now) =>
        context.Invitations.IgnoreQueryFilters().AsNoTracking().Where(row =>
            row.NormalizedEmail == user.NormalizedUserName && row.Status == InvitationStatus.Pending
            && row.ExpiresAt > now);

    private async Task<List<OwnInvitation>> ReadInvitationsAsync(User user, CancellationToken cancellationToken)
    {
        var rows = await OpenInvitationsOf(user, await UseAddressAsync(user, cancellationToken))
            .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).Take(MostInvitationsShown)
            .Select(row => new { row.Id, row.TenantId, row.ExpiresAt }).ToListAsync(cancellationToken);
        var found = new List<OwnInvitation>();
        foreach (var row in rows)
        {
            // An outsider cannot read the name, so each one is read inside its own organization.
            await session.MoveToAsync(row.TenantId, cancellationToken);
            if (!await context.Memberships.AnyAsync(member => member.UserId == user.Id, cancellationToken))
            {
                var name = await context.Tenants.Where(tenant => tenant.Id == row.TenantId)
                    .Select(tenant => tenant.Name).SingleAsync(cancellationToken);
                found.Add(new OwnInvitation(row.Id, name, row.ExpiresAt));
            }
        }

        return found;
    }
}
