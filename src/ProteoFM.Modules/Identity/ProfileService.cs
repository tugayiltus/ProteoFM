using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>A person's own settings. No language or time zone means the choice of browser and organization.</summary>
public sealed record Profile(string DisplayName, string? Email, string? Locale, string? TimeZone, int Version);

/// <param name="Locale">The new language. Null means the choice of browser and organization.</param>
public sealed record LanguageChange(string? Locale);

public sealed record ProfileChange(string? DisplayName, string? Locale, string? TimeZone, int Version);

/// <summary>Lets people read and change their own profile.</summary>
public sealed class ProfileService(
    ProteoDbContext context, ITenantSession session, IdempotencyGuard idempotency, EventRecorder events)
{
    public const string UpdatedEvent = "profile.updated";
    private const int LongestName = 200;
    private const string NotSupported = "not_supported";

    public Task<Profile> ReadAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteAsync(
            new TenantScope(active.TenantId, active.UserId),
            token => context.Users.Where(row => row.Id == active.UserId)
                .Select(row => new Profile(row.DisplayName, row.Email, row.Locale, row.TimeZone, row.Version))
                .SingleAsync(token),
            cancellationToken);
    }

    /// <param name="active">The signed-in person.</param>
    /// <param name="change">The complete new settings and the version they are based on.</param>
    /// <param name="key">Makes a repeat harmless, or null.</param>
    /// <param name="location">Where the profile can be read.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    public Task<Profile> UpdateAsync(
        ActiveSession active, ProfileChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var name = Validate(change);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            await RequireOwnProfileAsync(context, active, token);
            await idempotency.EnterAsync(key, token);
            var user = await context.LockUserAsync(active.UserId, token);
            if (user.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            user.DisplayName = name;
            user.Locale = change.Locale;
            user.TimeZone = change.TimeZone;
            Record(user);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return Describe(user);
        }, cancellationToken);
    }

    /// <summary>
    /// Keeps a language that the person chose outside the profile form. It needs no version, because it changes nothing
    /// else and the last choice counts. The same choice again changes nothing.
    /// </summary>
    public Task<Profile> ChangeLanguageAsync(
        ActiveSession active, LanguageChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalLanguage("locale", change.Locale);
        RejectedException.ThrowIfAny(errors);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            await RequireOwnProfileAsync(context, active, token);
            var user = await context.LockUserAsync(active.UserId, token);
            if (user.Locale != change.Locale)
            {
                user.Locale = change.Locale;
                Record(user);
                await context.SaveChangesAsync(token);
            }

            return Describe(user);
        }, cancellationToken);
    }

    private static Profile Describe(User user) =>
        new(user.DisplayName, user.Email, user.Locale, user.TimeZone, user.Version);

    /// <summary>The other organizations see the same profile. This one's identity provider has no say there.</summary>
    internal static async Task RequireOwnProfileAsync(
        ProteoDbContext context, ActiveSession active, CancellationToken cancellationToken)
    {
        if (active.ProviderId is not null && await context.Memberships.IgnoreQueryFilters().AnyAsync(
            row => row.UserId == active.UserId && row.TenantId != active.TenantId && row.IsActive, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.reauthentication_required");
        }
    }

    private void Record(User user)
    {
        user.Version++;
        events.Audit(UpdatedEvent, "user", user.Id, user.Id, new { user.Version });
        events.Publish(UpdatedEvent, $"{user.Id}:{user.Version}", new { schema = 1, userId = user.Id, user.Version });
    }

    private static string Validate(ProfileChange change)
    {
        var errors = new Dictionary<string, string[]>();
        var name = change.DisplayName?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            errors["displayName"] = ["required"];
        }
        else if (name.Length > LongestName)
        {
            errors["displayName"] = ["too_long"];
        }

        errors.CheckOptionalLanguage("locale", change.Locale);
        if (change.TimeZone is not null && !TimeZoneNames.IsSupported(change.TimeZone))
        {
            errors["timeZone"] = [NotSupported];
        }

        RejectedException.ThrowIfAny(errors);
        return name;
    }
}

/// <summary>Records the delivery, which shows operators that the way from API to worker works.</summary>
public sealed class ProfileUpdatedConsumer(EventRecorder events) : IOutboxConsumer
{
    public string Name => "profile-delivery-log";

    public string EventType => ProfileService.UpdatedEvent;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        events.Audit("profile.update_delivered", "event", message.Id, actorUserId: null);
        return Task.CompletedTask;
    }
}
