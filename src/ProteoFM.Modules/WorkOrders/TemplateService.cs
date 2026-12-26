using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Name">Unique in the organization.</param>
/// <param name="Title">The subject that new work starts with.</param>
/// <param name="EstimateMinutes">How long the work takes, 1 to 10,080 minutes.</param>
public sealed record NewWorkOrderTemplate(
    string Name, string Title, string Description, [property: JsonRequired] Guid WorkTypeId,
    [property: JsonRequired] WorkPriority Priority, int? EstimateMinutes);

/// <param name="Version">The version the change is based on.</param>
public sealed record WorkOrderTemplateChange(
    [property: JsonRequired] int Version, string Name, string Title, string Description,
    [property: JsonRequired] Guid WorkTypeId, [property: JsonRequired] WorkPriority Priority, int? EstimateMinutes);

/// <param name="WorkType">It can be inactive by now. New work needs another one then.</param>
/// <param name="IsActive">An inactive template is not offered for new work.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record WorkOrderTemplateItem(
    Guid Id, string Name, string Title, string Description, WorkTypeItem WorkType, WorkPriority Priority,
    int? EstimateMinutes, bool IsActive, int Version);

/// <summary>Keeps the templates that fill the form of new work.</summary>
public sealed class TemplateService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "work_order_template";

    public Task<Page<WorkOrderTemplateItem>> ListAsync(
        ActiveSession active, string? search, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            var rows = context.WorkOrderTemplates.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await Describe(rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size)).ToListAsync(token);
            return new Page<WorkOrderTemplateItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WorkOrderTemplateItem> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, (_, token) => ReadAsync(id, token), cancellationToken);

    public Task<WorkOrderTemplateItem> CreateAsync(
        ActiveSession active, NewWorkOrderTemplate template, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(template);
        Check(template.Name, template.Title, template.Description, template.EstimateMinutes);
        return WriteAsync(active, key, collection, async token =>
        {
            await RequireTypeAsync(template.WorkTypeId, token);
            var row = new WorkOrderTemplate
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = template.Name.Trim(),
                Title = template.Title.Trim(),
                Description = template.Description.Trim(),
                WorkTypeId = template.WorkTypeId,
                Priority = template.Priority,
                EstimateMinutes = template.EstimateMinutes,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("work_order_template.created", Subject, row.Id, active.UserId);
            return row;
        }, cancellationToken);
    }

    public Task<WorkOrderTemplateItem> UpdateAsync(
        ActiveSession active, Guid id, WorkOrderTemplateChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Check(change.Name, change.Title, change.Description, change.EstimateMinutes);
        return WriteAsync(active, key, collection, async token =>
        {
            var row = await FindAsync(id, change.Version, token);
            if (row.WorkTypeId != change.WorkTypeId)
            {
                await RequireTypeAsync(change.WorkTypeId, token);
            }

            row.Name = change.Name.Trim();
            row.Title = change.Title.Trim();
            row.Description = change.Description.Trim();
            row.WorkTypeId = change.WorkTypeId;
            row.Priority = change.Priority;
            row.EstimateMinutes = change.EstimateMinutes;
            row.Version++;
            events.Audit("work_order_template.updated", Subject, id, active.UserId);
            return row;
        }, cancellationToken);
    }

    public Task<WorkOrderTemplateItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var row = await FindAsync(id, version, token);
            if (row.IsActive != isActive)
            {
                row.IsActive = isActive;
                row.Version++;
                events.Audit(
                    isActive ? "work_order_template.activated" : "work_order_template.deactivated", Subject, id,
                    active.UserId);
            }

            return row;
        }, cancellationToken);
    }

    private static void Check(string? name, string? title, string? description, int? estimate)
    {
        var errors = WorkOrderService.ErrorsOf(title, description, estimate);
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
    }

    private IQueryable<WorkOrderTemplateItem> Describe(IQueryable<WorkOrderTemplate> rows) => rows.Select(row =>
        new WorkOrderTemplateItem(
            row.Id, row.Name, row.Title, row.Description,
            context.WorkTypes.Where(type => type.Id == row.WorkTypeId)
                .Select(type => new WorkTypeItem(type.Id, type.Key, type.Name, type.IsActive, type.Version)).Single(),
            row.Priority, row.EstimateMinutes, row.IsActive, row.Version));

    private async Task<WorkOrderTemplateItem> ReadAsync(Guid id, CancellationToken cancellationToken) =>
        await Describe(context.WorkOrderTemplates.AsNoTracking().Where(row => row.Id == id))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    private Task<WorkOrderTemplateItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<WorkOrderTemplate>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var row = await change(token);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync("work_order_template.name_taken", token);
            return await ReadAsync(row.Id, token);
        }, cancellationToken);

    private async Task RequireTypeAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await context.WorkTypes.AnyAsync(row => row.Id == id && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("workTypeId");
        }
    }

    private async Task<WorkOrderTemplate> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await context.WorkOrderTemplates.SingleOrDefaultAsync(one => one.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return row.Version == version ? row : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
