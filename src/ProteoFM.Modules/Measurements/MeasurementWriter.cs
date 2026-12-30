using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Measurements;

/// <summary>A measurement that nobody else changes until the request ends.</summary>
/// <param name="Meter">The gauge.</param>
/// <param name="Definition">What makes it a measurement.</param>
/// <param name="Grants">The rights of the person, held until the end.</param>
/// <param name="Scope">The sites in which the person may do this.</param>
internal sealed record HeldMeasurement(
    Meter Meter, MeasurementDefinition Definition, IReadOnlyCollection<AccessGrant> Grants, AccessScope Scope);

/// <param name="Reading">The reading that counts from now on.</param>
/// <param name="AskedBy">The work that asked for it.</param>
internal sealed record NewPresent(MeterReading Reading, Guid? AskedBy);

/// <summary>Runs a change of one measurement: once for each key, alone on it, and with the alarm that follows from it.</summary>
public sealed class MeasurementWriter(
    ProteoDbContext context, OrganizationAccess access, MeasurementReader reader, MeasurementSettlement settlement,
    IdempotencyGuard idempotency)
{
    /// <param name="active">The person.</param>
    /// <param name="permission">What the person needs at the site.</param>
    /// <param name="id">The measurement.</param>
    /// <param name="version">The version that the person saw, or null when it does not matter.</param>
    /// <param name="key">Lets the request count once.</param>
    /// <param name="location">Where a repeated request finds the result.</param>
    /// <param name="change">The change. It gives back the reading that has to be compared with the limits.</param>
    /// <param name="cancellationToken">Stops the change.</param>
    internal Task<MeasurementDetails> ChangeAsync(
        ActiveSession active, Permission permission, Guid id, int? version, WriteKey? key, string location,
        Func<HeldMeasurement, CancellationToken, Task<NewPresent?>> change, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var scope = AccessRules.ScopeOf(grants, permission)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var meter = await context.HoldAsync(reader.Within(scope), id, version, token);
            var definition = await context.MeasurementDefinitions.SingleAsync(row => row.MeterId == id, token);
            var present = await change(new HeldMeasurement(meter, definition, grants, scope), token);

            // A reading that was sent before changes nothing.
            if (context.ChangeTracker.HasChanges())
            {
                meter.Version++;
            }

            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            if (present is not null)
            {
                await settlement.JudgeAsync(meter, present.Reading, present.AskedBy, token);
                await context.SaveOrRejectAsync("version.conflict", token);
            }

            return await reader.DescribeAsync(active.UserId, grants, meter, token);
        }, cancellationToken);
}
