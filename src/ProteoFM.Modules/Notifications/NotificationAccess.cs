using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>Decides whether the worker may tell somebody about a piece of work, a finding, a control, a certificate or a file now.</summary>
public sealed class NotificationAccess(ProteoDbContext context, WorkOrderAccess people)
{
    /// <summary>True for a result that the person reads in the portal, not in the work orders.</summary>
    internal static bool IsForRequester(NotificationKind kind) =>
        kind is NotificationKind.RequestApproved or NotificationKind.RequestRejected;

    internal async Task<bool> MayReadAsync(
        Guid userId, Guid? workOrderId, Guid? findingId, Guid? controlPlanId, Guid? certificateId,
        Guid? roundId, NotificationKind kind, CancellationToken cancellationToken)
    {
        if (controlPlanId is { } plan)
        {
            return await MayHearOfControlAsync(userId, plan, cancellationToken);
        }

        if (certificateId is { } certificate)
        {
            return await MayHearOfCertificateAsync(userId, certificate, cancellationToken);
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
