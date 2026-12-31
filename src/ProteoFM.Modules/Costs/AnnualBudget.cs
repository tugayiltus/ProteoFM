using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Costs;

/// <summary>
/// The plan of a year in one currency, for one or more sites. What is planned stands in its versions (ADR-0075).
/// </summary>
public sealed class AnnualBudget : ITenantOwned
{
    public const string Subject = "annual_budget";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required int Year { get; init; }

    public required string Currency { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

public enum AnnualBudgetState
{
    /// <summary>Its amounts can still be changed. It counts for nothing.</summary>
    Draft,

    /// <summary>The plan that holds. It never changes; another plan needs another version.</summary>
    Approved,

    /// <summary>It held until a later version was approved.</summary>
    Replaced,
}

/// <summary>One version of the plan. A budget has at most one draft and one approved version.</summary>
public sealed class AnnualBudgetVersion : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid BudgetId { get; init; }

    public required int Number { get; init; }

    public AnnualBudgetState State { get; set; }

    /// <summary>Why the plan changes. The first version needs none.</summary>
    public string? Reason { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public Guid? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public DateTimeOffset? ReplacedAt { get; set; }
}

/// <summary>What one site may spend on one kind of cost in one month. A month without a line has nothing planned.</summary>
public sealed class AnnualBudgetLine : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid BudgetId { get; init; }

    public required int VersionNumber { get; init; }

    public required Guid FacilityId { get; init; }

    public required CostKind Kind { get; init; }

    /// <summary>1 to 12, in the time zone of the site.</summary>
    public required int Month { get; init; }

    public required decimal Amount { get; init; }
}
