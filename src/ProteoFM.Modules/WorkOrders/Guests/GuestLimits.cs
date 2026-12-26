using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders.Guests;

/// <summary>
/// Limits what guests send through one link and into one organization. The caller holds the lock of the organization when
/// the count has to be exact. What came through a withdrawn link does not count for the organization: after a misuse the
/// other links are open again as soon as that link is withdrawn.
/// </summary>
public sealed class GuestLimits(ProteoDbContext context, IOptions<GuestOptions> options, TimeProvider clock)
{
    internal const string PhotoAdded = "guest_link.photo_added";
    private static readonly TimeSpan LinkWindow = TimeSpan.FromHours(1);
    private static readonly TimeSpan OrganizationWindow = TimeSpan.FromDays(1);

    internal async Task RequireRoomForRequestAsync(Guid linkId, CancellationToken cancellationToken)
    {
        var (hour, day) = Starts();
        var today = context.GuestRequests.Where(row => row.CreatedAt > day);
        var ofLink = today.Where(row => row.GuestLinkId == linkId);
        if (await ofLink.CountAsync(row => row.CreatedAt > hour, cancellationToken) >= options.Value.MostRequestsPerLink
            || await ofLink.CountAsync(cancellationToken) >= options.Value.MostRequestsPerLinkInADay
            || await today.CountAsync(
                row => context.GuestLinks.Any(link => link.Id == row.GuestLinkId && link.RevokedAt == null), cancellationToken)
                >= options.Value.MostRequestsPerDay)
        {
            throw Reached();
        }
    }

    /// <summary>An audit row stands for each photo, because a photo that was never sent is deleted.</summary>
    internal async Task RequireRoomForPhotoAsync(Guid linkId, CancellationToken cancellationToken)
    {
        var (hour, day) = Starts();
        var today = context.AuditEvents.Where(row => row.Action == PhotoAdded && row.OccurredAt > day);
        var ofLink = today.Where(row => row.SubjectId == linkId);
        if (await ofLink.CountAsync(row => row.OccurredAt > hour, cancellationToken) >= options.Value.MostPhotosPerLink
            || await ofLink.CountAsync(cancellationToken) >= options.Value.MostPhotosPerLinkInADay
            || await today.CountAsync(
                row => context.GuestLinks.Any(link => link.Id == row.SubjectId && link.RevokedAt == null), cancellationToken)
                >= options.Value.MostPhotosPerDay)
        {
            throw Reached();
        }
    }

    private static RejectedException Reached() => new(RejectionKind.Conflict, "guest.limit");

    private (DateTimeOffset Hour, DateTimeOffset Day) Starts()
    {
        var now = clock.GetUtcNow();
        return (now - LinkWindow, now - OrganizationWindow);
    }
}
