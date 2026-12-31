using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <param name="IsPlanned">A rule made the work. Such work is never a fault, whatever its kind says.</param>
/// <param name="KindId">What broke: the kind of failure of the standstill, or else the category of the request.</param>
internal sealed record FaultTrait(bool IsFault, bool IsPlanned, Guid? KindId, string? Kind);

/// <summary>The one answer to what a fault is, for every view that counts faults (ADR-0078).</summary>
public sealed class OperationFaults(ProteoDbContext context)
{
    private static readonly Dictionary<string, OperationTerm> Groups = new(StringComparer.Ordinal)
    {
        ["preventive"] = OperationTerm.WorkOfMaintenance,
        ["predictive"] = OperationTerm.WorkOfMaintenance,
        ["periodic"] = OperationTerm.WorkOfMaintenance,
        ["calibration"] = OperationTerm.WorkOfMeasurement,
        ["condition_monitoring"] = OperationTerm.WorkOfMeasurement,
        ["inspection"] = OperationTerm.WorkOfInspection,
        ["compliance"] = OperationTerm.WorkOfInspection,
        ["corrective"] = OperationTerm.WorkOnFault,
        ["emergency"] = OperationTerm.WorkOnFault,
        ["downtime"] = OperationTerm.WorkOnFault,
    };

    /// <summary>
    /// Work of a rule is never a fault, whatever its type. The way of failing that somebody recorded with the stop says more
    /// than the category of the request, so it comes first.
    /// </summary>
    internal async Task<Dictionary<Guid, FaultTrait>> ReadAsync(
        List<WorkOrder> rows, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var planned = await context.MaintenanceOccurrences
            .Where(row => row.WorkOrderId != null && ids.Contains(row.WorkOrderId.Value))
            .Select(row => row.WorkOrderId!.Value).ToHashSetAsync(cancellationToken);
        var stops = (await (
            from stop in context.Downtimes
            where !stop.IsPlanned && stop.WorkOrderId != null && ids.Contains(stop.WorkOrderId.Value)
            join mode in context.FailureModes on stop.FailureModeId equals mode.Id into modes
            from mode in modes.DefaultIfEmpty()
            orderby stop.StartedAt descending, stop.Id
            select new { WorkOrderId = stop.WorkOrderId!.Value, stop.FailureModeId, Mode = mode == null ? null : mode.Name })
            .ToListAsync(cancellationToken)).ToLookup(stop => stop.WorkOrderId);
        var typeIds = rows.Select(row => row.WorkTypeId).Distinct().ToList();
        var types = await context.WorkTypes.Where(row => typeIds.Contains(row.Id))
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name)).ToDictionaryAsync(row => row.Id, cancellationToken);
        var categoryIds = rows.Select(row => row.CategoryId).OfType<Guid>().Distinct().ToList();
        var categories = await context.RequestCategories.Where(row => categoryIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        return rows.ToDictionary(row => row.Id, row =>
        {
            var isPlanned = row.RecursFromId is not null || planned.Contains(row.Id);
            var mode = stops[row.Id].FirstOrDefault(stop => stop.FailureModeId is not null);
            return new FaultTrait(
                IsFault: !isPlanned && row.Status is not WorkOrderStatus.Cancelled
                    && (stops[row.Id].Any() || GroupOf(types[row.WorkTypeId]) is OperationTerm.WorkOnFault),
                isPlanned, mode?.FailureModeId ?? row.CategoryId,
                mode?.Mode ?? (row.CategoryId is { } category ? categories.GetValueOrDefault(category) : null));
        });
    }

    internal static OperationTerm GroupOf(WorkTypeReference type) =>
        type.Key is { } key && Groups.TryGetValue(key, out var group) ? group : OperationTerm.OtherWork;
}
