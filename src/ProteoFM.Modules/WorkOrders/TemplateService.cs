using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Name">Unique in the organization.</param>
/// <param name="Title">The subject that new work starts with.</param>
/// <param name="EstimateMinutes">How long the work takes, 1 to 10,080 minutes.</param>
/// <param name="DepartmentId">An active department whose queue gets the work.</param>
/// <param name="ProcedureId">An active procedure with a published version. New work gets the newest one.</param>
/// <param name="FollowUps">What opens after a failed field of the procedure. No template can open itself over others.</param>
/// <param name="Materials">The parts, the document, the vendor and the expected cost that new work gets.</param>
public sealed record NewWorkOrderTemplate(
    string Name, string Title, string Description, [property: JsonRequired] Guid WorkTypeId,
    [property: JsonRequired] WorkPriority Priority, int? EstimateMinutes, Guid? DepartmentId = null,
    Guid? ProcedureId = null, IReadOnlyList<FollowUpChoice>? FollowUps = null, TemplateMaterials? Materials = null);

/// <param name="FieldId">A field of the procedure that somebody answers. Each one can stand here once.</param>
/// <param name="TemplateId">The template that opens when the field fails.</param>
public readonly record struct FollowUpChoice(
    [property: JsonRequired] Guid FieldId, [property: JsonRequired] Guid TemplateId);

/// <summary>Replaces the template. What is left out is taken away.</summary>
/// <param name="Version">The version the change is based on.</param>
/// <param name="Materials">Without it the materials stay. Inside it, what is left out is taken away.</param>
public sealed record WorkOrderTemplateChange(
    [property: JsonRequired] int Version, string Name, string Title, string Description,
    [property: JsonRequired] Guid WorkTypeId, [property: JsonRequired] WorkPriority Priority, int? EstimateMinutes,
    Guid? DepartmentId = null, Guid? ProcedureId = null, IReadOnlyList<FollowUpChoice>? FollowUps = null,
    TemplateMaterials? Materials = null);

/// <param name="PublishedNumber">The version that new work gets.</param>
/// <param name="IsActive">New work cannot get an archived procedure.</param>
public sealed record TemplateProcedure(Guid Id, string Code, string Title, int PublishedNumber, bool IsActive);

/// <param name="FieldId">The field of the procedure. A newer version can have left it out.</param>
/// <param name="IsActive">Whether the template that opens is active.</param>
public sealed record FollowUpItem(Guid FieldId, Guid TemplateId, string TemplateName, bool IsActive);

/// <param name="WorkType">It can be inactive by now. New work needs another one then.</param>
/// <param name="Department">It can be inactive by now. New work needs another one then.</param>
/// <param name="Procedure">Empty for a simple template.</param>
/// <param name="FollowUps">What opens after a failed field, by the name of the template.</param>
/// <param name="IsActive">An inactive template is not offered for new work.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record WorkOrderTemplateItem(
    Guid Id, string Name, string Title, string Description, WorkTypeItem WorkType, WorkPriority Priority,
    int? EstimateMinutes, NamedReference? Department, TemplateProcedure? Procedure,
    IReadOnlyList<FollowUpItem> FollowUps, TemplateMaterialItem Materials, bool IsActive, int Version);

/// <summary>Keeps the templates that fill the form of new work.</summary>
public sealed class TemplateService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TemplateRules rules, TemplateMaterialRules materials, TimeProvider clock)
{
    private const string Subject = "work_order_template";

