using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Meters;

/// <summary>Runs a change of one meter: once for each key, alone on the meter, and with the work that follows from it.</summary>
public sealed class MeterWriter(
    ProteoDbContext context, OrganizationAccess access, MeterReader reader, MeterSettlement settlement,
    IdempotencyGuard idempotency)
{
    /// <param name="active">The person.</param>
    /// <param name="permission">What the person needs at the site of the asset.</param>
    /// <param name="id">The meter.</param>
    /// <param name="version">The version that the person saw, or null when it does not matter.</param>
    /// <param name="key">Lets the request count once.</param>
    /// <param name="location">Where a repeated request finds the result.</param>
    /// <param name="change">The change. It is saved before the rules are looked at.</param>
    /// <param name="cancellationToken">Stops the change.</param>
    internal Task<MeterDetails> ChangeAsync(
        ActiveSession active, Permission permission, Guid id, int? version, WriteKey? key, string location,
        Func<Meter, AccessScope, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, permission, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);

            // The rights stay as they are until the end. Two readings of one meter wait for each other.
            var scope = AccessRules.ScopeOf(await context.HoldGrantsAsync(active, token), permission)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            await context.Database.ExecuteSqlAsync($"SELECT 1 FROM org.meters WHERE id = {id} FOR UPDATE", token);
            var meter = await reader.Within(scope).AsTracking().SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (version is not null && meter.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(meter, scope, token);
            meter.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            if (meter.IsActive)
            {
                await settlement.SettleAsync(meter, token);
                await context.SaveOrRejectAsync("version.conflict", token);
            }

            return await reader.DescribeAsync(active.UserId, scope, meter, token);
        }, cancellationToken);
}
