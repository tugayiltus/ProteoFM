using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>A member. A facility administrator sees only the grants of the own facilities.</summary>
/// <param name="Id">The membership, not the account.</param>
public sealed record MemberItem(
    Guid Id, Guid UserId, string DisplayName, string? Email, bool IsActive, bool IsEmergencyAdmin, int Version,
    IReadOnlyList<Grant> Grants);

public sealed record MemberFilter(string? Search, Role? Role, Guid? FacilityId, bool? Active);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Grants">Replaces all grants that the caller may manage. Grants elsewhere stay.</param>
public sealed record RoleChange(int Version, IReadOnlyList<Grant> Grants);

/// <summary>Shows members, changes their roles, and closes or opens their access.</summary>
public sealed class MemberService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "member";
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
            var found = await rows.OrderBy(row => row.Profile.DisplayName).ThenBy(row => row.Member.Id)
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
        var wanted = Validate(change);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await LockScopeAsync(active, Permission.AssignRoles, token);
            if (!wanted.All(grant => IsWithin(scope, grant.FacilityId)))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var member = await FindAsync(scope, id, change.Version, token);
            var present = (await context.RoleAssignments.Where(row => row.MembershipId == id).ToListAsync(token))
                .Where(row => IsWithin(scope, row.FacilityId)).ToList();
            var before = present.Select(ToGrant).ToHashSet();
            if (before.Contains(OrganizationAdministrator) && !wanted.Contains(OrganizationAdministrator))
            {
                await RequireOtherAdministratorsAsync(member, token);
            }

            await RequireActiveFacilitiesAsync(wanted.Except(before), token);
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
            events.Audit("member.roles_changed", Subject, id, active.UserId, new { Before = before, After = wanted });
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
            var scope = await LockScopeAsync(active, Permission.ManageMembers, token);
            var member = await FindAsync(scope, id, version, token);
            if (member.IsActive != isActive)
            {
                if (!isActive)
                {
                    await RequireOtherAdministratorsAsync(member, token);
                    await context.Sessions.Where(row => row.UserId == member.UserId).ExecuteDeleteAsync(token);
                }

                member.IsActive = isActive;
                member.Version++;
                events.Audit(isActive ? "member.activated" : "member.deactivated", Subject, id, active.UserId);
            }

            return await SaveAsync(member, scope, key, collection, token);
        }, cancellationToken);
    }

    private static Grant ToGrant(RoleAssignment row) => new(row.Role, row.FacilityId);

    /// <summary>A grant without a facility belongs to the whole organization.</summary>
    private static bool IsWithin(AccessScope scope, Guid? facilityId) =>
        facilityId is { } id ? scope.Includes(id) : scope.IsWholeOrganization;

    private static HashSet<Grant> Validate(RoleChange change)
    {
        if (change.Grants is null || change.Grants.Any(grant => grant is null || !Enum.IsDefined(grant.Role)))
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["grants"] = ["not_supported"] });
        }

        var wanted = change.Grants!.ToHashSet();
        return wanted.All(grant => grant.Role == Role.OrgAdmin == grant.FacilityId is null)
            ? wanted
            : throw new RejectedException(RejectionKind.Invalid, "member.grant_scope");
    }

    private IQueryable<MemberRow> Apply(MemberFilter filter, AccessScope scope)
    {
        var rows = context.Memberships.AsNoTracking().Join(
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
                EF.Functions.ILike(row.Profile.DisplayName, pattern, SearchPattern.Escape)
                || EF.Functions.ILike(row.Profile.Email!, pattern, SearchPattern.Escape));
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
        return [.. rows.Select(row => new MemberItem(
            row.Member.Id, row.Member.UserId, row.Profile.DisplayName, row.Profile.Email, row.Member.IsActive,
            row.Member.IsEmergencyAdmin, row.Member.Version,
            [.. grants[row.Member.Id].OrderBy(grant => grant.Role).ThenBy(grant => grant.FacilityId)]))];
    }

    /// <summary>
    /// Changes of members in one organization wait for each other. Otherwise two administrators could remove each
    /// other at the same time. The rights are read after the wait, because the change before may have ended them.
    /// </summary>
    private async Task<AccessScope> LockScopeAsync(
        ActiveSession active, Permission permission, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM platform.tenants WHERE id = {active.TenantId} FOR NO KEY UPDATE", cancellationToken);
        return AccessRules.ScopeOf(await context.ReadGrantsAsync(active.UserId, cancellationToken), permission)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
    }

    private async Task<Membership> FindAsync(
        AccessScope scope, Guid id, int version, CancellationToken cancellationToken)
    {
        var member = await context.Memberships.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (member is null || !(scope.IsWholeOrganization
            || await Visible(scope).AnyAsync(row => row.MembershipId == id, cancellationToken)))
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }

        return member.Version == version
            ? member
            : throw new RejectedException(RejectionKind.Conflict, VersionConflict);
    }

    /// <summary>Refuses to lose the last administrator, or the last one who can sign in without a provider.</summary>
    private async Task RequireOtherAdministratorsAsync(Membership member, CancellationToken cancellationToken)
    {
        var administrators = context.Memberships.Where(row => row.IsActive && context.RoleAssignments.Any(grant =>
            grant.MembershipId == row.Id && grant.Role == Role.OrgAdmin));
        if (!await administrators.AnyAsync(row => row.Id == member.Id, cancellationToken))
        {
            return;
        }

        var others = administrators.Where(row => row.Id != member.Id);
        if (!await others.AnyAsync(cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "member.last_admin");
        }

        if (member.IsEmergencyAdmin && !await others.AnyAsync(row => row.IsEmergencyAdmin, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "member.last_emergency_admin");
        }
    }

    private async Task RequireActiveFacilitiesAsync(IEnumerable<Grant> added, CancellationToken cancellationToken)
    {
        var ids = added.Select(grant => grant.FacilityId).OfType<Guid>().Distinct().ToArray();
        if (await context.Facilities.CountAsync(row => ids.Contains(row.Id) && row.IsActive, cancellationToken)
            != ids.Length)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["grants"] = ["not_supported"] });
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