    public Task<Page<WorkOrderTemplateItem>> ListAsync(
        ActiveSession active, string? search, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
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
                .Skip(page.Offset).Take(page.Size), await context.ReadGrantsAsync(active.UserId, token)).ToListAsync(token);
            return new Page<WorkOrderTemplateItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WorkOrderTemplateItem> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, (_, token) => ReadAsync(active, id, token), cancellationToken);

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
            await rules.RequireTargetsAsync(null, template.DepartmentId, template.ProcedureId, token);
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
                DepartmentId = template.DepartmentId,
                ProcedureId = template.ProcedureId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            await rules.SetFollowUpsAsync(row, keepsProcedure: false, template.FollowUps ?? [], token);
            await materials.SetAsync(
                row, await context.ReadGrantsAsync(active.UserId, token), template.Materials, token);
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

            await rules.RequireTargetsAsync(row, change.DepartmentId, change.ProcedureId, token);
            var keepsProcedure = row.ProcedureId == change.ProcedureId;
            row.Name = change.Name.Trim();
            row.Title = change.Title.Trim();
            row.Description = change.Description.Trim();
            row.WorkTypeId = change.WorkTypeId;
            row.Priority = change.Priority;
            row.EstimateMinutes = change.EstimateMinutes;
            row.DepartmentId = change.DepartmentId;
            row.ProcedureId = change.ProcedureId;
            await rules.SetFollowUpsAsync(row, keepsProcedure, change.FollowUps ?? [], token);
            await materials.SetAsync(row, await context.ReadGrantsAsync(active.UserId, token), change.Materials, token);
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

    private IQueryable<WorkOrderTemplateItem> Describe(
        IQueryable<WorkOrderTemplate> rows, IReadOnlyCollection<AccessGrant> grants)
    {
        var seesParts = AccessRules.ScopeOf(grants, Permission.ViewStock) is not null;
        var seesCosts = AccessRules.ScopeOf(grants, Permission.ViewStockCosts) is not null;
        var vendors = TemplateMaterialRules.VendorsFor(context, grants);
        return rows.Select(row => new WorkOrderTemplateItem(
            row.Id, row.Name, row.Title, row.Description,
            context.WorkTypes.Where(type => type.Id == row.WorkTypeId)
                .Select(type => new WorkTypeItem(type.Id, type.Key, type.Name, type.IsActive, type.Version)).Single(),
            row.Priority, row.EstimateMinutes,
            context.Departments.Where(department => department.Id == row.DepartmentId)
                .Select(department => new NamedReference(department.Id, department.Name)).SingleOrDefault(),
            context.Procedures.Where(procedure => procedure.Id == row.ProcedureId)
                .Select(procedure => new TemplateProcedure(
                    procedure.Id, procedure.Code, procedure.Title,
                    context.PublishedProcedures.Where(version => version.ProcedureId == procedure.Id)
                        .Max(version => version.Number),
                    procedure.IsActive)).SingleOrDefault(),
            context.TemplateFollowUps.Where(link => link.TemplateId == row.Id)
                .Join(
                    context.WorkOrderTemplates, link => link.OpensTemplateId, opened => opened.Id,
                    (link, opened) => new { link.FieldId, opened.Id, opened.Name, opened.IsActive })
                .OrderBy(link => link.Name).ThenBy(link => link.FieldId)
                .Select(link => new FollowUpItem(link.FieldId, link.Id, link.Name, link.IsActive)).ToList(),
            new TemplateMaterialItem(
                context.TemplateParts.Where(line => seesParts && line.TemplateId == row.Id)
                    .Join(context.Parts, line => line.PartId, part => part.Id, (line, part) => new { line, part })
                    .OrderBy(pair => pair.part.Sku)
                    .Select(pair => new TemplatePartItem(
                        pair.part.Id, pair.part.Sku, pair.part.Name, pair.part.Unit, pair.line.Quantity,
                        pair.line.SpareQuantity, pair.line.NeedsSerial, pair.part.IsActive)).ToList(),
                seesCosts ? row.ExpectedCost : null, seesCosts ? row.Currency : null,
                context.Files.Where(file => file.Id == row.DocumentId)
                    .Select(file => new NamedReference(file.Id, file.Name)).SingleOrDefault(),
                vendors.Where(vendor => vendor.Id == row.VendorId)
                    .Select(vendor => new NamedReference(vendor.Id, vendor.Name)).SingleOrDefault(),
                row.RequiresParts),
            row.IsActive, row.Version));
    }

    private async Task<WorkOrderTemplateItem> ReadAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        await Describe(
            context.WorkOrderTemplates.AsNoTracking().Where(row => row.Id == id),
            await context.ReadGrantsAsync(active.UserId, cancellationToken))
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
            return await ReadAsync(active, row.Id, token);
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
