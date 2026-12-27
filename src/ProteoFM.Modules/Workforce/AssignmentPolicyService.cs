using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Workforce;

/// <param name="Version">0 while nobody has made a choice. Then the assistant is off.</param>
public sealed record AssignmentPolicyItem(Guid FacilityId, AssignmentMode Mode, int Version);

public sealed record AssignmentPolicyChange(
    [property: JsonRequired] int Version, [property: JsonRequired] AssignmentMode Mode);

/// <summary>Keeps what the assistant may do in each site.</summary>
public sealed class AssignmentPolicyService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "assignment_policy";

    public Task<AssignmentPolicyItem> ReadAsync(
        ActiveSession active, Guid facilityId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            WorkforceService.RequireScope(scope, facilityId);
            return await context.ReadPolicyAsync(facilityId, token);
        }, cancellationToken);

    public Task<AssignmentPolicyItem> ChangeAsync(
        ActiveSession active, Guid facilityId, AssignmentPolicyChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        if (!Enum.IsDefined(change.Mode))
        {
            throw FieldChecks.NotSupported("mode");
        }

        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await ShiftService.RequireFacilityAsync(context, scope, facilityId, token);
            var policy = await context.AssignmentPolicies.SingleOrDefaultAsync(
                row => row.FacilityId == facilityId, token);
            if ((policy?.Version ?? 0) != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (policy is null)
            {
                policy = new AssignmentPolicy
                {
                    TenantId = active.TenantId,
                    FacilityId = facilityId,
                    Mode = change.Mode,
                    NextRunAt = clock.GetUtcNow(),
                };
                context.Add(policy);
            }
            else
            {
                policy.Mode = change.Mode;
                policy.NextRunAt = clock.GetUtcNow();
                policy.Version++;
            }

            events.Audit(
                "assignment_policy.changed", Subject, facilityId, active.UserId, new { Mode = change.Mode.ToString() });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return new AssignmentPolicyItem(facilityId, policy.Mode, policy.Version);
        }, cancellationToken);
    }
}

internal static class AssignmentPolicyQueries
{
    /// <summary>The choice of the site. A site without a record is off.</summary>
    public static async Task<AssignmentPolicyItem> ReadPolicyAsync(
        this ProteoDbContext context, Guid facilityId, CancellationToken cancellationToken) =>
        await context.AssignmentPolicies.AsNoTracking().Where(row => row.FacilityId == facilityId)
            .Select(row => new AssignmentPolicyItem(row.FacilityId, row.Mode, row.Version))
            .SingleOrDefaultAsync(cancellationToken)
        ?? new AssignmentPolicyItem(facilityId, AssignmentMode.Off, 0);
}
