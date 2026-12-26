using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders.Guests;

/// <summary>Knows which services of the catalog a person without an account can ask for.</summary>
public sealed class GuestServices(ProteoDbContext context, RequestForms forms)
{
    /// <summary>
    /// The services that are open to everybody in this facility. A service for the members of a department is not, because a
    /// guest is in none, and one in a sensitive category never is.
    /// </summary>
    internal async Task<IQueryable<RequestDefinition>> OpenInAsync(Guid facilityId, CancellationToken cancellationToken)
    {
        var open = await forms.OpenToAsync(Guid.Empty, [facilityId], cancellationToken);
        return open.Where(row => row.DepartmentIds.Count == 0
            && context.RequestCategories.Any(category => category.Id == row.CategoryId && !category.IsSensitive));
    }

    /// <summary>Those of the open services that the administrator chose for this link.</summary>
    internal async Task<IQueryable<RequestDefinition>> OfferedByAsync(GuestLink link, CancellationToken cancellationToken)
    {
        var chosen = link.DefinitionIds;
        return (await OpenInAsync(link.FacilityId, cancellationToken)).Where(row => chosen.Contains(row.Id));
    }
}
