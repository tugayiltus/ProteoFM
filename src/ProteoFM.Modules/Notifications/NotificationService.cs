using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>
/// A notification as its person reads it. Only the kind and the times are left when the person may not see the work
/// any more.
/// </summary>
/// <param name="ActorName">
/// Who caused it. Null for the system, for somebody who is not a member any more, and for a decision about a request.
/// </param>
/// <param name="WorkOrderId">The work, or the request in the portal when the kind is a decision about a request.</param>
/// <param name="Title">The title of the work, the finding, the control or the certificate, the name of the zone of a round or of the department of a conversation, or the name of a refused file as long as its record exists.</param>
/// <param name="FindingId">The finding, when the notification is about one that the person may see.</param>
/// <param name="ControlPlanId">The same for a control plan.</param>
/// <param name="CertificateId">The same for a certificate.</param>
/// <param name="ConversationId">The conversation, as long as the person takes part in it. Nothing of a message is told.</param>
/// <param name="CleaningRoundId">The round of cleaning, when the notification is about one that the person may see.</param>
public sealed record NotificationItem(
    Guid Id, NotificationKind Kind, string? ActorName, Guid? WorkOrderId, string? Number, string? Title,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, Guid? FindingId = null, Guid? ControlPlanId = null,
    Guid? CertificateId = null, Guid? CleaningRoundId = null, Guid? ConversationId = null);

public sealed record UnreadCount(int Count);

/// <summary>Reads and marks the notifications of the signed-in person, and keeps their preferences.</summary>
public sealed class NotificationService(
    ProteoDbContext context, OrganizationAccess organization, WorkOrderReader workOrders, NotificationAccess access,
    FindingReader findings, ControlPlanReader reminders, CertificateReader papers, InspectionRoundReader rounds,
    TimeProvider clock)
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

    public Task<MailPreferences> ReadMailPreferencesAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return organization.ExecuteForMemberAsync(
            active, (_, token) => access.MailPreferencesOfAsync(active.UserId, token), cancellationToken);
    }

    /// <summary>Saves which kinds come by mail. The history in the application stays as it is.</summary>
    public Task<MailPreferences> UpdateMailPreferencesAsync(
        ActiveSession active, MailPreferences preferences, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(preferences);
        return organization.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO org.notification_preferences
                    (tenant_id, user_id, comments, mentions, overdue, status, email,
                    email_comments, email_mentions, email_overdue, email_status, email_messages)
                VALUES ({active.TenantId}, {active.UserId}, true, true, true, true, true, {preferences.Comments},
                    {preferences.Mentions}, {preferences.Overdue}, {preferences.Status}, {preferences.Messages})
                ON CONFLICT (tenant_id, user_id) DO UPDATE SET email_comments = excluded.email_comments,
                    email_mentions = excluded.email_mentions, email_overdue = excluded.email_overdue,
                    email_status = excluded.email_status, email_messages = excluded.email_messages
                """, token);
            return preferences;
        }, cancellationToken);
    }

    public Task<MessagePreference> ReadMessagePreferenceAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return organization.ExecuteForMemberAsync(
            active, async (_, token) => new MessagePreference(await context.NotificationPreferences
                .Where(row => row.UserId == active.UserId).Select(row => row.Messages).SingleOrDefaultAsync(token)),
            cancellationToken);
    }

    /// <summary>Saves which messages make a notification.</summary>
    public Task<MessagePreference> UpdateMessagePreferenceAsync(
        ActiveSession active, MessagePreference preference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(preference);
        return organization.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO org.notification_preferences
                    (tenant_id, user_id, comments, mentions, overdue, status, email, messages)
                VALUES ({active.TenantId}, {active.UserId}, true, true, true, true, true, {preference.Messages.ToString()})
                ON CONFLICT (tenant_id, user_id) DO UPDATE SET messages = excluded.messages
                """, token);
            return preference;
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
        var planIds = rows.Select(row => row.ControlPlanId).ToList();
        var assetScope = AccessRules.ScopeOf(grants, Permission.ViewAssets);
        var controls = assetScope is null
            ? []
            : await reminders.Within(assetScope).Where(row => planIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Title, cancellationToken);
        var certificateIds = rows.Select(row => row.CertificateId).ToList();
        var certificates = assetScope is null
            ? []
            : await papers.Within(assetScope).Where(row => certificateIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var roundIds = rows.Select(row => row.RoundId).OfType<Guid>().ToList();
        var zones = !seesWork || roundIds.Count == 0
            ? []
            : await rounds.Visible(grants, userId).Where(row => roundIds.Contains(row.Id))
                .Join(context.CleaningRounds, row => row.Id, cleaning => cleaning.RoundId, (_, cleaning) => cleaning)
                .Join(
                    context.Locations, cleaning => cleaning.ZoneId, place => place.Id,
                    (cleaning, place) => new { cleaning.RoundId, place.Name })
                .ToDictionaryAsync(row => row.RoundId, row => row.Name, cancellationToken);
        var conversationIds = rows.Select(row => row.ConversationId).ToList();
        var conversations = await context.ConversationsOf(userId).Where(row => conversationIds.Contains(row.Id))
            .Select(row => new
            {
                row.Id,
                Department = context.Departments.Where(department => department.Id == row.DepartmentId)
                    .Select(department => department.Name).SingleOrDefault(),
            })
            .ToDictionaryAsync(row => row.Id, row => row.Department, cancellationToken);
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
                var roundId = row.RoundId is { } one && zones.ContainsKey(one) ? row.RoundId : null;
                var controlPlanId = row.ControlPlanId is { } plan && controls.ContainsKey(plan) ? row.ControlPlanId : null;
                var certificateId = row.CertificateId is { } paper && certificates.ContainsKey(paper) ? row.CertificateId : null;
                var conversationId = row.ConversationId is { } spoken && conversations.ContainsKey(spoken)
                    ? row.ConversationId : null;
                var title = row.FileId is { } fileId ? files.GetValueOrDefault(fileId)
                    : findingId is { } known ? found[known]
                    : controlPlanId is { } control ? controls[control]
                    : certificateId is { } certificate ? certificates[certificate]
                    : conversationId is { } talk ? conversations[talk]
                    : roundId is { } seen ? zones[seen] : subject?.Title;

                // The portal does not say who decided, so the notification does not either.
                var isShown = subject is not null || findingId is not null || roundId is not null || conversationId is not null;
                var actor = isShown && !isForRequester && row.ActorId is { } actorId
                    ? actors.GetValueOrDefault(actorId) : null;
                return new NotificationItem(
                    row.Id, row.Kind, actor, subject?.Id, subject?.Number, title, row.CreatedAt, row.ReadAt,
                    findingId, controlPlanId, certificateId, roundId, conversationId);
            }),
        ];
    }
}
