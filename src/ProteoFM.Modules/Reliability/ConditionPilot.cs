using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Reliability;

/// <summary>
/// A run in which a person looked how well one channel of a machine would have warned before its failures. It keeps its
/// inputs, the version of the method and the result, and it is never changed. Nothing else reads it: no plan, no work and no
/// limit follows from it (ADR-0087).
/// </summary>
public sealed class ConditionPilot : ITenantOwned
{
    public const string Subject = "condition_pilot";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The channel. Its meter names the machine, and neither ever changes.</summary>
    public required Guid ChannelId { get; init; }

    public required DateOnly FromDay { get; init; }

    /// <summary>The last day. It was over when the run was started.</summary>
    public required DateOnly ToDay { get; init; }

    public required string Method { get; init; }

    public required int MethodVersion { get; init; }

    /// <summary>The unit of the meter at the time of the run, in which all values stand.</summary>
    public required string Unit { get; init; }

    public required PilotInputs Inputs { get; init; }

    /// <summary>Tells the same inputs and the same work again without reading them.</summary>
    public required byte[] InputHash { get; init; }

    public required PilotResult Result { get; init; }

    /// <summary>
    /// The work whose end is part of the inputs, in order. Only a person who may see each of them sees the run.
    /// </summary>
    public required List<Guid> WorkIds { get; init; }

    /// <summary>
    /// Whether a downtime has work that the person who started the run may not see. Then the end of the repair is unknown,
    /// and only the downtime itself was left out of the normal time.
    /// </summary>
    public required bool IsWithoutRepairs { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
