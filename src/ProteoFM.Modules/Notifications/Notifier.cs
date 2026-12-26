using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>A person and the reason to tell them. The reason decides about the text and the preference.</summary>
public sealed record NotificationTarget(Guid UserId, NotificationKind Kind);

/// <summary>What the outbox carries: identifiers only.</summary>
internal sealed record NotificationRequest(
    int Schema, Guid? WorkOrderId, string EventKey, Guid? ActorId, IReadOnlyList<NotificationTarget> Targets,
    Guid? FileId = null);

/// <summary>
/// The way to tell people about work and their files, for the API and the worker. Rights and preferences are checked when the event is
/// delivered, so a caller names everybody whom it concerns.
/// </summary>
public sealed class Notifier(ProteoDbContext context, EventRecorder events)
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
        List<NotificationTarget> others =
            [.. targets.Where(target => tellsActor || target.UserId != actorUserId).Distinct()];
        if (others.Count > 0)
        {
            events.Publish(
                RequestedEvent, eventKey, new NotificationRequest(Schema, work.Id, eventKey, actorUserId, others));
        }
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
        WorkOrder work, NotificationKind kind, Guid actorUserId, CancellationToken cancellationToken) =>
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
        List<Guid> users = [];
        foreach (var recipient in escalation.Recipients)
        {
            users.AddRange(await (recipient switch
            {
                EscalationRecipient.Assignee => AssigneeOfAsync(work, cancellationToken),
                EscalationRecipient.Planner => PlannersOfAsync(work, cancellationToken),
                EscalationRecipient.FacilityAdmin => HoldersOfAsync(work, Role.FacilityAdmin, cancellationToken),
                EscalationRecipient.OrgAdmin => HoldersOfAsync(work, Role.OrgAdmin, cancellationToken),
                _ => throw new InvalidOperationException("The recipient of the escalation is unknown."),
            }));
        }

        Notify(
            work, $"escalated:{escalation.Id}", escalation.ActorUserId,
            users.Select(user => new NotificationTarget(user, NotificationKind.Escalated)));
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
    /// may manage work there.
    /// </summary>
    public async Task<List<Guid>> PlannersOfAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        var users = await HoldersOfAsync(work, Role.Planner, cancellationToken);
        if (users.Count == 0)
        {
            users = await HoldersOfAsync(work, AccessRules.RolesWith(Permission.ManageWorkOrders), cancellationToken);
        }

        if (!work.IsRequest && !users.Contains(work.CreatedBy))
        {
            users.Add(work.CreatedBy);
        }

        return users;
    }

    /// <summary>The active members who have a role for the facility of the work or for the whole organization.</summary>
    public Task<List<Guid>> HoldersOfAsync(WorkOrder work, Role role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return HoldersOfAsync(work, [role], cancellationToken);
    }

    private Task<List<Guid>> HoldersOfAsync(WorkOrder work, List<Role> roles, CancellationToken cancellationToken) =>
        context.Memberships.Where(member => member.IsActive && context.RoleAssignments.Any(grant =>
                grant.MembershipId == member.Id && roles.Contains(grant.Role)
                && (grant.FacilityId == null || grant.FacilityId == work.FacilityId)))
            .Select(member => member.UserId).ToListAsync(cancellationToken);

    private async Task<IEnumerable<NotificationTarget>> AssigneeAsync(
        WorkOrder work, NotificationKind kind, CancellationToken cancellationToken) =>
        (await AssigneeOfAsync(work, cancellationToken)).Select(user => new NotificationTarget(user, kind));
}
