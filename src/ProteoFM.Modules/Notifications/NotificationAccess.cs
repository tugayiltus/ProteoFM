using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>Decides whether the worker may tell somebody about a piece of work, a finding, a control, a certificate, a proposed order, a vendor or a file now.</summary>
public sealed class NotificationAccess(ProteoDbContext context, WorkOrderAccess people)
{
    private static readonly List<Role> Planners = AccessRules.RolesWith(Permission.ManageWorkOrders);

    private static readonly List<Role> Receivers = AccessRules.RolesWith(Permission.ReceiveStock);

    private static readonly List<Role> VendorManagers = AccessRules.RolesWith(Permission.ManageVendors);

    private static readonly List<Role> Viewers = AccessRules.RolesWith(Permission.ViewWorkOrders);

    /// <summary>True for a result that the person reads in the portal, not in the work orders.</summary>
    internal static bool IsForRequester(NotificationKind kind) =>
        kind is NotificationKind.RequestApproved or NotificationKind.RequestRejected;

    internal async Task<bool> MayReadAsync(
        Guid userId, Guid? workOrderId, Guid? findingId, Guid? controlPlanId, Guid? certificateId,
        Guid? roundId, Guid? proposalId, Guid? vendorId, NotificationKind kind, CancellationToken cancellationToken)
    {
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

        if (roundId is { } round)
        {
            return await MayHearOfRoundAsync(userId, round, cancellationToken);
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

    /// <summary>A vendor that is not in use any more needs no renewal, so nobody hears of its papers.</summary>
    private Task<bool> MayHearOfVendorAsync(Guid userId, Guid vendorId, CancellationToken cancellationToken) =>
        context.Vendors.AnyAsync(
            row => row.Id == vendorId && row.IsActive
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && VendorManagers.Contains(grant.Role)
                        && (grant.FacilityId == null || context.VendorSites.Any(
                            site => site.VendorId == vendorId && site.FacilityId == grant.FacilityId)))),
            cancellationToken);

    /// <summary>
    /// A reminder of a control is for the inspector and for whoever plans at the site of the asset. Once the due day moved,
    /// the next reminder waits, so one that is still on its way says nothing true any more. Nobody hears it of an asset out of
    /// use.
    /// </summary>
    private async Task<bool> MayHearOfControlAsync(Guid userId, Guid planId, CancellationToken cancellationToken) =>
        await context.ControlPlans.AnyAsync(
            row => row.Id == planId && row.IsActive && row.NextNoticeAt == null
                && context.Assets.Any(asset => asset.Id == row.AssetId && asset.IsActive)
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null
                            || context.Assets.Any(asset => asset.Id == row.AssetId && asset.FacilityId == grant.FacilityId))
                        && (Planners.Contains(grant.Role)
                            || (member.Id == row.InspectorId && Viewers.Contains(grant.Role))))),
            cancellationToken);

    /// <summary>The same for a certificate, only for whoever plans at the site. A renewal starts the next reminder.</summary>
    private async Task<bool> MayHearOfCertificateAsync(
        Guid userId, Guid certificateId, CancellationToken cancellationToken) =>
        await context.Certificates.AnyAsync(
            row => row.Id == certificateId && row.NextNoticeAt == null
                && context.Assets.Any(asset => asset.Id == row.AssetId && asset.IsActive
                    && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                        && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                            && (grant.FacilityId == null || grant.FacilityId == asset.FacilityId)
                            && Planners.Contains(grant.Role)))),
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

    /// <summary>A round of cleaning is for whoever plans there or is responsible for one of its places.</summary>
    private Task<bool> MayHearOfRoundAsync(Guid userId, Guid roundId, CancellationToken cancellationToken) =>
        context.CleaningRounds.AnyAsync(
            row => row.RoundId == roundId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId)
                        && (Planners.Contains(grant.Role)
                            || (Viewers.Contains(grant.Role) && context.InspectionRoundCheckpoints.Any(
                                stop => stop.RoundId == roundId && stop.AssigneeId == member.Id))))),
            cancellationToken);
}
