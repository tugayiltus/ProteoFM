using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Identity;

/// <summary>A member. A facility administrator sees only the grants of the own facilities.</summary>
/// <param name="Id">The membership, not the account.</param>
/// <param name="OwnRoles">The roles that the organization made itself (ADR-0065).</param>
public sealed record MemberItem(
    Guid Id, Guid UserId, string DisplayName, string? Email, bool IsActive, bool IsEmergencyAdmin, int Version,
    IReadOnlyList<Grant> Grants, IReadOnlyList<OwnRoleGrant>? OwnRoles = null);

/// <param name="FacilityId">Null for the whole organization.</param>
public sealed record OwnRoleGrant(string Name, Guid? FacilityId);

/// <summary>Which members a list shows.</summary>
/// <param name="Search">A part of the name or of the email address.</param>
/// <param name="Role">Only people with this role.</param>
/// <param name="FacilityId">Only people with a role in exactly this site.</param>
/// <param name="WorksIn">Also people whose role holds in the whole organization: all who may join a team of the site.</param>
public sealed record MemberFilter(string? Search, Role? Role, Guid? FacilityId, Guid? WorksIn, bool? Active);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Grants">Replaces all grants that the caller may manage. Grants elsewhere stay.</param>
public sealed record RoleChange(int Version, IReadOnlyList<Grant> Grants);

/// <summary>Shows members, changes their roles, and closes or opens their access.</summary>
public sealed class MemberService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    MemberAccessNotice notice, MembershipEnd end, TrialGate gate, TimeProvider clock)
{
    private const string VersionConflict = "version.conflict";
    private static readonly Grant OrganizationAdministrator = new(Role.OrgAdmin, null);

    public Task<Page<MemberItem>> ListAsync(
        ActiveSession active, MemberFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewMembers, async (scope, token) =>
        {
            var rows = Apply(filter, scope);
            var found = await rows.OrderByText(row => row.Profile.DisplayName, active.Language)
                .ThenBy(row => row.Member.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<MemberItem>(await DescribeAsync(found, scope, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<MemberItem> SetRolesAsync(
        ActiveSession active, Guid id, RoleChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var wanted = GrantRules.Validate(change.Grants);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.AssignRoles, token);
            if (!wanted.All(scope.Covers))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var member = await FindAsync(scope, id, change.Version, token);
            var all = await context.RoleAssignments.Where(row => row.MembershipId == id).ToListAsync(token);
            var present = all.Where(row => scope.Covers(ToGrant(row))).ToList();
            var before = present.Select(ToGrant).ToHashSet();
            if (before.Contains(OrganizationAdministrator) && !wanted.Contains(OrganizationAdministrator))
            {
                await context.RequireOtherAdministratorsAsync(member, token);
            }

            // After a trial people can still lose a role, but nobody gets one (ADR-0039).
            if (wanted.Except(before).Any() && !await gate.MayWriteAsync(token))
            {
                throw new RejectedException(RejectionKind.Forbidden, "trial.ended");
            }

            await access.RequireHeldAsync(active, wanted.Except(before).Concat(before.Except(wanted)), token);
            await context.RequireActiveFacilitiesAsync(wanted.Except(before), token);
            context.RemoveRange(present.Where(row => !wanted.Contains(ToGrant(row))));
            context.AddRange(wanted.Except(before).Select(grant => new RoleAssignment
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                MembershipId = id,
                FacilityId = grant.FacilityId,
                Role = grant.Role,
                CreatedAt = clock.GetUtcNow(),
            }));
            member.Version++;
            var profiles = await context.ReadProfileGrantsAsync(
                context.RoleProfileGrants.Where(row => row.MembershipId == id), token);
            await notice.AccessChangedAsync(
                member.UserId, [.. all.Except(present).Select(ToGrant), .. wanted, .. profiles], token);
            events.Audit("member.roles_changed", MembershipEnd.Subject, id, active.UserId, new { Before = before, After = wanted });
            return await SaveAsync(member, scope, key, collection, token);
        }, cancellationToken);
    }

    /// <summary>Closing the access also ends the sessions of the person in this organization.</summary>
    public Task<MemberItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageMembers, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageMembers, token);
            var member = await FindAsync(scope, id, version, token);
            if (member.IsActive && !isActive)
            {
                await end.EndAsync(member, "member.deactivated", active.UserId, token);
            }
            else if (!member.IsActive && isActive)
            {
                await RequireReachableAsync(member, token);
                member.IsActive = true;
                member.Version++;
                events.Audit("member.activated", MembershipEnd.Subject, id, active.UserId);
            }

