using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Locations;

internal static class PlaceLabels
{
    /// <summary>Finds the valid label of a place in what a camera read or a person typed.</summary>
    /// <param name="typed">The code, or the whole address of the label, which ends with the code.</param>
    /// <returns>Null when the code is unknown, revoked, or of another place.</returns>
    public static Task<Guid?> FindPlaceLabelAsync(
        this ProteoDbContext context, Guid facilityId, Guid? locationId, string typed, CancellationToken cancellationToken)
    {
        var code = LabelCode.Read(typed[(typed.TrimEnd('/', ' ').LastIndexOf('/') + 1)..].TrimEnd('/', ' '));
        return context.LocationLabels
            .Where(row => row.Code == code && row.RevokedAt == null && row.FacilityId == facilityId
                && row.LocationId == locationId)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken);
    }
}
