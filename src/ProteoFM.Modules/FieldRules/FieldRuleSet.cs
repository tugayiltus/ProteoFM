using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

/// <summary>The draft of the conditions for one type of work.</summary>
public sealed class FieldRuleSet : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid WorkTypeId { get; init; }

    /// <summary>The conditions as <see cref="FieldRuleJson"/> writes them.</summary>
    public required string Draft { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>Published conditions. They never change, because work was created with them.</summary>
public sealed class FieldRuleVersion : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkTypeId { get; init; }

    public required int Number { get; init; }

    public required string Definition { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }

    public required Guid PublishedBy { get; init; }
}
