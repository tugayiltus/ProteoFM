using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Findings;

/// <summary>Which failed items get corrective work at the hand-in, without anybody pressing a button.</summary>
public enum AutomaticWork
{
    Never,
    CriticalOnly,
    EveryFailure,
}

/// <summary>The rule of an organization. Without a row nothing is made.</summary>
public sealed class FindingRule : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "finding_rule";

    /// <summary>An organization has one rule at most.</summary>
    public required Guid TenantId { get; init; }

    public required AutomaticWork AutomaticWork { get; set; }

    /// <summary>Who chose this last. The work that the rule makes names this person as its author.</summary>
    public required Guid ChangedBy { get; set; }

    public required DateTimeOffset ChangedAt { get; set; }

    public int Version { get; set; } = 1;
}