            return await SaveAsync(member, scope, key, collection, token);
        }, cancellationToken);
    }

    private static Grant ToGrant(RoleAssignment row) => new(row.Role, row.FacilityId);

    private IQueryable<MemberRow> Apply(MemberFilter filter, AccessScope scope)
    {
        // People of a vendor stand with the vendor (ADR-0063).
        var rows = context.Memberships.AsNoTracking().Where(member => member.VendorId == null).Join(
            context.MemberProfiles, member => member.UserId, profile => profile.UserId,
            (member, profile) => new MemberRow { Member = member, Profile = profile });
        if (scope.FacilityIds is { } facilities)
        {
            rows = rows.Where(row => context.RoleAssignments.Any(grant =>
                grant.MembershipId == row.Member.Id && facilities.Contains(grant.FacilityId!.Value)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = SearchPattern.Containing(filter.Search);
            rows = rows.Where(row =>
                EF.Functions.ILike(row.Profile.DisplayName.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                || EF.Functions.ILike(row.Profile.Email!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
        }

        if (filter.Role is not null || filter.FacilityId is not null)
        {
            // The scope applies here too, or the filter would tell about grants elsewhere.
            var visible = Visible(scope);
            rows = rows.Where(row => visible.Any(grant =>
                grant.MembershipId == row.Member.Id
                && (filter.Role == null || grant.Role == filter.Role)
                && (filter.FacilityId == null || grant.FacilityId == filter.FacilityId)));
        }

        if (filter.WorksIn is { } site)
        {
            var visible = Visible(scope);
            rows = rows.Where(row => visible.Any(grant =>
                grant.MembershipId == row.Member.Id && (grant.FacilityId == null || grant.FacilityId == site)));
        }

        return rows.Where(row => filter.Active == null || row.Member.IsActive == filter.Active);
    }

    private IQueryable<RoleAssignment> Visible(AccessScope scope) => scope.FacilityIds is { } facilities
        ? context.RoleAssignments.AsNoTracking()
            .Where(row => row.FacilityId != null && facilities.Contains(row.FacilityId.Value))
        : context.RoleAssignments.AsNoTracking();

    private async Task<List<MemberItem>> DescribeAsync(
        List<MemberRow> rows, AccessScope scope, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Member.Id).ToArray();
        var grants = (await Visible(scope).Where(row => ids.Contains(row.MembershipId)).ToListAsync(cancellationToken))
            .ToLookup(row => row.MembershipId, ToGrant);
        var profiles = context.RoleProfileGrants.AsNoTracking().Where(row => ids.Contains(row.MembershipId));
        if (scope.FacilityIds is { } facilities)
        {
            profiles = profiles.Where(row => row.FacilityId != null && facilities.Contains(row.FacilityId.Value));
        }

        var ownRoles = (await profiles.Join(
                context.RoleProfiles.Where(row => row.IsActive), row => row.ProfileId, row => row.Id,
                (grant, profile) => new { grant.MembershipId, profile.Name, grant.FacilityId })
            .OrderBy(row => row.Name).ThenBy(row => row.FacilityId).ToListAsync(cancellationToken))
            .ToLookup(row => row.MembershipId, row => new OwnRoleGrant(row.Name, row.FacilityId));
        return [.. rows.Select(row => new MemberItem(
            row.Member.Id, row.Member.UserId, row.Profile.DisplayName, row.Profile.Email, row.Member.IsActive,
            row.Member.IsEmergencyAdmin, row.Member.Version,
            [.. grants[row.Member.Id].OrderBy(grant => grant.Role).ThenBy(grant => grant.FacilityId)], [.. ownRoles[row.Member.Id]]))];
    }

    private async Task<Membership> FindAsync(
        AccessScope scope, Guid id, int version, CancellationToken cancellationToken)
    {
        var member = await context.Memberships.SingleOrDefaultAsync(
            row => row.Id == id && row.VendorId == null, cancellationToken);
        if (member is null || !(scope.IsWholeOrganization
            || await Visible(scope).AnyAsync(row => row.MembershipId == id, cancellationToken)))
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }

        return member.Version == version
            ? member
            : throw new RejectedException(RejectionKind.Conflict, VersionConflict);
    }

    /// <summary>A closed account has nothing to sign in with, and a cleared member has no name any more.</summary>
    private async Task RequireReachableAsync(Membership member, CancellationToken cancellationToken)
    {
        if (await context.MemberProfiles.AnyAsync(
            row => row.UserId == member.UserId && (row.IsClosed || row.IsCleared), cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "member.cannot_reopen");
        }
    }

    private async Task<MemberItem> SaveAsync(
        Membership member, AccessScope scope, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        idempotency.Complete(key, $"{collection}/{member.Id}");
        await context.SaveOrRejectAsync(VersionConflict, cancellationToken);
        var profile = await context.MemberProfiles.AsNoTracking()
            .SingleAsync(row => row.UserId == member.UserId, cancellationToken);
        var row = new MemberRow { Member = member, Profile = profile };
        return (await DescribeAsync([row], scope, cancellationToken))[0];
    }

    private sealed class MemberRow
    {
        public required Membership Member { get; init; }

        public required MemberProfile Profile { get; init; }
    }
}
