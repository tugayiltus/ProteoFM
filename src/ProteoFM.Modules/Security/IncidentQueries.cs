using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Security;

internal static class IncidentQueries
{
    /// <summary>
    /// Waits for a handover of the facility that is being accepted at this moment. So an incident is either seen by the
    /// receiver or recorded after the handover, and never in between.
    /// </summary>
    public static Task ShareHandoverAsync(
        this ProteoDbContext context, Guid facilityId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM org.security_handovers
            WHERE facility_id = {facilityId} AND accepted_at IS NULL AND withdrawn_at IS NULL FOR SHARE
            """, cancellationToken);

    public static Task LockHandoverAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.security_handovers WHERE id = {id} FOR UPDATE", cancellationToken);

    public static Task LockIncidentAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.security_incidents WHERE id = {id} FOR UPDATE", cancellationToken);

    public static Task LockOpenIncidentsAsync(
        this ProteoDbContext context, Guid facilityId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM org.security_incidents
            WHERE facility_id = {facilityId} AND state <> 'Closed' ORDER BY id FOR UPDATE
            """, cancellationToken);

    /// <summary>The scope of a permission, or the refusal that every page of the security desk gives without it.</summary>
    public static AccessScope Require(this IReadOnlyCollection<AccessGrant> grants, Permission permission) =>
        AccessRules.ScopeOf(grants, permission) ?? throw SecurityRefusals.Forbidden();

    /// <summary>Whoever opens the incidents of a facility and plans its work supervises its guards.</summary>
    public static bool Supervises(this IReadOnlyCollection<AccessGrant> grants, Guid facilityId) =>
        AccessRules.IsAllowed(grants, Permission.HandleIncidents, facilityId)
        && AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId);
}
