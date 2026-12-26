using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Locations;

/// <summary>
/// A printed code that leads to a location. It follows the rules of <see cref="AssetLabel"/>: no secret, no right, at
/// most one valid label, and a revoked one stays.
/// </summary>
public sealed class LocationLabel : ITenantOwned, IPrintedLabel
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>Null for the label of the facility itself.</summary>
    public Guid? LocationId { get; init; }

    public required string Code { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    LabelKind IPrintedLabel.Kind => LabelKind.Location;

    Guid IPrintedLabel.TargetId => LocationId ?? FacilityId;
}
