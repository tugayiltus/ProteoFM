using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Organizations;

/// <summary>A member as other records show it.</summary>
/// <param name="Id">The membership.</param>
/// <param name="Name">The name of the person.</param>
/// <param name="IsActive">False when the access to the organization is closed.</param>
public sealed record PersonItem(Guid Id, string Name, bool IsActive);

/// <summary>Finds the members that departments and teams refer to.</summary>
public sealed class PersonDirectory(ProteoDbContext context)
{
    /// <summary>Reads people by their membership, for a caller that looks them up by their id.</summary>
    internal Task<List<PersonItem>> ReadAsync(
        IReadOnlyCollection<Guid> membershipIds, CancellationToken cancellationToken) =>
        ReadSortedAsync(membershipIds, Languages.Default, cancellationToken);

    /// <summary>Reads people by their membership, sorted by name the way the language does it.</summary>
    internal Task<List<PersonItem>> ReadSortedAsync(
        IReadOnlyCollection<Guid> membershipIds, string language, CancellationToken cancellationToken) =>
        context.Memberships.AsNoTracking().Where(member => membershipIds.Contains(member.Id))
            .Join(
                context.MemberProfiles, member => member.UserId, profile => profile.UserId,
                (member, profile) => new { member.Id, profile.DisplayName, member.IsActive })
            .OrderByText(person => person.DisplayName, language).ThenBy(person => person.Id)
            .Select(person => new PersonItem(person.Id, person.DisplayName, person.IsActive))
            .ToListAsync(cancellationToken);

    /// <summary>Tells whether all of them are active members of the current organization.</summary>
    internal async Task<bool> AreActiveAsync(
        IReadOnlyCollection<Guid> membershipIds, CancellationToken cancellationToken) =>
        membershipIds.Count == 0 || membershipIds.Count == await context.Memberships
            .CountAsync(member => membershipIds.Contains(member.Id) && member.IsActive && member.VendorId == null, cancellationToken);

    /// <summary>Tells whether all of them are active and have a role in the site or in the whole organization.</summary>
    internal async Task<bool> WorkInAsync(
        IReadOnlyCollection<Guid> membershipIds, Guid facilityId, CancellationToken cancellationToken) =>
        membershipIds.Count == 0 || membershipIds.Count == await context.Memberships
            .CountAsync(
                member => membershipIds.Contains(member.Id) && member.IsActive && (context.RoleAssignments.Any(grant =>
                        grant.MembershipId == member.Id && (grant.FacilityId == null || grant.FacilityId == facilityId))
                    || context.RoleProfileGrants.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == facilityId)
                        && context.RoleProfiles.Any(profile => profile.Id == grant.ProfileId && profile.IsActive))),
                cancellationToken);
}
