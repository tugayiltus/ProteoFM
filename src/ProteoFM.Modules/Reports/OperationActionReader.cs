using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// Says for the works of one page what the reader may do in them (ADR-0078). It asks the rules that the steps themselves use,
/// and it changes nothing.
/// </summary>
public sealed class OperationActionReader(ProteoDbContext context, WorkOrderReader works, PermitGate permits)
{
    internal async Task<Dictionary<Guid, OperationActions>> ReadAsync(
        OperationQuestion question, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var (grants, userId) = (question.Grants, question.UserId);
        var rows = await works.Visible(grants, userId).AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToListAsync(cancellationToken);
        var calls = await context.WorkOrders.OnlyCalls(context).Where(row => ids.Contains(row.Id)).Select(row => row.Id)
            .ToListAsync(cancellationToken);

        // Nobody works on two things at once.
        var isBusy = await context.TimeEntries.AnyAsync(
            entry => entry.UserId == userId && entry.EndedAt == null, cancellationToken);
        var actions = new Dictionary<Guid, OperationActions>();
        foreach (var row in rows)
        {
            var isCall = calls.Contains(row.Id);
            var goesOn = !isBusy && WorkOrderRules.Allows(row.Status, WorkOrderAction.Resume)
                && await works.IsWorkerAsync(row, grants, userId, cancellationToken)
                && !await permits.HasGapAsync(row, userId, cancellationToken);
            var letsGoOn = isCall && row.Status == WorkOrderStatus.OnHold
                && WorkOrderReader.MayPlan(row, grants, WorkOrderAction.Resume)
                && !await permits.HasGapAsync(row, null, cancellationToken);
            actions[row.Id] = new OperationActions(
                row.Version, isCall, WorkOrderReader.MayPlan(row, grants, WorkOrderAction.Assign), goesOn, letsGoOn,
                WorkOrderReader.MayPlan(row, grants, WorkOrderAction.Postpone),
                WorkOrderReader.MayPlan(row, grants, WorkOrderAction.Cancel));
        }

        return actions;
    }
}
