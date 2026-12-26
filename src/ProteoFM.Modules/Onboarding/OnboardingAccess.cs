using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Onboarding;

/// <summary>A person whose email address is confirmed. Only <see cref="OnboardingAccess"/> tells who that is.</summary>
public sealed class OnboardingPerson
{
    internal OnboardingPerson(Guid userId) => UserId = userId;

    internal Guid UserId { get; }
}

/// <summary>
/// Tells who may open an organization. Another way to confirm a person, for example an identity provider of the
/// installation, takes the place of the registration here, and the rest of onboarding stays as it is.
/// </summary>
public sealed class OnboardingAccess(
    ProteoDbContext context, ITenantSession session, IOptions<OnboardingOptions> options, TimeProvider clock)
{
    public void RequireOpen()
    {
        if (!options.Value.Enabled)
        {
            throw new RejectedException(RejectionKind.Unavailable, "onboarding.closed");
        }
    }

    /// <summary>Finds the person who has just confirmed the address, or else the person who is signed in.</summary>
    /// <param name="key">The key from the cookie of the registration.</param>
    /// <param name="active">The session of a person who is signed in.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    public async Task<OnboardingPerson> RequireAsync(
        string? key, ActiveSession? active, CancellationToken cancellationToken)
    {
        RequireOpen();
        if (await FindAsync(key, cancellationToken) is { } userId)
        {
            return new OnboardingPerson(userId);
        }

        if (active is null)
        {
            throw AddressRequired();
        }

        // The provider of one organization does not vouch for a person outside of it.
        if (active.ProviderId is not null)
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.reauthentication_required");
        }

        return await session.ExecuteAsync(
            WithoutOrganization(active.UserId),
            token => context.Users.AnyAsync(
                row => row.Id == active.UserId && row.EmailConfirmed && row.NormalizedUserName != null, token),
            cancellationToken)
            ? new OnboardingPerson(active.UserId)
            : throw AddressRequired();
    }

    /// <summary>A transaction of a person that reaches no organization, because none has this id.</summary>
    internal static TenantScope WithoutOrganization(Guid userId) => new(Guid.CreateVersion7(), userId);

    /// <summary>Adds the session inside the running transaction of the person, who also saves.</summary>
    internal async Task<string> StartAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await context.OnboardingSessions.Where(row => row.UserId == userId && row.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);
        var key = LinkCode.Create();
        context.Add(new OnboardingSession
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            KeyHash = LinkCode.Hash(key),
            CreatedAt = now,
            ExpiresAt = now + OnboardingSession.Lifetime,
        });
        return key;
    }

    private static RejectedException AddressRequired() =>
        new(RejectionKind.Forbidden, "onboarding.address_required");

    private async Task<Guid?> FindAsync(string? key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var hash = LinkCode.Hash(key);
        var now = clock.GetUtcNow();
        return await session.LookUpAsync(
            LookupKey.OnboardingKeyHash(hash),
            token => context.OnboardingSessions.Where(row => row.KeyHash == hash && row.ExpiresAt > now)
                .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(token),
            cancellationToken);
    }
}
