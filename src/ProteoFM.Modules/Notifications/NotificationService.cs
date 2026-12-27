using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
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
/// <param name="Title">The title of the work, the finding, the control or the certificate, the name of the zone of a round, the name of the route of a patrol, or the name of a refused file as long as its record exists.</param>
/// <param name="FindingId">The finding, when the notification is about one that the person may see.</param>
/// <param name="ControlPlanId">The same for a control plan.</param>
/// <param name="CertificateId">The same for a certificate.</param>
/// <param name="CleaningRoundId">The round of cleaning, when the notification is about one that the person may see.</param>
/// <param name="PatrolRoundId">The same for a patrol.</param>
/// <param name="IncidentId">
/// The same for a security incident. It comes without a title and without a name, because the list is open to every eye.
/// </param>
/// <param name="EnvironmentObligationId">The same for an environmental obligation, with its name as the title.</param>
public sealed record NotificationItem(
    Guid Id, NotificationKind Kind, string? ActorName, Guid? WorkOrderId, string? Number, string? Title,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, Guid? FindingId = null, Guid? ControlPlanId = null,
    Guid? CertificateId = null, Guid? CleaningRoundId = null, Guid? PatrolRoundId = null, Guid? IncidentId = null,
    Guid? EnvironmentObligationId = null);

public sealed record UnreadCount(int Count);

/// <summary>Reads and marks the notifications of the signed-in person, and keeps their preferences.</summary>
public sealed class NotificationService(
    ProteoDbContext context, OrganizationAccess organization, WorkOrderReader workOrders, NotificationAccess access,
    FindingReader findings, ControlPlanReader reminders, CertificateReader papers, InspectionRoundReader rounds,
    EnvironmentReader duties, TimeProvider clock)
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

        // The name of a file of an incident can say what happened, and the person may have lost the permission since.
        var files = await context.Files.Where(file => file.CreatedBy == userId && fileIds.Contains(file.Id)
                && file.Purpose != FilePurpose.Incident)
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
        var patrolIds = rows.Select(row => row.PatrolRoundId).OfType<Guid>().ToList();
        var routes = !seesWork || patrolIds.Count == 0
            ? []
            : await rounds.Visible(grants, userId)
                .Where(row => patrolIds.Contains(row.Id) && context.PatrolRounds.Any(patrol => patrol.RoundId == row.Id))
                .Join(
                    context.InspectionPrograms, row => row.ProgramId, program => program.Id,
                    (row, program) => new { row.Id, program.Name })
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var incidentIds = rows.Select(row => row.IncidentId).OfType<Guid>().ToList();
        var incidentScope = AccessRules.ScopeOf(grants, Permission.HandleIncidents);
        var incidents = incidentScope is null || incidentIds.Count == 0
            ? []
            : await context.SecurityIncidents
                .Where(row => incidentIds.Contains(row.Id)
                    && (incidentScope.FacilityIds == null || incidentScope.FacilityIds.Contains(row.FacilityId)))
                .Select(row => row.Id).ToHashSetAsync(cancellationToken);
        var obligationIds = rows.Select(row => row.EnvironmentObligationId).OfType<Guid>().ToList();
        var obligations = !seesWork || obligationIds.Count == 0
            ? []
            : await duties.Visible(grants, userId).Where(row => obligationIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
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
                var patrolId = row.PatrolRoundId is { } walk && routes.ContainsKey(walk) ? row.PatrolRoundId : null;
                var incidentId = row.IncidentId is { } incident && incidents.Contains(incident) ? row.IncidentId : null;
                var controlPlanId = row.ControlPlanId is { } plan && controls.ContainsKey(plan) ? row.ControlPlanId : null;
                var certificateId = row.CertificateId is { } paper && certificates.ContainsKey(paper) ? row.CertificateId : null;
                var obligationId = row.EnvironmentObligationId is { } duty && obligations.ContainsKey(duty)
                    ? row.EnvironmentObligationId
                    : null;
                var title = row.FileId is { } fileId ? files.GetValueOrDefault(fileId)
                    : findingId is { } known ? found[known]
                    : controlPlanId is { } control ? controls[control]
                    : certificateId is { } certificate ? certificates[certificate]
                    : roundId is { } seen ? zones[seen]
                    : patrolId is { } patrol ? routes[patrol]
                    : obligationId is { } owed ? obligations[owed] : subject?.Title;

                // The portal does not say who decided, so the notification does not either.
                var actor = (subject is not null || findingId is not null || roundId is not null || patrolId is not null
                        || obligationId is not null)
                    && !isForRequester && row.ActorId is { } actorId
                    ? actors.GetValueOrDefault(actorId) : null;
                return new NotificationItem(
                    row.Id, row.Kind, actor, subject?.Id, subject?.Number, title, row.CreatedAt, row.ReadAt,
                    findingId, controlPlanId, certificateId, roundId, patrolId, incidentId, obligationId);
            }),
        ];
    }
}
