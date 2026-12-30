using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.LocationSharing;

/// <summary>Who of those with the right may look.</summary>
public enum SharingAudience
{
    /// <summary>Whoever holds the right at the site of the shift.</summary>
    Site,

    /// <summary>Only those who hold the right in the whole organization.</summary>
    Organization,
}

/// <summary>
/// One decision of the organization about live positions. Nobody changes a decision: the next one gets the next number, so
/// a consent always names the words that the person has read (ADR-0074). The one with the highest number applies.
/// </summary>
public sealed class SharingPolicy : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required int Number { get; init; }

    /// <summary>Why the organization collects positions. Empty, like all terms, when this decision ends the collection.</summary>
    public string? Purpose { get; init; }

    public SharingAudience? Audience { get; init; }

    /// <summary>The shortest time between two positions that are kept.</summary>
    public int? SamplingSeconds { get; init; }

    /// <summary>How long after its measurement a position is kept.</summary>
    public int? RetentionHours { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }
}
