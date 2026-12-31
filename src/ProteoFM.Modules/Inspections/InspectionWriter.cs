using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.Inspections;

/// <summary>The one way in which the person who fills an inspection changes something in it.</summary>
public sealed class InspectionWriter(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, InspectionReader reader,
    FieldRuleGate fieldRules, PermitGate permits)
{
    /// <summary>
    /// Holds the work, the round or the obligation, and the inspection, until the change is stored, so that everything the change looks at stays as it is.
    /// </summary>
    /// <param name="record">Writes down what the stored change says, in the same transaction. It cannot change the row.</param>
    internal Task<InspectionDetails> FillAsync(
        ActiveSession active, Guid id, WriteKey? key, string location, Func<Inspection, CancellationToken, Task> change,
        CancellationToken cancellationToken,
        Func<Inspection, InspectionDetails, IReadOnlyCollection<AccessGrant>, CancellationToken, Task>? record = null)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var row = await HoldAsync(active, grants, id, token);
            await change(row, token);
            row.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            var details = await reader.DescribeAsync(row, grants, active.UserId, token);
            if (record is not null)
            {
                await record(row, details, grants, token);
            }

            return details;
        }, cancellationToken);
    }

    /// <summary>The work or the round first, as everywhere, so that two transactions never wait for each other.</summary>
    internal async Task<Inspection> HoldAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid id, CancellationToken cancellationToken)
    {
        var holder = await context.Inspections.Where(row => row.Id == id)
            .Select(row => new
            {
                WorkOrderId = row.WorkOrderId ?? context.LastControls.Where(control => control.Id == row.LastControlId)
                    .Select(control => (Guid?)control.WorkOrderId).SingleOrDefault(),
                RoundId = context.InspectionRoundCheckpoints.Where(stop => stop.Id == row.RoundCheckpointId)
                    .Select(stop => (Guid?)stop.RoundId).SingleOrDefault(),
                ObligationId = context.EnvironmentPeriods.Where(period => period.Id == row.EnvironmentPeriodId)
                    .Select(period => (Guid?)period.ObligationId).SingleOrDefault(),
            }).SingleOrDefaultAsync(cancellationToken);
        if (holder?.WorkOrderId is { } workId)
        {
            await context.LockWorkOrderAsync(workId, cancellationToken);
        }

        if (holder?.RoundId is { } roundId)
        {
            await context.LockRoundAsync(roundId, cancellationToken);
        }

        if (holder?.ObligationId is { } obligationId)
        {
            await context.LockEnvironmentObligationAsync(obligationId, cancellationToken);
        }

        await context.LockInspectionAsync(id, cancellationToken);
        var row = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        if (!await reader.IsFilledByAsync(row, grants, active.UserId, cancellationToken))
        {
            throw InspectionRefusals.Forbidden();
        }

        if (!await reader.TakesAnswersAsync(row, cancellationToken))
        {
            throw InspectionRefusals.WrongStatus();
        }

        await permits.RequireStepAsync(row.WorkOrderId, active.UserId, cancellationToken);
        await fieldRules.RequireStepAsync(row.WorkOrderId, active.UserId, cancellationToken);
        return row;
    }
}
