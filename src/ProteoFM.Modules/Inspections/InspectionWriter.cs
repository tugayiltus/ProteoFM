using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>The one way in which the person who fills an inspection changes something in it.</summary>
public sealed class InspectionWriter(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, InspectionReader reader,
    FieldRuleGate fieldRules)
{
    /// <summary>
    /// Holds the work and the inspection until the change is stored, so that everything the change looks at stays as it is.
    /// </summary>
    internal Task<InspectionDetails> FillAsync(
        ActiveSession active, Guid id, WriteKey? key, string location, Func<Inspection, CancellationToken, Task> change,
        CancellationToken cancellationToken)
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
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The work first, as everywhere, so that two transactions never wait for each other.</summary>
    internal async Task<Inspection> HoldAsync(
        ActiveSession active, IReadOnlyCollection<Grant> grants, Guid id, CancellationToken cancellationToken)
    {
        if (await context.Inspections.Where(row => row.Id == id).Select(row => row.WorkOrderId)
            .SingleOrDefaultAsync(cancellationToken) is { } workId)
        {
            await context.LockWorkOrderAsync(workId, cancellationToken);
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

        await fieldRules.RequireStepAsync(row.WorkOrderId, active.UserId, cancellationToken);
        return row;
    }
}
