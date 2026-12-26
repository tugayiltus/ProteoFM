using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Compliance;

/// <summary>What a record is about.</summary>
public enum ComplianceSource
{
    /// <summary>Maintenance work that somebody approved.</summary>
    WorkOrder,

    /// <summary>An inspection that was handed in.</summary>
    Inspection,
}

/// <summary>
/// The record of one approved version of work or of an inspection. What it says is written down with the approval and never
/// changes. The worker makes the file from it later.
/// </summary>
public sealed class ComplianceDocument : ITenantOwned
{
    public const string Subject = "compliance_document";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Set for an inspection, and empty for work.</summary>
    public Guid? InspectionId { get; init; }

    /// <summary>Set for work, and empty for an inspection.</summary>
    public Guid? WorkOrderId { get; init; }

    /// <summary>Counts the approvals of one record from 1.</summary>
    public required int Number { get; init; }

    /// <summary>The record of the approval before, which stays as it is.</summary>
    public Guid? PreviousId { get; init; }

    /// <summary>What the file says, as JSON. <see cref="ComplianceSnapshot"/> reads it.</summary>
    public required string Snapshot { get; init; }

    /// <summary>The forms that the snapshot names. Who may not see one of them does not open the file.</summary>
    public required List<Guid> FormIds { get; init; }

    /// <summary>The findings that the snapshot names. The same holds for them.</summary>
    public required List<Guid> FindingIds { get; init; }

    /// <summary>Who approved the work or handed in the inspection.</summary>
    public required Guid ApprovedBy { get; init; }

    public required DateTimeOffset ApprovedAt { get; init; }

    /// <summary>When the file was last asked for.</summary>
    public required DateTimeOffset RequestedAt { get; set; }

    /// <summary>The bytes of the file. Empty until it is in the store.</summary>
    public long? Size { get; set; }

    public DateTimeOffset? StoredAt { get; set; }

    public ComplianceSource Source => WorkOrderId is null ? ComplianceSource.Inspection : ComplianceSource.WorkOrder;

    public Guid SourceId => WorkOrderId ?? InspectionId!.Value;

    /// <summary>
    /// Where the file is. It is no key of a file that a person sent, so the clean-up of the store leaves it alone.
    /// </summary>
    internal string StorageKey => $"{TenantId}/compliance/{Id}";
}
