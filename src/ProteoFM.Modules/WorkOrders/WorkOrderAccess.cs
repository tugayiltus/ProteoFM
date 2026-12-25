using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Tells whether a member sees a work order now. Runs inside a tenant session, also in the worker.</summary>
public sealed class WorkOrderAccess(ProteoDbContext context, WorkOrderReader reader)
{
    public async Task<bool> CanSeeAsync(Guid userId, Guid workOrderId, CancellationToken cancellationToken)
    {
        var grants = await context.ReadGrantsAsync(userId, cancellationToken);
        return AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is not null
            && await reader.Visible(grants, userId).AnyAsync(row => row.Id == workOrderId, cancellationToken);
    }
}
