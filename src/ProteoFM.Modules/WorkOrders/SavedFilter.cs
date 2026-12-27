using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// What a person looks for in the list of the work. It holds the choice and no result, so it shows nothing that the
/// person may not see on the day they open it.
/// </summary>
/// <param name="Today">True for the present day. Not together with the days.</param>
/// <param name="From">The first day.</param>
/// <param name="To">The last day.</param>
public sealed record SavedWorkFilter(
    string? Search = null, WorkOrderStatus? Status = null, WorkPriority? Priority = null, Guid? FacilityId = null,
    Guid? AssetId = null, Guid? TeamId = null, Guid? DepartmentId = null, Guid? AssigneeId = null,
    Guid? WorkTypeId = null, Guid? CategoryId = null, bool? Unassigned = null, bool? IsRequest = null,
    WorkOrderGroup? Group = null, WorkMeasure? Measure = null, WorkSource? Source = null, WorkStage? Stage = null,
    bool? Today = null, DateOnly? From = null, DateOnly? To = null, WorkColumn? Column = null);

/// <summary>A filter with a name. It belongs to one person, and nobody else reads it.</summary>
public sealed class SavedFilter : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required string Name { get; set; }

    public required SavedWorkFilter Filter { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
