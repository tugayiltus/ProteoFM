using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Inspections;

/// <summary>
/// One person said that they looked at the document and the video of a step. No row is ever changed or deleted. It says
/// nothing about what the person is able or allowed to do.
/// </summary>
public sealed class InspectionReview : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid InspectionId { get; init; }

    /// <summary>A field of the version of the procedure that the inspection asks.</summary>
    public required Guid FieldId { get; init; }

    public required Guid ReviewedBy { get; init; }

    /// <summary>The document as it was in that version. A file never changes, so this names what the person saw.</summary>
    public Guid? DocumentId { get; init; }

    public Guid? VideoId { get; init; }

    public required DateTimeOffset ReviewedAt { get; init; }
}
