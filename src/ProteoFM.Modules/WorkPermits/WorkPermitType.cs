using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkPermits;

/// <summary>A kind of dangerous work. It has either a key of the system or a name of the organization.</summary>
public sealed class WorkPermitType : ITenantOwned
{
    /// <summary>Every organization has each of them once, without a published version.</summary>
    public static readonly IReadOnlyList<string> SystemKeys = ["hot_work", "work_at_height", "confined_space"];

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Names a type of the system. The client translates it.</summary>
    public string? Key { get; init; }

    /// <summary>Set exactly when there is no key.</summary>
    public string? Name { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>What the next version will say. Null before somebody writes it.</summary>
    public string? Draft { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>What a type says since it was published. It never changes, so a permit keeps the measures it was given for.</summary>
public sealed class WorkPermitTypeVersion : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PermitTypeId { get; init; }

    public required int Number { get; init; }

    public required string Terms { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }

    public required Guid PublishedBy { get; init; }
}

/// <summary>
/// Work that needs a permit of a type: every work of a kind, every work of a category, or one work order. The need of one work
/// order is never deleted. When somebody lifts it, the record says who and why.
/// </summary>
public sealed class WorkPermitRequirement : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PermitTypeId { get; init; }

    public Guid? WorkTypeId { get; init; }

    public Guid? CategoryId { get; init; }

    public Guid? WorkOrderId { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Set when the work does not need the permit any more.</summary>
    public DateTimeOffset? LiftedAt { get; set; }

    /// <summary>This person never works on it.</summary>
    public Guid? LiftedBy { get; set; }

    public string? LiftReason { get; set; }
}
