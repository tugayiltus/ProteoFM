using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.WorkOrders;

public sealed record PdfFile(string Name, byte[] Content);

/// <summary>Creates the PDF of a work order from its present state. Nothing is stored.</summary>
public sealed class WorkOrderPdfService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, LocationReader locations,
    PersonDirectory people, TimeProvider clock)
{
    /// <param name="active">The signed-in person, who also reads the file.</param>
    /// <param name="id">The work order.</param>
    /// <param name="language">The language that the person has open, or null for that of the session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    public async Task<PdfFile> CreateAsync(
        ActiveSession active, Guid id, string? language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var locale = active.LanguageFor(language);
        var sheet = await access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
            {
                var work = await reader.FindAsync(grants, active.UserId, id, token);
                return await ReadAsync(work, token);
            },
            cancellationToken);
        return Draw(sheet, locale);
    }

    internal PdfFile Draw(WorkOrderSheet sheet, string locale) =>
        new($"{sheet.Number}.pdf", WorkOrderPdf.Draw(sheet, locale, clock.GetUtcNow()));

    /// <summary>Reads single columns, because the worker may not read more of these records.</summary>
    internal async Task<WorkOrderSheet> ReadAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        var place = work.LocationId ?? work.FacilityId;
        var paths = await locations.PathAsync([place], cancellationToken);
        var names = await context.Facilities.Where(facility => facility.Id == work.FacilityId)
            .Select(facility => new
            {
                Organization = context.Tenants.Select(tenant => tenant.Name).Single(),
                facility.TimeZone,
                Type = context.WorkTypes.Where(type => type.Id == work.WorkTypeId)
                    .Select(type => new { type.Key, type.Name }).Single(),
                Category = context.RequestCategories.Where(category => category.Id == work.CategoryId)
                    .Select(category => category.Name).SingleOrDefault(),
                Asset = context.Assets.Where(asset => asset.Id == work.AssetId)
                    .Select(asset => asset.Code + " " + asset.Name).SingleOrDefault(),
                Queue = context.Teams.Where(team => team.Id == work.TeamId).Select(team => team.Name).SingleOrDefault()
                    ?? context.Departments.Where(department => department.Id == work.DepartmentId)
                        .Select(department => department.Name).SingleOrDefault(),
                ClosureCode = context.ClosureCodes.Where(code => code.Id == work.ClosureCodeId)
                    .Select(code => code.Name).SingleOrDefault(),
                EnteredBy = context.MemberProfiles.Where(profile => profile.UserId == work.CreatedBy)
                    .Select(profile => profile.DisplayName).SingleOrDefault(),
            })
            .SingleAsync(cancellationToken);
        var assignee = work.AssigneeId is { } assigneeId
            ? (await people.ReadAsync([assigneeId], cancellationToken)).SingleOrDefault()
            : null;
        return new WorkOrderSheet(
            names.Organization, work.Number, work.Title, work.Status, work.Priority, names.Type.Key, names.Type.Name,
            names.Category, [.. paths[place].Select(step => step.Name)], names.Asset, assignee?.Name ?? names.Queue,
            work.DueAt, work.EstimateMinutes, names.EnteredBy, work.CreatedAt, work.SubmittedAt, work.ClosedAt,
            names.ClosureCode, work.Description, work.Solution, work.CancelReason, names.TimeZone);
    }
}
