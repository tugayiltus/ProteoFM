using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assets;

public enum AssetTransferStatus
{
    Requested,
    Completed,
    Refused,
    Cancelled,
}

/// <summary>What happens to the serial number when another asset at the new site has the same.</summary>
public enum SerialChoice
{
    /// <summary>Both keep it.</summary>
    Keep,

    /// <summary>The moving asset gets the number that the person gives.</summary>
    Replace,

    /// <summary>The moving asset loses it.</summary>
    Clear,
}

/// <summary>
/// An asset on its way from one site to another. It moves in the moment in which the second site accepts, and two different
/// people accept (ADR-0068).
/// </summary>
public sealed class AssetTransfer : ITenantOwned
{
    public const string Subject = "asset_transfer";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required Guid FromFacilityId { get; init; }

    public required Guid ToFacilityId { get; init; }

    public AssetTransferStatus Status { get; set; } = AssetTransferStatus.Requested;

    public required string Reason { get; init; }

    public required Guid RequestedBy { get; init; }

    public required DateTimeOffset RequestedAt { get; init; }

    public Guid? FromAcceptedBy { get; set; }

    public DateTimeOffset? FromAcceptedAt { get; set; }

    public Guid? ToAcceptedBy { get; set; }

    public DateTimeOffset? ToAcceptedAt { get; set; }

    /// <summary>The place at the new site, chosen by whoever accepts there.</summary>
    public Guid? ToLocationId { get; set; }

    public SerialChoice? SerialChoice { get; set; }

    public string? NewSerialNumber { get; set; }

    public Guid? ClosedBy { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public string? CloseReason { get; set; }

    public int Version { get; set; } = 1;
}
