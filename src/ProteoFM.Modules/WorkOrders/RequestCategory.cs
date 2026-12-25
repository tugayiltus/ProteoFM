using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What a request is about, such as water or heating.</summary>
public sealed class RequestCategory : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; set; }

    /// <summary>What a new request of this category starts with.</summary>
    public required WorkPriority Priority { get; set; }

    /// <summary>Work of this category is delivered with a photo of the person who did it.</summary>
    public bool RequiresPhoto { get; set; }

    public bool RequiresClosureCode { get; set; }

    /// <summary>The time that has to be recorded before the work is delivered.</summary>
    public int? LeastMinutes { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
