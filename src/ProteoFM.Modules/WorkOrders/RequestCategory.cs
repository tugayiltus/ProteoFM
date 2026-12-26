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

    /// <summary>The category above this one. Empty for one at the top.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>The order among the categories with the same parent.</summary>
    public int Position { get; set; }

    public string? Description { get; set; }

    /// <summary>The name of a symbol that the client knows.</summary>
    public string? Icon { get; set; }

    /// <summary>
    /// Only the teams of <see cref="RequestCategoryTeam"/> and the person who asked read what belongs to it. It never goes
    /// back to false, because the content was entered under this promise.
    /// </summary>
    public bool IsSensitive { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>A team that handles the requests of a sensitive category in the facility of the team.</summary>
public sealed class RequestCategoryTeam : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid CategoryId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid TeamId { get; init; }
}
