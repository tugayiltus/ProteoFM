using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Vendors;

public enum VendorDocumentKind
{
    Insurance,
    Certificate,
    Licence,
    Other,
}

/// <summary>A paper of the vendor with an end of its own, which has nothing to do with the end of a contract.</summary>
public sealed class VendorDocument : ITenantOwned
{
    public const string Subject = "vendor_document";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required VendorDocumentKind Kind { get; init; }

    public required string Name { get; init; }

    /// <summary>The last day on which the paper counts. Null for one that has no end.</summary>
    public DateOnly? ValidUntil { get; set; }

    /// <summary>How many days before the end somebody is reminded.</summary>
    public required int NoticeDays { get; set; }

    public DateTimeOffset? NextNoticeAt { get; set; }

    /// <summary>Null until somebody adds the paper itself, and again when the scan refused it.</summary>
    public Guid? FileId { get; set; }

    /// <summary>When somebody took the paper away. It stays readable and reminds of nothing.</summary>
    public DateTimeOffset? WithdrawnAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>What was agreed with a vendor for a period: how fast it answers and finishes.</summary>
public sealed class VendorContract : ITenantOwned
{
    public const string Subject = "vendor_contract";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required string Name { get; set; }

    /// <summary>The number on the paper.</summary>
    public string? Number { get; set; }

    public required DateOnly StartsOn { get; set; }

    /// <summary>The last day of the contract.</summary>
    public required DateOnly EndsOn { get; set; }

    /// <summary>In how many minutes the vendor answers a job. Null when nothing was agreed.</summary>
    public int? ResponseMinutes { get; set; }

    /// <summary>In how many minutes the vendor finishes a job.</summary>
    public int? ServiceMinutes { get; set; }

    /// <summary>How many days before the end somebody is reminded to renew it.</summary>
    public required int NoticeDays { get; set; }

    public DateTimeOffset? NextNoticeAt { get; set; }

    /// <summary>When somebody ended the contract before its last day.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    public string? EndReason { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
