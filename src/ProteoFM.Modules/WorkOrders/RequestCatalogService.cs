using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>A category of the catalog, or one above it.</summary>
public sealed record CatalogCategory(Guid Id, Guid? ParentId, string Name, string? Description, string? Icon);

/// <param name="Id">The service.</param>
/// <param name="Number">Its newest version, which the portal asks for next.</param>
/// <param name="CategoryId">The category.</param>
/// <param name="Title">What a person can ask for.</param>
/// <param name="Description">When to choose this service. Can be empty.</param>
/// <param name="Icon">The name of a symbol.</param>
public sealed record CatalogService(Guid Id, int Number, Guid CategoryId, string Title, string Description, string? Icon);

/// <param name="Categories">
/// In their order: every category with a service that is open to the person, and the ones above it. Empty when the catalog is
/// not in use, and the simple form is the one to show then.
/// </param>
/// <param name="Services">The services that match the search.</param>
public sealed record RequestCatalog(IReadOnlyList<CatalogCategory> Categories, Page<CatalogService> Services);

/// <summary>The catalog as the portal shows it: only what is published and open to the person.</summary>
public sealed class RequestCatalogService(ProteoDbContext context, OrganizationAccess access, RequestForms forms)
{
    public Task<RequestCatalog> ReadAsync(
        ActiveSession active, Guid? facilityId, Guid? categoryId, string? search, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (scope, token) =>
        {
            var open = await forms.OpenToAsync(active.UserId, Narrow(scope, facilityId), token);
            var rows = open.Join(forms.NewestOf(open), row => row.Id, version => version.DefinitionId,
                (row, version) => new
                {
                    row.Id,
                    version.Number,
                    row.CategoryId,
                    version.Title,
                    version.Description,
                    row.Icon,
                    row.Position,
                });
            if (categoryId is not null)
            {
                rows = rows.Where(row => row.CategoryId == categoryId);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Title.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(row.Description.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderBy(row => row.Position).ThenBy(row => row.Title).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new CatalogService(
                    row.Id, row.Number, row.CategoryId, row.Title, row.Description, row.Icon))
                .ToListAsync(token);
            var used = await open.Select(row => row.CategoryId).Distinct().ToListAsync(token);
            return new RequestCatalog(
                await CategoriesAsync(used, token), new Page<CatalogService>(found, await rows.CountAsync(token)));
        }, cancellationToken);
    }

    /// <summary>
    /// The form of a service. An older version is not found here: it is only read together with a request that was sent with
    /// it.
    /// </summary>
    public Task<PublishedDefinition> ReadFormAsync(
        ActiveSession active, Guid id, int number, Guid? facilityId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (scope, token) =>
        {
            var open = (await forms.OpenToAsync(active.UserId, Narrow(scope, facilityId), token)).Where(row => row.Id == id);
            var version = await forms.NewestOf(open).SingleOrDefaultAsync(row => row.Number == number, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            return RequestDefinitionService.Describe(
                version, await open.Select(row => row.CategoryId).SingleAsync(token));
        }, cancellationToken);
    }

    private static IReadOnlyList<Guid>? Narrow(AccessScope scope, Guid? facilityId) => facilityId is not { } id
        ? scope.FacilityIds
        : scope.Includes(id) ? [id] : throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");

    private async Task<IReadOnlyList<CatalogCategory>> CategoriesAsync(
        List<Guid> used, CancellationToken cancellationToken)
    {
        if (used.Count == 0)
        {
            return [];
        }

        var all = await context.RequestCategories.OrderBy(row => row.Position).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new CatalogCategory(row.Id, row.ParentId, row.Name, row.Description, row.Icon))
            .ToListAsync(cancellationToken);
        var byId = all.ToDictionary(category => category.Id);
        var shown = new HashSet<Guid>();
        foreach (var id in used)
        {
            for (Guid? step = id; step is { } current && shown.Add(current); step = byId[current].ParentId)
            {
            }
        }

        return [.. all.Where(category => shown.Contains(category.Id))];
    }
}
