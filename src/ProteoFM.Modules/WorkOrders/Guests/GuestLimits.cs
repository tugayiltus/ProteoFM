using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders.Guests;

/// <summary>
/// Limits what guests send through one link and into one organization. The caller holds the lock of the organization when
/// the count has to be exact.
/// </summary>
public sealed class GuestLimits(ProteoDbContext context, IOptions<GuestOptions> options, TimeProvider clock)
{
    internal const string PhotoAdded = "guest_link.photo_added";
    private static readonly TimeSpan LinkWindow = TimeSpan.FromHours(1);
    private static readonly TimeSpan OrganizationWindow = TimeSpan.FromDays(1);

    internal async Task RequireRoomForRequestAsync(Guid linkId, CancellationToken cancellationToken)
    {
        var (hour, day) = Starts();
        if (await context.GuestRequests.CountAsync(
                row => row.GuestLinkId == linkId && row.CreatedAt > hour, cancellationToken) >= options.Value.MostRequestsPerLink
            || await context.GuestRequests.CountAsync(row => row.CreatedAt > day, cancellationToken)
                >= options.Value.MostRequestsPerDay)
        {
            throw Reached();
        }
    }

    /// <summary>An audit row stands for each photo, because a photo that was never sent is deleted.</summary>
    internal async Task RequireRoomForPhotoAsync(Guid linkId, CancellationToken cancellationToken)
    {
        var (hour, day) = Starts();
        var photos = context.AuditEvents.Where(row => row.Action == PhotoAdded);
        if (await photos.CountAsync(row => row.SubjectId == linkId && row.OccurredAt > hour, cancellationToken)
                >= options.Value.MostPhotosPerLink
            || await photos.CountAsync(row => row.OccurredAt > day, cancellationToken) >= options.Value.MostPhotosPerDay)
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
