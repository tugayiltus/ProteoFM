using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assistance;

/// <summary>
/// The words of a recording for a request that is not sent yet. They stand here and nowhere near a suggestion, so nothing that
/// a machine thinks about them changes them.
/// </summary>
public sealed class Transcript : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The recording. Null after the scanner refused it and its quarantine ended. The words stay.</summary>
    public required Guid? FileId { get; set; }

    /// <summary>The language that the person speaks in the recording.</summary>
    public required string Language { get; init; }

    public required AssistanceState State { get; set; }

    /// <summary>What the server heard. It stays as it came.</summary>
    public string? MachineText { get; set; }

    /// <summary>What the person wants to say. It starts with what the server heard.</summary>
    public string? Text { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The one request that these words became.</summary>
    public Guid? WorkOrderId { get; set; }

    public int Version { get; set; } = 1;
}
