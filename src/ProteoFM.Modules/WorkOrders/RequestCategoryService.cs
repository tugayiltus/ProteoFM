using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Name">Unique in the organization.</param>
/// <param name="Priority">What a new request of this category starts with.</param>
/// <param name="RequiresPhoto">Work of this category is delivered with a photo.</param>
/// <param name="RequiresClosureCode">Work of this category is delivered with a closure code.</param>
/// <param name="LeastMinutes">The time that has to be recorded before the work is delivered.</param>
public sealed record NewRequestCategory(
    string Name, [property: JsonRequired] WorkPriority Priority, bool RequiresPhoto = false,
    bool RequiresClosureCode = false, int? LeastMinutes = null);

/// <param name="RequiresPhoto">Work of this category is delivered with a photo.</param>
/// <param name="RequiresClosureCode">Work of this category is delivered with a closure code.</param>
/// <param name="LeastMinutes">The time that has to be recorded before the work is delivered.</param>
public sealed record RequestCategoryChange(
    int Version, string Name, [property: JsonRequired] WorkPriority Priority,
    [property: JsonRequired] bool RequiresPhoto, [property: JsonRequired] bool RequiresClosureCode,
    [property: JsonRequired] int? LeastMinutes);

/// <param name="Id">The category.</param>
/// <param name="Name">Unique in the organization.</param>
/// <param name="Priority">What a new request of this category starts with.</param>
/// <param name="RequiresPhoto">Work of this category is delivered with a photo.</param>
/// <param name="RequiresClosureCode">Work of this category is delivered with a closure code.</param>
/// <param name="LeastMinutes">The time that has to be recorded before the work is delivered.</param>
/// <param name="IsActive">An inactive category takes no new requests.</param>
/// <param name="ParentId">The category above this one. Empty for one at the top.</param>
/// <param name="Position">The order among the categories with the same parent.</param>
/// <param name="Description">What belongs to the category.</param>
/// <param name="Icon">The name of a symbol.</param>
/// <param name="IsSensitive">Only the teams of the category and the person who asked read the content.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record RequestCategoryItem(
    Guid Id, string Name, WorkPriority Priority, bool RequiresPhoto, bool RequiresClosureCode, int? LeastMinutes,
    bool IsActive, Guid? ParentId, int Position, string? Description, string? Icon, bool IsSensitive, int Version);

/// <summary>Keeps the categories that people choose from when they ask for something.</summary>
public sealed class RequestCategoryService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "request_category";
    private const int MostMinutes = 7 * 24 * 60;

    public Task<Page<RequestCategoryItem>> ListAsync(
        ActiveSession active, string? search, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (_, token) =>
        {
            var rows = context.RequestCategories.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<RequestCategoryItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<RequestCategoryItem> CreateAsync(
        ActiveSession active, NewRequestCategory request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name, request.LeastMinutes);
        return WriteAsync(active, key, collection, _ =>
        {
            var category = new RequestCategory
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                Priority = request.Priority,
                RequiresPhoto = request.RequiresPhoto,
                RequiresClosureCode = request.RequiresClosureCode,
                LeastMinutes = request.LeastMinutes,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(category);
            events.Audit("request_category.created", Subject, category.Id, active.UserId);
            return Task.FromResult(category);
        }, cancellationToken);
    }

    public Task<RequestCategoryItem> UpdateAsync(
        ActiveSession active, Guid id, RequestCategoryChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name, change.LeastMinutes);
        return WriteAsync(active, key, collection, async token =>
        {
            var category = await FindAsync(id, change.Version, token);
            category.Name = change.Name.Trim();
            category.Priority = change.Priority;
            category.RequiresPhoto = change.RequiresPhoto;
            category.RequiresClosureCode = change.RequiresClosureCode;
            category.LeastMinutes = change.LeastMinutes;
            category.Version++;
            events.Audit("request_category.updated", Subject, id, active.UserId);
            return category;
        }, cancellationToken);
    }

    public Task<RequestCategoryItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var category = await FindAsync(id, version, token);
            if (category.IsActive != isActive)
            {
                category.IsActive = isActive;
                category.Version++;
                events.Audit(isActive ? "request_category.activated" : "request_category.deactivated", Subject, id, active.UserId);
            }

            return category;
        }, cancellationToken);
    }

    private static RequestCategoryItem Describe(RequestCategory row) => new(
        row.Id, row.Name, row.Priority, row.RequiresPhoto, row.RequiresClosureCode, row.LeastMinutes, row.IsActive,
        row.ParentId, row.Position, row.Description, row.Icon, row.IsSensitive, row.Version);

    private static void Validate(string? name, int? leastMinutes)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        if (leastMinutes is < 1 or > MostMinutes)
        {
            errors["leastMinutes"] = ["work_order.estimate_range"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private Task<RequestCategoryItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<RequestCategory>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var category = await change(token);
            idempotency.Complete(key, $"{collection}/{category.Id}");
            await context.SaveOrRejectAsync("request_category.name_taken", token);
            return Describe(category);
        }, cancellationToken);

    private async Task<RequestCategory> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var category = await context.RequestCategories.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return category.Version == version
            ? category
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
