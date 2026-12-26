using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

/// <summary>The point from which the distance to a facility or to an asset is measured. It belongs to exactly one of them.</summary>
public sealed class PlaceCenter : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public Guid? FacilityId { get; init; }

    public Guid? AssetId { get; init; }

    public required double Latitude { get; set; }

    public required double Longitude { get; set; }

    public int Version { get; set; } = 1;
}
