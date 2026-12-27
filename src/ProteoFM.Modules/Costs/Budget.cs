using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Costs;

/// <summary>What a department may spend at a site in a period, in one currency. The amount stands in its versions.</summary>
public sealed class Budget : ITenantOwned
{
    public const string Subject = "budget";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid DepartmentId { get; init; }

    public required DateOnly StartsOn { get; init; }

    public required DateOnly EndsOn { get; init; }

    public required string Currency { get; init; }

    /// <summary>The number of the version that counts.</summary>
    public int Version { get; set; } = 1;

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>A planned amount. A change adds a version and keeps the ones before.</summary>
public sealed class BudgetVersion : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid BudgetId { get; init; }

    public required int Number { get; init; }

    public required decimal Amount { get; init; }

    public string? Reason { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
