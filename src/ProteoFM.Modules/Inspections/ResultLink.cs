using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Inspections;

/// <summary>
/// Opens the result of one inspection to one named person without an account, until its end or until somebody withdraws it.
/// The name says for whom it was made. The link cannot prove who uses it.
/// </summary>
public sealed class ResultLink : ITenantOwned
{
    /// <summary>What the audit trail calls it.</summary>
    public const string Subject = "result_link";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid InspectionId { get; init; }

    public required string RecipientName { get; init; }

    public required string RecipientEmail { get; init; }

    /// <summary>The code itself is shown once, when the link is created.</summary>
    public required byte[] CodeHash { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    public int Version { get; set; } = 1;
}

public enum ResultOpeningKind
{
    /// <summary>The page was read.</summary>
    View,

    /// <summary>The PDF was asked for.</summary>
    Print,
}

/// <summary>One use of a link. It is written in the transaction that reads the result, and never changes.</summary>
public sealed class ResultLinkOpening : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid LinkId { get; init; }

    public required ResultOpeningKind Kind { get; init; }

    public required DateTimeOffset OpenedAt { get; init; }
}
