using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// The rule for sensitive categories. It only takes away: whoever has the other rights also has to be in a team that the
/// category names for the facility of the work.
/// </summary>
internal static class SensitiveWork
{
    /// <summary>Leaves out the work of sensitive categories that this person does not handle.</summary>
    public static IQueryable<WorkOrder> WithoutForeignSensitive(
        this IQueryable<WorkOrder> rows, ProteoDbContext context, Guid userId) => rows.Where(row =>
        !context.RequestCategories.Any(category => category.Id == row.CategoryId && category.IsSensitive)
        || context.RequestCategoryTeams.Any(link =>
            link.CategoryId == row.CategoryId && link.FacilityId == row.FacilityId
            && context.TeamMembers.Any(member => member.TeamId == link.TeamId
                && context.Memberships.Any(person => person.Id == member.MembershipId && person.UserId == userId))));

    /// <summary>The members who may handle work of this category in this facility, whatever roles they have.</summary>
    public static IQueryable<Membership> WhoMayHandle(
        this IQueryable<Membership> members, ProteoDbContext context, Guid? categoryId, Guid facilityId) =>
        members.Where(person =>
            !context.RequestCategories.Any(category => category.Id == categoryId && category.IsSensitive)
            || context.RequestCategoryTeams.Any(link =>
                link.CategoryId == categoryId && link.FacilityId == facilityId
                && context.TeamMembers.Any(member => member.TeamId == link.TeamId && member.MembershipId == person.Id)));

    public static Task<bool> IsSensitiveAsync(
        this ProteoDbContext context, Guid? categoryId, CancellationToken cancellationToken) =>
        context.RequestCategories.AnyAsync(row => row.Id == categoryId && row.IsSensitive, cancellationToken);

    /// <summary>
    /// The category that work made from this work needs. Its text says something about this work, so it stays with the
    /// same teams. Null when the category is not sensitive.
    /// </summary>
    public static async Task<Guid?> SensitiveCategoryOfAsync(
        this ProteoDbContext context, WorkOrder work, CancellationToken cancellationToken) =>
        await context.IsSensitiveAsync(work.CategoryId, cancellationToken) ? work.CategoryId : null;

    /// <summary>The teams that take requests of a sensitive category. A team out of use takes none.</summary>
    public static IQueryable<RequestCategoryTeam> HandlingTeams(this ProteoDbContext context) =>
        context.RequestCategoryTeams.Where(link => context.Teams.Any(team => team.Id == link.TeamId && team.IsActive));
}
