using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Inspections;

/// <summary>
/// A photo, a file or a signature that belongs to one field of an inspection. It is never deleted: what a person takes away
/// stays with a mark.
/// </summary>
public sealed class InspectionEvidence : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid InspectionId { get; init; }

    public required Guid FieldId { get; init; }

    /// <summary>Empty when the scan refused the file and its quarantine is over.</summary>
    public Guid? FileId { get; init; }

    /// <summary>The piece of the same field that this one is an edited copy of. The original stays as it was.</summary>
    public Guid? OriginalId { get; init; }

    public string? Note { get; set; }

    /// <summary>What was drawn on a marked copy. It is named once, because the picture never changes either.</summary>
    public List<PhotoMark> Marks { get; set; } = [];

    /// <summary>In which role the person signed, in their own words.</summary>
    public string? SignerRole { get; set; }

    public string? Declaration { get; set; }

    /// <summary>The state of the answers that the signature covers.</summary>
    public int? SignedAnswersVersion { get; set; }

    public DateTimeOffset? SignedAt { get; set; }

    public DateTimeOffset? RemovedAt { get; set; }

    public Guid? RemovedBy { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    /// <summary>A signature says nothing about answers that came after it.</summary>
    internal bool Covers(Inspection inspection) => SignedAnswersVersion == inspection.AnswersVersion;
}
