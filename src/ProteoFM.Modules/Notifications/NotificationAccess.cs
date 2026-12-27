using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>Decides whether the worker may tell somebody about a piece of work, a finding, a control, a certificate or a file now.</summary>
public sealed class NotificationAccess(ProteoDbContext context, WorkOrderAccess people)
{
    private static readonly List<Role> Planners = AccessRules.RolesWith(Permission.ManageWorkOrders);

    private static readonly List<Role> Viewers = AccessRules.RolesWith(Permission.ViewWorkOrders);

    private static readonly List<Role> Guards = AccessRules.RolesWith(Permission.HandleIncidents);

    /// <summary>True for a result that the person reads in the portal, not in the work orders.</summary>
    internal static bool IsForRequester(NotificationKind kind) =>
        kind is NotificationKind.RequestApproved or NotificationKind.RequestRejected;

    internal async Task<bool> MayReadAsync(
        Guid userId, Guid? workOrderId, Guid? findingId, Guid? controlPlanId, Guid? certificateId,
        Guid? roundId, Guid? patrolRoundId, Guid? incidentId, Guid? environmentObligationId, NotificationKind kind,
        CancellationToken cancellationToken)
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
            .Select(row => new NotificationPreferences(row.Comments, row.Mentions, row.Overdue, row.Status, row.Email))
            .SingleOrDefaultAsync(cancellationToken) ?? NotificationPreferences.Default;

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
    /// handed over or verified, also when the message has waited. It is for whoever is responsible or plans there. A limit by
    /// work type hides the finding of hidden work from its planners, but never from the responsible person.
    /// </summary>
    private async Task<bool> MayHearOfFindingAsync(Guid userId, Guid findingId, CancellationToken cancellationToken) =>
        await context.Findings.WithoutForeignSensitive(context, userId).AnyAsync(
            row => row.Id == findingId && FindingRules.Owed.Contains(row.State)
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId)
                        && ((Planners.Contains(grant.Role) && (row.WorkOrderId == null
                                || context.WorkOrders.Within(context, userId).Any(work => work.Id == row.WorkOrderId)))
                            || (member.Id == row.ResponsibleId && Viewers.Contains(grant.Role))))),
            cancellationToken);

    /// <summary>A patrol is for whoever plans there or is responsible for one of its points.</summary>
    private Task<bool> MayHearOfPatrolAsync(Guid userId, Guid patrolId, CancellationToken cancellationToken) =>
        context.PatrolRounds.AnyAsync(
            row => row.RoundId == patrolId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId)
                        && (Planners.Contains(grant.Role)
                            || (Viewers.Contains(grant.Role) && context.InspectionRoundCheckpoints.Any(
                                stop => stop.RoundId == patrolId && stop.AssigneeId == member.Id))))),
            cancellationToken);

    /// <summary>An incident is only for people with the permission for incidents at its facility.</summary>
    private Task<bool> MayHearOfIncidentAsync(Guid userId, Guid incidentId, CancellationToken cancellationToken) =>
        context.SecurityIncidents.AnyAsync(
            row => row.Id == incidentId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId)
                        && Guards.Contains(grant.Role))),
            cancellationToken);

    /// <summary>An environmental obligation is for whoever plans there or sees to it, alone or in its team.</summary>
    private Task<bool> MayHearOfEnvironmentAsync(Guid userId, Guid obligationId, CancellationToken cancellationToken) =>
        context.EnvironmentObligations.AnyAsync(
            row => row.Id == obligationId
                && context.Memberships.Any(member => member.UserId == userId && member.IsActive
                    && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == row.FacilityId)
                        && (Planners.Contains(grant.Role)
                            || (Viewers.Contains(grant.Role) && (member.Id == row.ResponsibleId
                                || context.TeamMembers.Any(
                                    one => one.TeamId == row.TeamId && one.MembershipId == member.Id)))))),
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
