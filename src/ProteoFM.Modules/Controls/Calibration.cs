using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Controls;

/// <summary>One comparison of what a device shows with what it should show. It never changes.</summary>
public sealed class Calibration : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "calibration";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The device.</summary>
    public required Guid AssetId { get; init; }

    /// <summary>What was measured, for example the pressure at the outlet.</summary>
    public required string Name { get; init; }

    /// <summary>What the device should show.</summary>
    public required decimal ReferenceValue { get; init; }

    /// <summary>How far it may be away from that, in both directions.</summary>
    public required decimal Tolerance { get; init; }

    public required decimal MeasuredValue { get; init; }

    /// <summary>The unit of all three values.</summary>
    public required string Unit { get; init; }

    /// <summary>The server decides it, and the database checks it.</summary>
    public required bool IsWithinTolerance { get; init; }

    public required DateTimeOffset MeasuredAt { get; init; }

    public string? Note { get; init; }

    /// <summary>The finding that a value outside the tolerance opened. Empty for a value inside.</summary>
    public Guid? FindingId { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
