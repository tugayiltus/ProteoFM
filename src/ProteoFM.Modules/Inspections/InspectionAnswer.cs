using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Inspections;

/// <summary>One change of the answer of one field. The highest version counts. No row is ever changed or deleted.</summary>
public sealed class InspectionAnswer : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid InspectionId { get; init; }

    /// <summary>A field of the version of the procedure that the inspection asks.</summary>
    public required Guid FieldId { get; init; }

    /// <summary>1, 2, 3 and so on for one field of one inspection.</summary>
    public required int Version { get; init; }

    /// <summary>The answer in the form of the procedures. Empty when the person took the answer back.</summary>
    public string? Content { get; init; }

    public required Guid AnsweredBy { get; init; }

    public required DateTimeOffset AnsweredAt { get; init; }
}
