using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What people and the worker do in the same way with the rules that make work again.</summary>
internal static class RecurrenceQueries
{
    public static async Task<TimeZoneInfo> FindZoneAsync(
        this ProteoDbContext context, Guid facilityId, CancellationToken cancellationToken) =>
        TimeZoneInfo.FindSystemTimeZoneById(await context.Facilities.Where(site => site.Id == facilityId)
            .Select(site => site.TimeZone).SingleAsync(cancellationToken));

    /// <summary>Nobody ended the rule by hand, so no person stands beside it.</summary>
    public static void AuditRecurrenceEnd(this EventRecorder events, Recurrence rule) => events.Audit(
        "work_order.recurrence_ended", WorkOrder.Subject, rule.SourceId, null, new { version = rule.Number });
}
