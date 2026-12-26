using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Trials;

/// <summary>A record that can belong to the samples of an organization.</summary>
public interface ISampleMarked
{
    /// <summary>The samples that it belongs to. Null for real records. It is set when the record is added and never changes.</summary>
    Guid? SampleSetId { get; }
}

/// <summary>The samples of an organization. It exists as long as one of its records does.</summary>
public sealed class SampleSet : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "sample_set";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The account of the administrator who added it.</summary>
    public required Guid CreatedBy { get; init; }
}
