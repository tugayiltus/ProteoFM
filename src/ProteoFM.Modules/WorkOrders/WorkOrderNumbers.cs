using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Gives requests and work their numbers.</summary>
public sealed class WorkOrderNumbers(ProteoDbContext context, TimeProvider clock)
{
    /// <summary>
    /// Takes the next number of the organization. Has to run in the transaction that saves the record: others wait for
    /// it, and a rollback gives the number back.
    /// </summary>
    public async Task<(int Year, int Sequence)> TakeAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var zone = await context.Tenants.Where(row => row.Id == tenantId).Select(row => row.TimeZone)
            .SingleAsync(cancellationToken);
        var year = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).Year;
        var taken = await context.Database.SqlQuery<int>(
            $"""
            INSERT INTO org.work_order_counters AS counter (tenant_id, year, last) VALUES ({tenantId}, {year}, 1)
            ON CONFLICT (tenant_id, year) DO UPDATE SET last = counter.last + 1
            RETURNING last AS "Value"
            """).ToListAsync(cancellationToken);
        return (year, taken[0]);
    }
}
