using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Integrations;

/// <summary>What an outside system sends.</summary>
public enum InboxKind
{
    /// <summary>A purchase order that was written there.</summary>
    Order,

    /// <summary>What a store can order from one supplier, with the numbers of the outside system.</summary>
    Catalog,

    /// <summary>What the outside system has in stock.</summary>
    Stock,

    /// <summary>A period in which a person is there or away.</summary>
    Availability,

    /// <summary>The proof of a skill of a person.</summary>
    Certificate,
}

public enum InboxState
{
    Applied,

    /// <summary>A newer version of the same record came first. The entry changes nothing.</summary>
    OutOfOrder,

    /// <summary>Waits in the queue of errors until somebody repeats or dismisses it.</summary>
    Failed,

    /// <summary>A person decided that the entry is not needed.</summary>
    Dismissed,
}

/// <summary>
/// One entry that came in. The outside key, the source system, the kind and the version make it unique in the organization,
/// so the same entry cannot have an effect twice (ADR-0076).
/// </summary>
public sealed class InboxEvent : ITenantOwned
{
    internal const string Subject = "inbox_event";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The connection that brought the entry.</summary>
    public required Guid ConnectorId { get; init; }

    public required string SourceSystem { get; init; }

    public required InboxKind Kind { get; init; }

    /// <summary>The key of the record in the outside system.</summary>
    public required string ExternalKey { get; init; }

    /// <summary>Counts up in the outside system with every change of the record.</summary>
    public required long ExternalVersion { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The entry as it came, in our own words.</summary>
    public required string Payload { get; init; }

    /// <summary>Tells whether a repeated entry says the same.</summary>
    public required byte[] ContentHash { get; init; }

    public required InboxState State { get; set; }

    /// <summary>How often the entry was tried.</summary>
    public int Attempts { get; set; }

    public string? LastError { get; set; }

    /// <summary>The fields that did not fit, each with its reason.</summary>
    public List<string> ErrorFields { get; set; } = [];

    public required DateTimeOffset ReceivedAt { get; init; }

    public DateTimeOffset? AppliedAt { get; set; }

    /// <summary>The order that the entry made or changed.</summary>
    public Guid? PurchaseOrderId { get; set; }

    /// <summary>The version of the order after the entry. Another one says that somebody changed the order since.</summary>
    public int? PurchaseOrderVersion { get; set; }

    public int Version { get; set; } = 1;
}
