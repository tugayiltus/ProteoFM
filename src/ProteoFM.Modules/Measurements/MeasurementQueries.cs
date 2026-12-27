using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Measurements;

internal static class MeasurementQueries
{
    public static IQueryable<Location> LocationsWithin(this ProteoDbContext context, AccessScope scope)
    {
        var seesAll = scope.IsWholeOrganization;
        var sites = scope.FacilityIds ?? [];
        return context.Locations.Where(row => seesAll || sites.Contains(row.FacilityId));
    }

    /// <summary>The work that asked for a reading of this measurement, and the work that its alarms made.</summary>
    public static IQueryable<WorkOrder> OfMeasurement(
        this IQueryable<WorkOrder> rows, ProteoDbContext context, Guid meterId) => rows.Where(work =>
        context.MeterReadingTasks.Any(row => row.WorkOrderId == work.Id && row.MeterId == meterId)
        || context.MeasurementAlarms.Any(row => row.WorkOrderId == work.Id && row.MeterId == meterId));

    /// <summary>The readings that wait for a planner.</summary>
    public static IQueryable<MeterReading> WaitingReadings(this ProteoDbContext context) =>
        context.MeterReadings.Where(row => row.ReviewReason != null
            && !context.MeasurementReviews.Any(review => review.ReadingId == row.Id));
}
