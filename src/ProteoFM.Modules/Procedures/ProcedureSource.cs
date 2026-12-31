using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// Where a step of a procedure comes from: the edition of a manual, the page and the quote (ADR-0086). It belongs to the field
/// with this id in the draft and in every version. The source of a field that is gone stays and counts for nothing.
/// </summary>
public sealed class ProcedureSource : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ProcedureId { get; init; }

    /// <summary>The field in the definition. It keeps its id whatever happens to its text.</summary>
    public required Guid FieldId { get; init; }

    public required Guid ManualId { get; init; }

    public required int Page { get; init; }

    public required string Quote { get; init; }

    /// <summary>Whether this installation compared the quote with the text of the file.</summary>
    public required bool IsQuoteChecked { get; init; }

    /// <summary>
    /// When a person confirmed that the step is still right although the manual ended. It is empty again when the manual is
    /// replaced or withdrawn after that.
    /// </summary>
    public DateTimeOffset? ReviewedAt { get; init; }

    public Guid? ReviewedBy { get; init; }
}
