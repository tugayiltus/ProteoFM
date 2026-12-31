using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;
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
/// <param name="Title">The title of the work, the finding, the control or the certificate, the name of the zone of a round or of the department of a conversation, the name of the route of a patrol, the name of the part, or the name of a refused file as long as its record exists.</param>
/// <param name="Leave">The leave, when the notification is about one that the person may see. The title is empty then.</param>
/// <param name="FindingId">The finding, when the notification is about one that the person may see.</param>
/// <param name="ControlPlanId">The same for a control plan.</param>
/// <param name="CertificateId">The same for a certificate.</param>
/// <param name="ConversationId">The conversation, as long as the person takes part in it. Nothing of a message is told.</param>
/// <param name="CleaningRoundId">The round of cleaning, when the notification is about one that the person may see.</param>
/// <param name="ProposalId">The proposed order, when the notification is about low stock that the person may see.</param>
/// <param name="VendorId">The vendor whose document or contract ends, when the person may see it.</param>
/// <param name="PatrolRoundId">The same for a patrol.</param>
/// <param name="IncidentId">
/// The same for a security incident. It comes without a title and without a name, because the list is open to every eye.
/// </param>
/// <param name="EnvironmentObligationId">The same for an environmental obligation, with its name as the title.</param>
public sealed record NotificationItem(
    Guid Id, NotificationKind Kind, string? ActorName, Guid? WorkOrderId, string? Number, string? Title,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, Guid? FindingId = null, Guid? ControlPlanId = null,
    Guid? CertificateId = null, Guid? CleaningRoundId = null, Guid? ProposalId = null,
    NotifiedLeave? Leave = null, Guid? VendorId = null, Guid? ConversationId = null, Guid? PatrolRoundId = null,
    Guid? IncidentId = null, Guid? EnvironmentObligationId = null);

/// <param name="Name">Who asked for the leave.</param>
/// <param name="LastDay">Belongs to the leave.</param>
public sealed record NotifiedLeave(Guid Id, string Name, DateOnly FirstDay, DateOnly LastDay);

public sealed record UnreadCount(int Count);

/// <summary>Reads and marks the notifications of the signed-in person, and keeps their preferences.</summary>
public sealed class NotificationService(
    ProteoDbContext context, OrganizationAccess organization, WorkOrderReader workOrders, NotificationAccess access,
    FindingReader findings, ControlPlanReader reminders, CertificateReader papers, InspectionRoundReader rounds,
    PersonDirectory people, EnvironmentReader duties, TimeProvider clock)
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
                    (tenant_id, user_id, comments, mentions, overdue, status, email, stock)
                VALUES ({active.TenantId}, {active.UserId}, {preferences.Comments}, {preferences.Mentions},
                    {preferences.Overdue}, {preferences.Status}, {preferences.Email}, {preferences.Stock})
                ON CONFLICT (tenant_id, user_id) DO UPDATE SET comments = excluded.comments,
                    mentions = excluded.mentions, overdue = excluded.overdue, status = excluded.status,
                    email = excluded.email, stock = excluded.stock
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
        List<Notification> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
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
        var leaves = await ReadLeavesAsync(
            [.. rows.Select(row => row.LeaveRequestId).OfType<Guid>().Distinct()], grants, userId, cancellationToken);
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
        var proposals = await DescribeProposalsAsync(rows, grants, cancellationToken);
        var vendors = await DescribeVendorsAsync(rows, grants, cancellationToken);
        var conversationIds = rows.Select(row => row.ConversationId).ToList();
        var conversations = await context.ConversationsOf(userId).Where(row => conversationIds.Contains(row.Id))
            .Select(row => new
            {
                row.Id,
                Department = context.Departments.Where(department => department.Id == row.DepartmentId)
                    .Select(department => department.Name).SingleOrDefault(),
            })
            .ToDictionaryAsync(row => row.Id, row => row.Department, cancellationToken);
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
                var proposalId = row.ProposalId is { } low && proposals.ContainsKey(low) ? row.ProposalId : null;
                var vendorId = row.VendorId is { } partner && vendors.ContainsKey(partner) ? row.VendorId : null;
                var conversationId = row.ConversationId is { } spoken && conversations.ContainsKey(spoken)
                    ? row.ConversationId : null;
                var obligationId = row.EnvironmentObligationId is { } duty && obligations.ContainsKey(duty)
                    ? row.EnvironmentObligationId
                    : null;
                var title = row.FileId is { } fileId ? files.GetValueOrDefault(fileId)
                    : findingId is { } known ? found[known]
                    : controlPlanId is { } control ? controls[control]
                    : certificateId is { } certificate ? certificates[certificate]
                    : conversationId is { } talk ? conversations[talk]
                    : roundId is { } seen ? zones[seen]
                    : patrolId is { } patrol ? routes[patrol]
                    : proposalId is { } shown ? proposals[shown]
                    : vendorId is { } vendor ? vendors[vendor]
                    : obligationId is { } owed ? obligations[owed] : subject?.Title;

                // The portal does not say who decided, so the notification does not either.
                var leave = row.LeaveRequestId is { } leaveId ? leaves.GetValueOrDefault(leaveId) : null;
                var isShown = subject is not null || findingId is not null || roundId is not null || leave is not null
                    || conversationId is not null || patrolId is not null || obligationId is not null;
                var actor = isShown && !isForRequester && row.ActorId is { } actorId
                    ? actors.GetValueOrDefault(actorId) : null;
                return new NotificationItem(
                    row.Id, row.Kind, actor, subject?.Id, subject?.Number, title, row.CreatedAt, row.ReadAt,
                    findingId, controlPlanId, certificateId, roundId, proposalId, leave, vendorId, conversationId,
                    patrolId, incidentId, obligationId);
            }),
        ];
    }

    /// <summary>The own leaves, and those of the technicians whom the person plans.</summary>
    private async Task<Dictionary<Guid, NotifiedLeave>> ReadLeavesAsync(
        List<Guid> ids, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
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

    private async Task<Dictionary<Guid, string>> DescribeVendorsAsync(
        List<Notification> rows, IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken)
    {
        if (AccessRules.ScopeOf(grants, Permission.ViewVendors) is not { } scope)
        {
            return [];
        }

        var ids = rows.Select(row => row.VendorId).ToList();
        return await context.VendorsIn(scope).Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
    }

    /// <summary>The names of the parts, for the proposals of the facilities whose stock the person sees.</summary>
    private async Task<Dictionary<Guid, string>> DescribeProposalsAsync(
        List<Notification> rows, IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken)
    {
        if (AccessRules.ScopeOf(grants, Permission.ViewStock) is not { } scope)
        {
            return [];
        }

        var ids = rows.Select(row => row.ProposalId).ToList();
        return await context.StockProposals
            .Where(row => ids.Contains(row.Id)
                && (scope.FacilityIds == null || scope.FacilityIds.Contains(row.FacilityId)))
            .Select(row => new { row.Id, Name = context.Parts.First(part => part.Id == row.PartId).Name })
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
    }
}
