using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.FieldService;

internal static class ServiceCallRules
{
    /// <summary>Only calls and requests stand in the list of the call centre, and only they are changed there.</summary>
    internal static IQueryable<WorkOrder> OnlyCalls(this IQueryable<WorkOrder> rows, ProteoDbContext context) =>
        rows.Where(row => row.IsRequest || context.ServiceCalls.Any(call => call.WorkOrderId == row.Id));
}
