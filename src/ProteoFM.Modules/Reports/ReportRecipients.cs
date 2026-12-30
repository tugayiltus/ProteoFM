using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Reports;

/// <summary>What a member may do at this moment.</summary>
internal sealed record ReportMember(Guid MembershipId, Guid UserId, string Name, List<AccessGrant> Grants)
{
    /// <summary>Whether the report opens for the member at one of the sites at least.</summary>
    public bool CanOpen(ReportDefinition report, IEnumerable<Guid> sites) => sites.Any(site => report.IsOpenAt(Grants, site));
}

internal static class ReportRecipients
{
    /// <summary>Reads active members with everything that they may do, in a few questions for all of them.</summary>
    public static async Task<List<ReportMember>> ReadReportMembersAsync(
        this ProteoDbContext context, IReadOnlyCollection<Guid> memberships, CancellationToken cancellationToken)
    {
        var people = await context.Memberships.Where(row => memberships.Contains(row.Id) && row.IsActive)
            .Join(
                context.MemberProfiles, row => row.UserId, profile => profile.UserId,
                (row, profile) => new { row.Id, row.UserId, profile.DisplayName })
            .ToListAsync(cancellationToken);
        var roles = (await context.RoleAssignments.Where(row => memberships.Contains(row.MembershipId))
            .Select(row => new { row.MembershipId, row.Role, row.FacilityId }).ToListAsync(cancellationToken))
            .ToLookup(row => row.MembershipId, row => (AccessGrant)new Grant(row.Role, row.FacilityId));
        var profiles = (await context.RoleProfileGrants.Where(row => memberships.Contains(row.MembershipId))
            .Join(
                context.RoleProfiles.Where(profile => profile.IsActive), row => row.ProfileId, profile => profile.Id,
                (row, profile) => new { row.MembershipId, row.FacilityId, profile.Permissions })
            .ToListAsync(cancellationToken))
            .ToLookup(
                row => row.MembershipId,
                row => (AccessGrant)new ProfileGrant(RoleProfile.Read(row.Permissions), row.FacilityId));
        return people.ConvertAll(
            person => new ReportMember(
                person.Id, person.UserId, person.DisplayName, [.. roles[person.Id], .. profiles[person.Id]]));
    }

    /// <summary>The sites that a report with this filter is about.</summary>
    public static async Task<List<Guid>> ReadReportSitesAsync(
        this ProteoDbContext context, ReportFilter filter, CancellationToken cancellationToken) =>
        await context.Facilities.Where(row => filter.FacilityId == null || row.Id == filter.FacilityId)
            .Select(row => row.Id).ToListAsync(cancellationToken);
}
