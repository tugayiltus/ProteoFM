using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Asks the worker to tell the new administrator.</summary>
public sealed record AdministrationReceivedEvent(Guid UserId);

/// <summary>
/// Gives another member the administration of the organization, so that the last administrator can leave. The person who
/// hands over keeps the own role until then, so the organization is never without an administrator.
/// </summary>
public sealed class AdministrationHandover(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    MemberAccessNotice notice, TimeProvider clock)
{
    public const string ReceivedEvent = "member.administration_received";
    private const string Subject = "member";

    /// <param name="active">The administrator who hands over.</param>
    /// <param name="id">The membership of the successor.</param>
    /// <param name="version">The version of the successor that the administrator saw.</param>
    /// <param name="key">Makes a repeat safe.</param>
    /// <param name="collection">The address of the members.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    public Task<bool> HandOverAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.AssignRoles, async token =>
        {
            await idempotency.EnterAsync(key, token);
            if (!(await access.LockAsync(active, Permission.AssignRoles, token)).IsWholeOrganization)
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var successor = await context.Memberships.SingleOrDefaultAsync(
                    row => row.Id == id && row.VendorId == null, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (successor.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (successor.UserId == active.UserId || !successor.IsActive)
            {
                throw new RejectedException(RejectionKind.Conflict, "member.handover_not_possible");
            }

            var administrator = new Grant(Role.OrgAdmin, null);
            await access.RequireHeldAsync(active, [administrator], token);
            var grants = await context.ReadGrantsAsync(successor.UserId, token);
            var isAdministrator = grants.Contains(administrator);
            var becomesEmergencyAdmin = !successor.IsEmergencyAdmin && await context.Memberships.AnyAsync(
                row => row.UserId == active.UserId && row.IsEmergencyAdmin, token);
            if (isAdministrator && !becomesEmergencyAdmin)
            {
                throw new RejectedException(RejectionKind.Conflict, "member.already_administrator");
            }

            // Without an own password the person could not sign in when the provider of the organization is down.
            if (becomesEmergencyAdmin && !await context.MemberProfiles.AnyAsync(
                row => row.UserId == successor.UserId && row.NormalizedUserName != null, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "member.handover_needs_password");
            }

            if (!isAdministrator)
            {
                context.Add(new RoleAssignment
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    MembershipId = id,
                    Role = Role.OrgAdmin,
                    CreatedAt = clock.GetUtcNow(),
                });
                await notice.AccessChangedAsync(successor.UserId, [.. grants, administrator], token);
            }

            successor.IsEmergencyAdmin |= becomesEmergencyAdmin;
            successor.Version++;
            events.Audit(
                "member.administration_handed_over", Subject, id, active.UserId,
                new { IsEmergencyAdmin = successor.IsEmergencyAdmin });
            events.Publish(
                ReceivedEvent, $"{id}:{successor.Version}", new AdministrationReceivedEvent(successor.UserId));
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return true;
        }, cancellationToken);
    }
}
