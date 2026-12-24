using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>A person's own settings. No language or time zone means the choice of browser and organization.</summary>
public sealed record Profile(string DisplayName, string? Email, string? Locale, string? TimeZone, int Version);

public sealed record ProfileChange(string? DisplayName, string? Locale, string? TimeZone, int Version);

/// <summary>Lets people read and change their own profile.</summary>
public sealed partial class ProfileService(
    ProteoDbContext context, ITenantSession session, IdempotencyGuard idempotency, EventRecorder events)
{
    public const string UpdatedEvent = "profile.updated";
    private const int LongestName = 200;
    private const string NotSupported = "not_supported";
    private static readonly HashSet<string> Locales = ["en", "tr", "de", "fr", "es"];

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
            if (active.ProviderId is not null && await context.Memberships.IgnoreQueryFilters()
                .AnyAsync(row => row.UserId == active.UserId && row.TenantId != active.TenantId && row.IsActive, token))
            {
                // The other organizations see the same profile. This one's identity provider has no say there.
                throw new RejectedException(RejectionKind.Forbidden, "auth.reauthentication_required");
            }

            await idempotency.EnterAsync(key, token);
            var user = await context.LockUserAsync(active.UserId, token);
            if (user.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            user.DisplayName = name;
            user.Locale = change.Locale;
            user.TimeZone = change.TimeZone;
            user.Version++;
            events.Audit(UpdatedEvent, "user", user.Id, user.Id, new { user.Version });
            events.Publish(UpdatedEvent, $"{user.Id}:{user.Version}", new { schema = 1, userId = user.Id, user.Version });
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return new Profile(user.DisplayName, user.Email, user.Locale, user.TimeZone, user.Version);
        }, cancellationToken);
    }

    [GeneratedRegex(@"\A(?=.{1,64}\z)[A-Za-z0-9_+-]+(/[A-Za-z0-9_+-]+){0,2}\z")]
    private static partial Regex TimeZoneName();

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

        if (change.Locale is not null && !Locales.Contains(change.Locale))
        {
            errors["locale"] = [NotSupported];
        }

        // The lookup turns the name into a file path, so its form is checked first. Browsers know IANA names only.
        if (change.TimeZone is not null
            && !(TimeZoneName().IsMatch(change.TimeZone)
                && TimeZoneInfo.TryFindSystemTimeZoneById(change.TimeZone, out var zone) && zone.HasIanaId))
        {
            errors["timeZone"] = [NotSupported];
        }

        return errors.Count == 0
            ? name
            : throw new RejectedException(RejectionKind.Invalid, "validation.failed") { Errors = errors };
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
