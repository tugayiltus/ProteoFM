namespace ProteoFM.Modules.Identity;

/// <summary>Where a permission applies.</summary>
/// <param name="FacilityIds">The facilities, or null for the whole organization.</param>
public sealed record AccessScope(IReadOnlyList<Guid>? FacilityIds)
{
    public bool IsWholeOrganization => FacilityIds is null;

    public bool Includes(Guid facilityId) => FacilityIds is null || FacilityIds.Contains(facilityId);

    /// <summary>A grant without a facility belongs to the whole organization.</summary>
    public bool Covers(AccessGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        return grant.FacilityId is { } id ? Includes(id) : IsWholeOrganization;
    }
}
