using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

public sealed record NewSavedFilter(string Name, SavedWorkFilter Filter);

/// <param name="Version">The version that the person saw.</param>
public sealed record SavedFilterChange([property: JsonRequired] int Version, string Name, SavedWorkFilter Filter);

/// <param name="Version">Has to come back with the next change.</param>
public sealed record SavedFilterItem(Guid Id, string Name, SavedWorkFilter Filter, int Version);

/// <summary>Keeps the filters of the signed-in person.</summary>
public sealed class SavedFilterService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, TimeProvider clock)
{
    private const int MostFilters = 50;

    public Task<Page<SavedFilterItem>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var rows = Of(active).AsNoTracking();
            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<SavedFilterItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<SavedFilterItem> CreateAsync(
        ActiveSession active, NewSavedFilter request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name, request.Filter);
        return WriteAsync(active, key, collection, async token =>
        {
            if (await Of(active).CountAsync(token) >= MostFilters)
            {
                throw new RejectedException(RejectionKind.Conflict, "saved_filter.limit_reached");
            }

            var row = new SavedFilter
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                UserId = active.UserId,
                Name = request.Name.Trim(),
                Filter = request.Filter,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            return row;
        }, cancellationToken);
    }

    public Task<SavedFilterItem> UpdateAsync(
        ActiveSession active, Guid id, SavedFilterChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name, change.Filter);
        return WriteAsync(active, key, collection, async token =>
        {
            var row = await FindAsync(active, id, change.Version, token);
            row.Name = change.Name.Trim();
            row.Filter = change.Filter;
            row.Version++;
            return row;
        }, cancellationToken);
    }

    public Task DeleteAsync(ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            context.Remove(await FindAsync(active, id, version, token));
            await context.SaveOrRejectAsync("version.conflict", token);
            return true;
        }, cancellationToken);
    }

    private static SavedFilterItem Describe(SavedFilter row) => new(row.Id, row.Name, row.Filter, row.Version);

    private static void Validate(string? name, SavedWorkFilter? filter)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        if (filter is null)
        {
            errors["filter"] = ["required"];
        }
        else
        {
            errors.CheckOptionalText("filter.search", filter.Search, Lengths.Name);
            Enum?[] choices =
            [
                filter.Status, filter.Priority, filter.Group, filter.Measure, filter.Source, filter.Stage, filter.Column,
            ];
            if (choices.Any(value => value is not null && !Enum.IsDefined(value.GetType(), value))
                || (filter.Source is { } source && !WorkLabels.Offered.Contains(source)))
            {
                errors["filter"] = ["not_supported"];
            }
        }

        RejectedException.ThrowIfAny(errors);
        WorkPeriod.Read(filter!.Today, filter.From, filter.To);
    }

    private IQueryable<SavedFilter> Of(ActiveSession active) =>
        context.SavedFilters.Where(row => row.UserId == active.UserId);

    private Task<SavedFilterItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<SavedFilter>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var row = await change(token);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync("saved_filter.name_taken", token);
            return Describe(row);
        }, cancellationToken);

    private async Task<SavedFilter> FindAsync(
        ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await Of(active).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return row.Version == version ? row : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
