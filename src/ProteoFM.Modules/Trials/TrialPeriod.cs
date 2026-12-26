using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Trials;

/// <summary>The one trial of an organization. Its dates are those that were shown at the start.</summary>
public sealed class TrialPeriod : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Null means without a limit. Nothing deletes data on this day.</summary>
    public required DateTimeOffset? DataKeptUntil { get; init; }

    /// <summary>The account of the administrator who started it.</summary>
    public required Guid StartedBy { get; init; }

    /// <summary>When the operator let the organization go on without the limits of a trial.</summary>
    public DateTimeOffset? ContinuedAt { get; set; }
}
