using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Notifications;

/// <summary>
/// A notification as its person reads it. Only the kind and the times are left when the person may not see the work
/// any more.
/// </summary>
/// <param name="ActorName">
/// Who caused it. Null for the system, for somebody who is not a member any more, and for a decision about a request.
/// </param>
/// <param name="WorkOrderId">The work, or the request in the portal when the kind is a decision about a request.</param>
/// <param name="Title">The title of the work or the finding, or the name of a refused file as long as its record exists.</param>
/// <param name="Leave">The leave, when the notification is about one that the person may see. The title is empty then.</param>
/// <param name="FindingId">The finding, when the notification is about one that the person may see.</param>
public sealed record NotificationItem(
    Guid Id, NotificationKind Kind, string? ActorName, Guid? WorkOrderId, string? Number, string? Title,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, Guid? FindingId = null,
    NotifiedLeave? Leave = null);

/// <param name="Name">Who asked for the leave.</param>
/// <param name="LastDay">Belongs to the leave.</param>
public sealed record NotifiedLeave(Guid Id, string Name, DateOnly FirstDay, DateOnly LastDay);

public sealed record UnreadCount(int Count);

/// <summary>Reads and marks the notifications of the signed-in person, and keeps their preferences.</summary>
public sealed class NotificationService(
    ProteoDbContext context, OrganizationAccess organization, WorkOrderReader workOrders, NotificationAccess access,
    FindingReader findings, PersonDirectory people, TimeProvider clock)
{
    /// <summary>The latest first.</summary>
    public Task<Page<NotificationItem>> ListAsync(
        ActiveSession active, bool unreadOnly, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return organization.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = Of(active).AsNoTracking().Where(row => !unreadOnly || row.ReadAt == null);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<NotificationItem>(
                await DescribeAsync(found, grants, active.UserId, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<UnreadCount> CountUnreadAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return organization.ExecuteForMemberAsync(
            active, async (_, token) => new UnreadCount(await Unread(active).CountAsync(token)), cancellationToken);
    }

    /// <summary>Marks one notification. A repeat changes nothing.</summary>
    public Task MarkReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return organization.ExecuteForMemberAsync(active, async (_, token) =>
        {
            if (!await Of(active).AnyAsync(row => row.Id == id, token))
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            return await MarkAsync(Unread(active).Where(row => row.Id == id), token);
        }, cancellationToken);
    }

    public Task MarkAllReadAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return organization.ExecuteForMemberAsync(
            active, (_, token) => MarkAsync(Unread(active), token), cancellationToken);
    }

    public Task<NotificationPreferences> ReadPreferencesAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return organization.ExecuteForMemberAsync(
            active, (_, token) => access.PreferencesOfAsync(active.UserId, token), cancellationToken);
    }

    /// <summary>Saves the complete choice. The last of two changes at the same time counts.</summary>
    public Task<NotificationPreferences> UpdatePreferencesAsync(
        ActiveSession active, NotificationPreferences preferences, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(preferences);
        return organization.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO org.notification_preferences
                    (tenant_id, user_id, comments, mentions, overdue, status, email)
                VALUES ({active.TenantId}, {active.UserId}, {preferences.Comments}, {preferences.Mentions},
                    {preferences.Overdue}, {preferences.Status}, {preferences.Email})
                ON CONFLICT (tenant_id, user_id) DO UPDATE SET comments = excluded.comments,
                    mentions = excluded.mentions, overdue = excluded.overdue, status = excluded.status,
                    email = excluded.email
                """, token);
            return preferences;
        }, cancellationToken);
    }

    private IQueryable<Notification> Of(ActiveSession active) =>
        context.Notifications.Where(row => row.UserId == active.UserId);

    private IQueryable<Notification> Unread(ActiveSession active) => Of(active).Where(row => row.ReadAt == null);

    private Task<int> MarkAsync(IQueryable<Notification> rows, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return rows.ExecuteUpdateAsync(row => row.SetProperty(item => item.ReadAt, now), cancellationToken);
    }

    private async Task<IReadOnlyList<NotificationItem>> DescribeAsync(
        List<Notification> rows, IReadOnlyCollection<Grant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.WorkOrderId).ToList();
        var seesWork = AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is not null;
        var work = !seesWork
            ? []
            : await workOrders.Visible(grants, userId).AsNoTracking().Where(row => ids.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, cancellationToken);
        var requests = await context.RequestsOf(userId).AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var fileIds = rows.Select(row => row.FileId).ToList();
        var files = await context.Files.Where(file => file.CreatedBy == userId && fileIds.Contains(file.Id))
            .ToDictionaryAsync(file => file.Id, file => file.Name, cancellationToken);
        var findingIds = rows.Select(row => row.FindingId).ToList();
        var found = !seesWork
            ? []
            : await findings.Visible(grants, userId).Where(row => findingIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Title, cancellationToken);
        var leaves = await ReadLeavesAsync(
            [.. rows.Select(row => row.LeaveRequestId).OfType<Guid>().Distinct()], grants, userId, cancellationToken);
        var actorIds = rows.Select(row => row.ActorId).ToList();
        var actors = await context.MemberProfiles.Where(profile => actorIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        return
        [
            .. rows.Select(row =>
            {
                var isForRequester = NotificationAccess.IsForRequester(row.Kind);
                var subject = row.WorkOrderId is { } workId
                    ? (isForRequester ? requests : work).GetValueOrDefault(workId)
                    : null;
                var findingId = row.FindingId is { } id && found.ContainsKey(id) ? row.FindingId : null;
                var title = row.FileId is { } fileId ? files.GetValueOrDefault(fileId)
                    : findingId is { } known ? found[known] : subject?.Title;

                // The portal does not say who decided, so the notification does not either.
                var leave = row.LeaveRequestId is { } leaveId ? leaves.GetValueOrDefault(leaveId) : null;
                var actor = (subject is not null || findingId is not null || leave is not null) && !isForRequester && row.ActorId is { } actorId
                    ? actors.GetValueOrDefault(actorId) : null;
                return new NotificationItem(
                    row.Id, row.Kind, actor, subject?.Id, subject?.Number, title, row.CreatedAt, row.ReadAt,
                    findingId, leave);
            }),
        ];
    }

    /// <summary>The own leaves, and those of the technicians whom the person plans.</summary>
    private async Task<Dictionary<Guid, NotifiedLeave>> ReadLeavesAsync(
        List<Guid> ids, IReadOnlyCollection<Grant> grants, Guid userId, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = context.LeaveRequests.AsNoTracking().Where(row => ids.Contains(row.Id));
        var own = context.Memberships.Where(member => member.UserId == userId);
        var seen = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is { } scope
            ? own.Select(member => member.Id)
                .Union(WorkforceService.TechniciansIn(context, scope).Select(member => member.Id))
            : own.Select(member => member.Id);
        var found = await rows.Where(row => seen.Contains(row.MembershipId)).ToListAsync(cancellationToken);
        var names = (await people.ReadAsync([.. found.Select(row => row.MembershipId).Distinct()], cancellationToken))
            .ToDictionary(row => row.Id, row => row.Name);
        return found.ToDictionary(
            row => row.Id, row => new NotifiedLeave(row.Id, names[row.MembershipId], row.FirstDay, row.LastDay));
    }
}
