using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>A person and the reason to tell them. The reason decides about the text and the preference.</summary>
public sealed record NotificationTarget(Guid UserId, NotificationKind Kind);

/// <summary>What the outbox carries: identifiers only.</summary>
internal sealed record NotificationRequest(
    int Schema, Guid? WorkOrderId, string EventKey, Guid? ActorId, IReadOnlyList<NotificationTarget> Targets,
    Guid? FileId = null, Guid? FindingId = null, Guid? LeaveRequestId = null, Guid? ControlPlanId = null,
    Guid? CertificateId = null, Guid? RoundId = null, Guid? ProposalId = null, Guid? VendorId = null,
    Guid? ConversationId = null, Guid? PatrolRoundId = null, Guid? IncidentId = null,
    Guid? EnvironmentObligationId = null);

/// <summary>
/// The way to tell people about work, findings, their files, leaves, low stock, vendors and messages, for the API and the worker. Rights and preferences are checked when the event is
/// delivered, so a caller names everybody whom it concerns.
/// </summary>
public sealed class Notifier(ProteoDbContext context, EventRecorder events, WorkOrderAccess people)
{
    public const string RequestedEvent = "notification.requested";
    private const int Schema = 1;

    /// <param name="work">The work that the people are told about.</param>
    /// <param name="eventKey">
    /// Names the event within the organization, for example <c>assigned:{id}:{version}</c>. A second call with the same
    /// key fails the transaction.
    /// </param>
    /// <param name="actorUserId">Who caused the event, or null for the system. This person is not told about it.</param>
    /// <param name="targets">
    /// Whom it concerns. Somebody who stands there more than once gets one notification: for the first reason that
    /// their preferences allow.
    /// </param>
    /// <param name="tellsActor">True when the person who caused the event has something to do now as well.</param>
    public void Notify(
        WorkOrder work, string eventKey, Guid? actorUserId, IEnumerable<NotificationTarget> targets,
        bool tellsActor = false)
    {
        ArgumentNullException.ThrowIfNull(work);
        Request(new NotificationRequest(Schema, work.Id, eventKey, actorUserId, [.. targets]), tellsActor);
    }

