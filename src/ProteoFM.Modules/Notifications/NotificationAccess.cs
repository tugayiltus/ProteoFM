using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>Decides whether the worker may tell somebody about a piece of work now.</summary>
public sealed class NotificationAccess(ProteoDbContext context, WorkOrderAccess people)
{
    /// <summary>True for a result that the person reads in the portal, not in the work orders.</summary>
    internal static bool IsForRequester(NotificationKind kind) =>
        kind is NotificationKind.RequestApproved or NotificationKind.RequestRejected;

    internal async Task<bool> MayReadAsync(
        Guid userId, Guid workOrderId, NotificationKind kind, CancellationToken cancellationToken) =>
        IsForRequester(kind)
            ? await context.RequestsOf(userId).AnyAsync(row => row.Id == workOrderId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive), cancellationToken)
            : await people.CanSeeAsync(userId, workOrderId, cancellationToken);

    internal async Task<NotificationPreferences> PreferencesOfAsync(Guid userId, CancellationToken cancellationToken) =>
        await context.NotificationPreferences.Where(row => row.UserId == userId)
            .Select(row => new NotificationPreferences(row.Comments, row.Mentions, row.Overdue, row.Status, row.Email))
            .SingleOrDefaultAsync(cancellationToken) ?? NotificationPreferences.Default;
}
