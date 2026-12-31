using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Notifications;

/// <summary>Decides whether the worker may tell somebody about a piece of work, a finding, a leave, a control, a certificate, a proposed order, a vendor, a message, an environment obligation or a file now.</summary>
public sealed class NotificationAccess(ProteoDbContext context, WorkOrderAccess people)
{
    /// <summary>True for a result that the person reads in the portal, not in the work orders.</summary>
    internal static bool IsForRequester(NotificationKind kind) =>
        kind is NotificationKind.RequestApproved or NotificationKind.RequestRejected;

    internal async Task<bool> MayReadAsync(
        Guid userId, Guid? workOrderId, Guid? findingId, Guid? leaveRequestId, Guid? controlPlanId,
        Guid? certificateId, Guid? roundId, Guid? proposalId, Guid? vendorId, Guid? conversationId,
        Guid? patrolRoundId, Guid? incidentId, Guid? environmentObligationId, NotificationKind kind,
        CancellationToken cancellationToken)
    {
        if (conversationId is { } conversation)
        {
            return await MayHearOfMessageAsync(userId, conversation, kind, cancellationToken);
        }

        if (controlPlanId is { } plan)
        {
            return await MayHearOfControlAsync(userId, plan, cancellationToken);
        }

        if (certificateId is { } certificate)
        {
            return await MayHearOfCertificateAsync(userId, certificate, cancellationToken);
        }

        if (proposalId is { } proposal)
        {
            return await MayHearOfProposalAsync(userId, proposal, cancellationToken);
        }

        if (vendorId is { } vendor)
        {
            return await MayHearOfVendorAsync(userId, vendor, cancellationToken);
        }

        if (findingId is { } finding)
        {
            return await MayHearOfFindingAsync(userId, finding, cancellationToken);
        }

        if (leaveRequestId is { } leave)
        {
            return await MayHearOfLeaveAsync(userId, leave, kind, cancellationToken);
        }

        if (roundId is { } round)
        {
            return await MayHearOfRoundAsync(userId, round, cancellationToken);
        }

        if (patrolRoundId is { } patrol)
        {
            return await MayHearOfPatrolAsync(userId, patrol, cancellationToken);
        }

        if (incidentId is { } incident)
        {
            return await MayHearOfIncidentAsync(userId, incident, cancellationToken);
        }

        if (environmentObligationId is { } obligation)
        {
            return await MayHearOfEnvironmentAsync(userId, obligation, cancellationToken);
        }

        var membership = context.Memberships.Where(row => row.UserId == userId && row.IsActive);

        // Without another subject, only a notification about a file is about no work. It is for the person who added the file.
        if (workOrderId is not { } id)
        {
            return await membership.AnyAsync(cancellationToken);
        }

        return IsForRequester(kind)
            ? await context.RequestsOf(userId).AnyAsync(row => row.Id == id && membership.Any(), cancellationToken)
            : await people.CanSeeAsync(userId, id, cancellationToken);
    }

    internal async Task<NotificationPreferences> PreferencesOfAsync(Guid userId, CancellationToken cancellationToken) =>
        await context.NotificationPreferences.Where(row => row.UserId == userId)
            .Select(row => new NotificationPreferences(
                row.Comments, row.Mentions, row.Overdue, row.Status, row.Email, row.Stock))
            .SingleOrDefaultAsync(cancellationToken) ?? NotificationPreferences.Default;

