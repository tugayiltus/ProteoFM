using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.PersonalData;

/// <summary>Ends the access of a person to one organization, no matter who ends it.</summary>
public sealed class MembershipEnd(
    ProteoDbContext context, MemberAccessNotice notice, EventRecorder events, PersonalDataClearing clearing,
    VisitCloser visitCloser)
{
    public const string Subject = "member";

    /// <summary>
    /// The caller holds the organization. The membership stays as a record, so that the history of the work keeps
    /// its people, and the person can come back unless the personal data was cleared.
    /// </summary>
    internal async Task EndAsync(
        Membership member, string action, Guid actorId, CancellationToken cancellationToken)
    {
        await context.RequireOtherAdministratorsAsync(member, cancellationToken);
        await context.Sessions.Where(row => row.UserId == member.UserId).ExecuteDeleteAsync(cancellationToken);
        // The notice locks the bookings of the person, and the clearing needs the work, which always comes first.
        await visitCloser.HoldWorkAsync(member.Id, cancellationToken);
        await notice.AccessChangedAsync(member.UserId, [], cancellationToken);
        member.IsActive = false;
        member.Version++;
        events.Audit(action, Subject, member.Id, actorId);
        await clearing.ClearIfDueAsync(member, actorId, cancellationToken);
    }
}

internal static class AdministratorRule
{
    /// <summary>Refuses to lose the last administrator, or the last one who can sign in without a provider.</summary>
    public static async Task RequireOtherAdministratorsAsync(
        this ProteoDbContext context, Membership member, CancellationToken cancellationToken)
    {
        var administrators = context.Memberships.Where(row => row.IsActive && context.RoleAssignments.Any(grant =>
            grant.MembershipId == row.Id && grant.Role == Role.OrgAdmin));
        if (!await administrators.AnyAsync(row => row.Id == member.Id, cancellationToken))
        {
            return;
        }

        var others = administrators.Where(row => row.Id != member.Id);
        if (!await others.AnyAsync(cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "member.last_admin");
        }

        if (member.IsEmergencyAdmin && !await others.AnyAsync(row => row.IsEmergencyAdmin, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "member.last_emergency_admin");
        }
    }
}