    /// <summary>The same for a finding. Only people who still have a part in it get the notification.</summary>
    internal void NotifyAboutFinding(
        Guid findingId, string eventKey, Guid? actorUserId, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, actorUserId, [.. targets], FindingId: findingId));

    /// <summary>The same for a leave. The text names neither a reason nor the work that is in the way.</summary>
    internal void NotifyAboutLeave(
        Guid leaveId, string eventKey, Guid? actorUserId, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, actorUserId, [.. targets], LeaveRequestId: leaveId));

    /// <summary>The same for a round of cleaning.</summary>
    internal void NotifyAboutRound(
        Guid roundId, string eventKey, Guid? actorUserId, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, actorUserId, [.. targets], RoundId: roundId));

    /// <summary>The same for a message. Only the conversation is named, and nothing of the text.</summary>
    internal void NotifyAboutMessage(
        Guid conversationId, string eventKey, Guid actorUserId, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, actorUserId, [.. targets], ConversationId: conversationId));

    /// <summary>The same for a patrol.</summary>
    internal void NotifyAboutPatrol(
        Guid patrolId, string eventKey, Guid? actorUserId, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, actorUserId, [.. targets], PatrolRoundId: patrolId));

    /// <summary>The same for a security incident. Nothing that the people get names its content.</summary>
    internal void NotifyAboutIncident(
        Guid incidentId, string eventKey, Guid? actorUserId, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, actorUserId, [.. targets], IncidentId: incidentId));

    /// <summary>The same for an environmental obligation.</summary>
    internal void NotifyAboutEnvironment(
        Guid obligationId, string eventKey, Guid? actorUserId, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, actorUserId, [.. targets], EnvironmentObligationId: obligationId));

    /// <summary>The same for a control plan. The worker reminds, so nobody has caused it.</summary>
    internal void NotifyAboutControl(Guid controlPlanId, string eventKey, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, ActorId: null, [.. targets], ControlPlanId: controlPlanId));

    /// <summary>The same for a certificate that ends soon.</summary>
    internal void NotifyAboutCertificate(Guid certificateId, string eventKey, IEnumerable<NotificationTarget> targets) =>
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, ActorId: null, [.. targets], CertificateId: certificateId));

    /// <summary>Tells the people who receive goods at a facility that an order is proposed. Each proposal is told once.</summary>
    internal async Task NotifyAboutProposalAsync(StockProposal proposal, CancellationToken cancellationToken)
    {
        var users = await HoldersOfAsync(
            proposal.FacilityId, context.HoldersOf(Permission.ReceiveStock), default, cancellationToken);
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, $"stock_low:{proposal.Id}", ActorId: null,
            [.. users.Select(user => new NotificationTarget(user, NotificationKind.StockLow))],
            ProposalId: proposal.Id));
    }

    /// <summary>Tells whoever manages vendors at one of its sites that a paper of the vendor ends soon.</summary>
    internal async Task NotifyAboutVendorAsync(
        Guid vendorId, string eventKey, NotificationKind kind, CancellationToken cancellationToken)
    {
        var managers = context.HoldersOf(Permission.ManageVendors);
        var people = await context.Memberships.Where(member => member.IsActive && managers.Any(grant =>
                grant.MembershipId == member.Id
                && (grant.FacilityId == null || context.VendorSites.Any(
                    site => site.VendorId == vendorId && site.FacilityId == grant.FacilityId))))
            .Select(member => member.UserId).ToListAsync(cancellationToken);
        Request(new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, ActorId: null,
            [.. people.Select(user => new NotificationTarget(user, kind))], VendorId: vendorId));
    }

    /// <summary>Tells the person who added a file that it stays closed for good.</summary>
    internal void NotifyFileClosed(Guid fileId, Guid addedBy, NotificationKind kind)
    {
        var eventKey = $"file_closed:{fileId}";
        events.Publish(RequestedEvent, eventKey, new NotificationRequest(
            Schema, WorkOrderId: null, eventKey, ActorId: null,
            [new NotificationTarget(addedBy, kind)], fileId));
    }

    /// <summary>Tells the assigned person about a step of the work. The version makes the event unique.</summary>
    internal async Task NotifyAssigneeAsync(
        WorkOrder work, NotificationKind kind, Guid? actorUserId, CancellationToken cancellationToken) =>
        Notify(work, StepKey(work, kind), actorUserId, await AssigneeAsync(work, kind, cancellationToken));

    /// <summary>
    /// Tells the person who gets work together with its creation. The first change after it starts from the same
    /// version, so the creation has a key of its own.
    /// </summary>
    internal async Task NotifyFirstAssigneeAsync(
        WorkOrder work, Guid? actorUserId, CancellationToken cancellationToken) =>
        Notify(
            work, $"created:{work.Id}", actorUserId,
            await AssigneeAsync(work, NotificationKind.Assigned, cancellationToken));

    /// <summary>Tells the people whom one escalation names, whether the time or a person raised it.</summary>
    internal async Task NotifyEscalationAsync(
        WorkOrder work, Escalation escalation, CancellationToken cancellationToken)
    {
        var users = await RecipientsOfAsync(work, escalation.Recipients, cancellationToken);
        Notify(
            work, $"escalated:{escalation.Id}", escalation.ActorUserId,
            users.Select(user => new NotificationTarget(user, NotificationKind.Escalated)));
    }

    /// <summary>The people behind the names that rules use. The same person can stand there more than once.</summary>
    internal async Task<List<Guid>> RecipientsOfAsync(
        WorkOrder work, IEnumerable<EscalationRecipient> recipients, CancellationToken cancellationToken)
    {
        List<Guid> users = [];
        foreach (var recipient in recipients)
        {
            users.AddRange(await (recipient switch
            {
                EscalationRecipient.Assignee => AssigneeOfAsync(work, cancellationToken),
                EscalationRecipient.Planner => PlannersOfAsync(work, cancellationToken),
                EscalationRecipient.FacilityAdmin => HoldersOfAsync(work, Role.FacilityAdmin, cancellationToken),
                EscalationRecipient.OrgAdmin => HoldersOfAsync(work, Role.OrgAdmin, cancellationToken),
                _ => throw new InvalidOperationException("The recipient is unknown."),
            }));
        }

        return users;
    }

    /// <summary>
    /// Names a change of existing work, before the change raises the version. Each version has at most one change.
    /// </summary>
    internal static string StepKey(WorkOrder work, NotificationKind kind) => $"{kind}:{work.Id}:{work.Version}";

    /// <summary>The user of the assigned membership, or nobody.</summary>
    public Task<List<Guid>> AssigneeOfAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return context.Memberships.Where(member => member.Id == work.AssigneeId)
            .Select(member => member.UserId).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The planners of the facility, and whoever entered the work without a request. Without a planner, everybody who
    /// may manage work there. When none of them may see it, everybody else who may.
    /// </summary>
    public async Task<List<Guid>> PlannersOfAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var users = await PlannersOfAsync(work.FacilityId, WorkKind.Of(work), cancellationToken);
        if (users.Count == 0)
        {
            users = await people.PeopleWith(work).Select(member => member.UserId).ToListAsync(cancellationToken);
        }

        if (!work.IsRequest && !users.Contains(work.CreatedBy))
        {
            users.Add(work.CreatedBy);
        }

        return users;
    }

    /// <summary>
    /// The active members who have a role for the facility of the work or for the whole organization, and who may see the
    /// work. Without one, its planners.
    /// </summary>
    public async Task<List<Guid>> HoldersOfAsync(WorkOrder work, Role role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var users = await HoldersOfAsync(work.FacilityId, [role], WorkKind.Of(work), cancellationToken);
        return users.Count > 0 ? users : await PlannersOfAsync(work, cancellationToken);
    }

    /// <summary>
    /// The planners of a facility who may see work of a kind. Without one, everybody who may manage such work there. A
    /// planner with a limit, or outside the teams of a sensitive category, must not stand in the way of the others, because
    /// the delivery would leave out the only name.
    /// </summary>
    /// <param name="facilityId">Where the work is.</param>
    /// <param name="kind">The kind of the work, or the default for something without work.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    internal async Task<List<Guid>> PlannersOfAsync(
        Guid facilityId, WorkKind kind, CancellationToken cancellationToken)
    {
        var users = await HoldersOfAsync(facilityId, [Role.Planner], kind, cancellationToken);
        return users.Count > 0
            ? users
            : await HoldersOfAsync(
                facilityId, context.HoldersOf(Permission.ManageWorkOrders), kind, cancellationToken);
    }

    internal Task<List<Guid>> HoldersOfAsync(
        Guid facilityId, List<Role> roles, WorkKind kind, CancellationToken cancellationToken) =>
        HoldersOfAsync(
            facilityId,
            context.RoleAssignments.Where(row => roles.Contains(row.Role))
                .Select(row => new PermissionHolder { MembershipId = row.MembershipId, FacilityId = row.FacilityId }),
            kind, cancellationToken);

    internal Task<List<Guid>> HoldersOfAsync(
        Guid facilityId, IQueryable<PermissionHolder> holders, WorkKind kind, CancellationToken cancellationToken) =>
        context.Memberships.Where(member => member.IsActive && holders.Any(grant =>
                grant.MembershipId == member.Id && (grant.FacilityId == null || grant.FacilityId == facilityId)))
            .Doing(context, kind.TypeId).WhoMayHandle(context, kind.CategoryId, facilityId)
            .Select(member => member.UserId).ToListAsync(cancellationToken);

    private void Request(NotificationRequest request, bool tellsActor = false)
    {
        List<NotificationTarget> others =
            [.. request.Targets.Where(target => tellsActor || target.UserId != request.ActorId).Distinct()];
        if (others.Count > 0)
        {
            events.Publish(RequestedEvent, request.EventKey, request with { Targets = others });
        }
    }

    private async Task<IEnumerable<NotificationTarget>> AssigneeAsync(
        WorkOrder work, NotificationKind kind, CancellationToken cancellationToken) =>
        (await AssigneeOfAsync(work, cancellationToken)).Select(user => new NotificationTarget(user, kind));
}