    /// <summary>Nobody hears of a proposal that somebody has decided about already.</summary>
    private Task<bool> MayHearOfProposalAsync(Guid userId, Guid proposalId, CancellationToken cancellationToken)
    {
        var receivers = context.HoldersOf(Permission.ReceiveStock);
        return context.StockProposals.AnyAsync(
            row => row.Id == proposalId && row.State == ProposalState.Open
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && receivers.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))),
            cancellationToken);
    }

    /// <summary>A vendor that is not in use any more needs no renewal, so nobody hears of its papers.</summary>
    private Task<bool> MayHearOfVendorAsync(Guid userId, Guid vendorId, CancellationToken cancellationToken)
    {
        var managers = context.HoldersOf(Permission.ManageVendors);
        return context.Vendors.AnyAsync(
            row => row.Id == vendorId && row.IsActive
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && managers.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || context.VendorSites.Any(
                            site => site.VendorId == vendorId && site.FacilityId == grant.FacilityId)))),
            cancellationToken);
    }

    /// <summary>
    /// The person hears the decision while it holds. Whoever plans at a site of the person hears of the request while it
    /// waits.
    /// </summary>
    private Task<bool> MayHearOfLeaveAsync(
        Guid userId, Guid leaveId, NotificationKind kind, CancellationToken cancellationToken)
    {
        var member = context.Memberships.Where(row => row.UserId == userId && row.IsActive);
        if (kind is not NotificationKind.LeaveRequested)
        {
            var status = kind is NotificationKind.LeaveApproved ? LeaveStatus.Approved : LeaveStatus.Rejected;
            return context.LeaveRequests.AnyAsync(
                row => row.Id == leaveId && row.Status == status && member.Any(own => own.Id == row.MembershipId),
                cancellationToken);
        }

        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        return context.LeaveRequests.AnyAsync(
            row => row.Id == leaveId && row.Status == LeaveStatus.Waiting
                && context.RoleAssignments.Any(site => site.MembershipId == row.MembershipId
                    && site.Role == Role.Technician
                    && planners.Any(grant => member.Any(own => own.Id == grant.MembershipId)
                        && (grant.FacilityId == null || site.FacilityId == null || grant.FacilityId == site.FacilityId))),
            cancellationToken);
    }

    internal async Task<MailPreferences> MailPreferencesOfAsync(Guid userId, CancellationToken cancellationToken) =>
        await context.NotificationPreferences.Where(row => row.UserId == userId)
            .Select(row => new MailPreferences(
                row.EmailComments, row.EmailMentions, row.EmailOverdue, row.EmailStatus, row.EmailMessages))
            .SingleOrDefaultAsync(cancellationToken) ?? MailPreferences.Default;

    /// <summary>
    /// A message is for whoever takes part in the conversation at this moment and has not muted it. The choice of the person
    /// decides about the rest.
    /// </summary>
    private async Task<bool> MayHearOfMessageAsync(
        Guid userId, Guid conversationId, NotificationKind kind, CancellationToken cancellationToken)
    {
        var choice = await context.NotificationPreferences.Where(row => row.UserId == userId).Select(row => row.Messages)
            .SingleOrDefaultAsync(cancellationToken);
        var isWanted = choice == MessageChoice.All
            || (kind == NotificationKind.MessageMentioned && choice != MessageChoice.Silent);
        return await context.ConversationsOf(userId).AnyAsync(
            row => row.Id == conversationId
                && (isWanted || (choice == MessageChoice.Direct && row.Kind == ConversationKind.Direct))
                && !context.ConversationReceipts.Any(receipt =>
                    receipt.ConversationId == row.Id && receipt.UserId == userId && receipt.IsMuted),
            cancellationToken);
    }

    /// <summary>
    /// A reminder of a control is for the inspector and for whoever plans at the site of the asset. Once the due day moved,
    /// the next reminder waits, so one that is still on its way says nothing true any more. Nobody hears it of an asset out of
    /// use.
    /// </summary>
    private async Task<bool> MayHearOfControlAsync(Guid userId, Guid planId, CancellationToken cancellationToken)
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        var viewers = context.HoldersOf(Permission.ViewWorkOrders);
        return await context.ControlPlans.AnyAsync(
            row => row.Id == planId && row.IsActive && row.NextNoticeAt == null
                && context.Assets.Any(asset => asset.Id == row.AssetId && asset.IsActive)
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && (planners.Any(grant => grant.MembershipId == member.Id
                            && (grant.FacilityId == null || context.Assets.Any(
                                asset => asset.Id == row.AssetId && asset.FacilityId == grant.FacilityId)))
                        || (member.Id == row.InspectorId && viewers.Any(grant => grant.MembershipId == member.Id
                            && (grant.FacilityId == null || context.Assets.Any(
                                asset => asset.Id == row.AssetId && asset.FacilityId == grant.FacilityId)))))),
            cancellationToken);
    }

    /// <summary>The same for a certificate, only for whoever plans at the site. A renewal starts the next reminder.</summary>
    private async Task<bool> MayHearOfCertificateAsync(
        Guid userId, Guid certificateId, CancellationToken cancellationToken)
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        return await context.Certificates.AnyAsync(
            row => row.Id == certificateId && row.NextNoticeAt == null
                && context.Assets.Any(asset => asset.Id == row.AssetId && asset.IsActive
                    && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                        && planners.Any(grant => grant.MembershipId == member.Id
                            && (grant.FacilityId == null || grant.FacilityId == asset.FacilityId)))),
            cancellationToken);
    }

    /// <summary>
    /// Everything that people hear about a finding asks for its correction. So nobody hears it once the correction was
    /// handed over or verified, also when the message has waited. It is for whoever is responsible or plans there. A limit by
    /// work type hides the finding of hidden work from its planners, but never from the responsible person.
    /// </summary>
    private async Task<bool> MayHearOfFindingAsync(Guid userId, Guid findingId, CancellationToken cancellationToken)
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        var viewers = context.HoldersOf(Permission.ViewWorkOrders);
        return await context.Findings.WithoutForeignSensitive(context, userId).AnyAsync(
            row => row.Id == findingId && FindingRules.Owed.Contains(row.State)
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && ((planners.Any(grant => grant.MembershipId == member.Id
                                && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))
                            && (row.WorkOrderId == null
                                || context.WorkOrders.Within(context, userId).Any(work => work.Id == row.WorkOrderId)))
                        || (member.Id == row.ResponsibleId && viewers.Any(grant => grant.MembershipId == member.Id
                            && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))))),
            cancellationToken);
    }

    /// <summary>A patrol is for whoever plans there or is responsible for one of its points.</summary>
    private Task<bool> MayHearOfPatrolAsync(Guid userId, Guid patrolId, CancellationToken cancellationToken)
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        var viewers = context.HoldersOf(Permission.ViewWorkOrders);
        return context.PatrolRounds.AnyAsync(
            row => row.RoundId == patrolId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && (planners.Any(grant => grant.MembershipId == member.Id
                            && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))
                        || (viewers.Any(grant => grant.MembershipId == member.Id
                                && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))
                            && context.InspectionRoundCheckpoints.Any(
                                stop => stop.RoundId == patrolId && stop.AssigneeId == member.Id)))),
            cancellationToken);
    }

    /// <summary>An incident is only for people with the permission for incidents at its facility.</summary>
    private Task<bool> MayHearOfIncidentAsync(Guid userId, Guid incidentId, CancellationToken cancellationToken)
    {
        var handlers = context.HoldersOf(Permission.HandleIncidents);
        return context.SecurityIncidents.AnyAsync(
            row => row.Id == incidentId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && handlers.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))),
            cancellationToken);
    }

    /// <summary>An environmental obligation is for whoever plans there or sees to it, alone or in its team.</summary>
    private Task<bool> MayHearOfEnvironmentAsync(Guid userId, Guid obligationId, CancellationToken cancellationToken)
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        var viewers = context.HoldersOf(Permission.ViewWorkOrders);
        return context.EnvironmentObligations.AnyAsync(
            row => row.Id == obligationId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && (planners.Any(grant => grant.MembershipId == member.Id
                            && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))
                        || (viewers.Any(grant => grant.MembershipId == member.Id
                                && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))
                            && (member.Id == row.ResponsibleId
                                || context.TeamMembers.Any(
                                    one => one.TeamId == row.TeamId && one.MembershipId == member.Id))))),
            cancellationToken);
    }

    /// <summary>A round of cleaning is for whoever plans there or is responsible for one of its places.</summary>
    private async Task<bool> MayHearOfRoundAsync(Guid userId, Guid roundId, CancellationToken cancellationToken)
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        var viewers = context.HoldersOf(Permission.ViewWorkOrders);
        return await context.CleaningRounds.AnyAsync(
            row => row.RoundId == roundId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && (planners.Any(grant => grant.MembershipId == member.Id
                            && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))
                        || (viewers.Any(grant => grant.MembershipId == member.Id
                                && (grant.FacilityId == null || grant.FacilityId == row.FacilityId))
                            && context.InspectionRoundCheckpoints.Any(
                                stop => stop.RoundId == roundId && stop.AssigneeId == member.Id)))),
            cancellationToken);
    }
}
