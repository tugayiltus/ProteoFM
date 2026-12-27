using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Purchasing;

internal static class PurchaseOrderNumbers
{
    /// <summary>
    /// Takes the next number of the organization, in the transaction that saves the order. Others wait for it, and a
    /// rollback gives the number back.
    /// </summary>
    public static async Task<(int Year, int Sequence)> TakeOrderNumberAsync(
        this ProteoDbContext context, Guid tenantId, TimeProvider clock, CancellationToken cancellationToken)
    {
        var year = (await context.TodayAsync(clock, cancellationToken)).Year;
        var taken = await context.Database.SqlQuery<int>(
            $"""
            INSERT INTO org.purchase_order_counters AS counter (tenant_id, year, last) VALUES ({tenantId}, {year}, 1)
            ON CONFLICT (tenant_id, year) DO UPDATE SET last = counter.last + 1
            RETURNING last AS "Value"
            """).ToListAsync(cancellationToken);
        return (year, taken[0]);
    }
}
