using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>Decides whether the worker may tell somebody about a piece of work, a finding, a proposed order or a file now.</summary>
public sealed class NotificationAccess(ProteoDbContext context, WorkOrderAccess people)
{
    private static readonly List<Role> Planners = AccessRules.RolesWith(Permission.ManageWorkOrders);

    private static readonly List<Role> Receivers = AccessRules.RolesWith(Permission.ReceiveStock);

    private static readonly List<Role> Viewers = AccessRules.RolesWith(Permission.ViewWorkOrders);

    /// <summary>True for a result that the person reads in the portal, not in the work orders.</summary>
    internal static bool IsForRequester(NotificationKind kind) =>
        kind is NotificationKind.RequestApproved or NotificationKind.RequestRejected;

    internal async Task<bool> MayReadAsync(
        Guid userId, Guid? workOrderId, Guid? findingId, Guid? proposalId, NotificationKind kind,
        CancellationToken cancellationToken)
    {
        if (proposalId is { } proposal)
        {
            return await MayHearOfProposalAsync(userId, proposal, cancellationToken);
        }

        if (findingId is { } finding)
        {
            return await MayHearOfFindingAsync(userId, finding, cancellationToken);
        }

        var membership = context.Memberships.Where(row => row.UserId == userId && row.IsActive);

        // Without a finding or a proposal, only a notification about a file is about no work. It is for the person who added the file.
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
            .Select(row => new NotificationPreferences(row.Comments, row.Mentions, row.Overdue, row.Status, row.Email))
            .SingleOrDefaultAsync(cancellationToken) ?? NotificationPreferences.Default;

    /// <summary>Nobody hears of a proposal that somebody has decided about already.</summary>
    private Task<bool> MayHearOfProposalAsync(Guid userId, Guid proposalId, CancellationToken cancellationToken) =>
        context.StockProposals.AnyAsync(
            row => row.Id == proposalId && row.State == ProposalState.Open
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId)
                        && Receivers.Contains(grant.Role))),
            cancellationToken);

    /// <summary>
    /// Everything that people hear about a finding asks for its correction. So nobody hears it once the correction was
    /// handed over or verified, also when the message has waited. It is for whoever is responsible or plans there.
    /// </summary>
    private async Task<bool> MayHearOfFindingAsync(Guid userId, Guid findingId, CancellationToken cancellationToken) =>
        await context.Findings.WithoutForeignSensitive(context, userId).AnyAsync(
            row => row.Id == findingId && FindingRules.Owed.Contains(row.State)
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId)
                        && (Planners.Contains(grant.Role)
                            || (member.Id == row.ResponsibleId && Viewers.Contains(grant.Role))))),
            cancellationToken);
}
