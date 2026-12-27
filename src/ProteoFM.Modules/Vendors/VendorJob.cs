using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Vendors;

public enum VendorJobStatus
{
    /// <summary>The vendor has not answered yet.</summary>
    Offered,
    Accepted,
    InProgress,

    /// <summary>The vendor says that it is done, and the organization has not looked at it yet.</summary>
    Submitted,
    Completed,
    Declined,
    Cancelled,
}

/// <summary>A work order that the organization has given to a vendor. The vendor sees this record and not the work.</summary>
public sealed class VendorJob : ITenantOwned
{
    public const string Subject = "vendor_job";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid ContractId { get; init; }

    public VendorJobStatus Status { get; set; } = VendorJobStatus.Offered;

    /// <summary>What the vendor has to do, written for the vendor.</summary>
    public required string Instructions { get; init; }

    /// <summary>What the organization notes about the external service. It never reaches the vendor (ADR-0063).</summary>
    public string? InternalNote { get; set; }

    public required DateTimeOffset DispatchedAt { get; init; }

    /// <summary>The first response that the contract asks for.</summary>
    public DateTimeOffset? ResponseDueAt { get; init; }

    /// <summary>When the contract asks for the job to be finished.</summary>
    public DateTimeOffset? ServiceDueAt { get; init; }

    public DateTimeOffset? RespondedAt { get; set; }

    public DateTimeOffset? PlannedArrivalAt { get; set; }

    /// <summary>When the vendor last said that it is done.</summary>
    public DateTimeOffset? SubmittedAt { get; set; }

    /// <summary>What is still missing, for the vendor, when the organization sent the job back.</summary>
    public string? ReturnReason { get; set; }

    /// <summary>When the job was completed, declined or cancelled.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>Why the vendor declined it or the organization cancelled it.</summary>
    public string? CloseReason { get; set; }

    public int Version { get; set; } = 1;
}

public enum VendorUpdateKind
{
    Accepted,
    Declined,
    ArrivalPlanned,
    Progress,
    Submitted,

    /// <summary>What the organization wrote down for a vendor that does not use the portal.</summary>
    ServiceNote,
}

public enum VendorSource
{
    /// <summary>A person of the vendor, through the vendor portal.</summary>
    Portal,

    /// <summary>A member of the organization.</summary>
    Organization,
}

/// <summary>One step or note of a job. Nobody changes it afterwards.</summary>
public sealed class VendorUpdate : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid JobId { get; init; }

    public required VendorUpdateKind Kind { get; init; }

    public required VendorSource Source { get; init; }

    public string? Text { get; init; }

    public DateTimeOffset? PlannedArrivalAt { get; init; }

    public required Guid RecordedBy { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }
}

/// <summary>A file of the work that the vendor sees: one that the organization shared, or the vendor's own evidence.</summary>
public sealed class VendorFile : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid JobId { get; init; }

    public required Guid FileId { get; init; }

    public required VendorSource Source { get; init; }

    public required DateTimeOffset AddedAt { get; init; }
}

/// <summary>How well the vendor did a finished job. Only the organization writes it, once.</summary>
public sealed class VendorRating : ITenantOwned
{
    public const int Worst = 1;
    public const int Best = 5;

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid JobId { get; init; }

    public required int Score { get; init; }

    public string? Comment { get; init; }

    public required Guid RatedBy { get; init; }

    public required DateTimeOffset RatedAt { get; init; }
}
