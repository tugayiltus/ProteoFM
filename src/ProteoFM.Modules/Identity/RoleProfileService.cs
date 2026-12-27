using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Identity;

/// <param name="Members">How many members have it.</param>
public sealed record RoleProfileItem(
    Guid Id, string Name, IReadOnlyList<Permission> Permissions, bool IsActive, int Version, int Members);

/// <param name="Offered">What the caller can put into an own role, because the caller has it everywhere.</param>
public sealed record RoleProfileList(IReadOnlyList<RoleProfileItem> Items, IReadOnlyList<Permission> Offered);

public sealed record NewRoleProfile(string Name, IReadOnlyList<Permission> Permissions);

/// <param name="Version">The version that the person saw.</param>
public sealed record RoleProfileChange(string Name, IReadOnlyList<Permission> Permissions, bool IsActive, int Version);

/// <param name="FacilityId">The facility, or null for the whole organization.</param>
public sealed record ProfilePlace(Guid ProfileId, Guid? FacilityId);

/// <param name="Version">The version of the member.</param>
public sealed record MemberProfiles(Guid Id, int Version, IReadOnlyList<ProfilePlace> Grants);

/// <param name="Version">The version of the member that the person saw.</param>
/// <param name="Grants">Replaces all own roles in the places that the caller may manage. The others stay.</param>
public sealed record MemberProfilesChange(int Version, IReadOnlyList<ProfilePlace> Grants);

/// <summary>
/// The own roles of an organization, and who has them. Nobody makes, changes, gives or takes one with a permission that they
/// do not have in the same place (ADR-0065).
/// </summary>
public sealed class RoleProfileService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TrialGate gate, TimeProvider clock)
{
    /// <summary>Enough for an organization, and few enough to show at once.</summary>
    internal const int MostProfiles = 100;

    private const string Subject = "role_profile";
    private const string GrantsField = "grants";
    private const string PermissionsField = "permissions";
    private const string VersionConflict = "version.conflict";

    public Task<RoleProfileList> ListAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (own, token) =>
        {
            if (AccessRules.ScopeOf(own, Permission.AssignRoles) is null)
            {
                throw Forbidden();
            }

            var rows = await context.RoleProfiles.AsNoTracking().OrderByText(row => row.Name, active.Language)
                .ThenBy(row => row.Id).ToListAsync(token);
            var members = await context.RoleProfileGrants.GroupBy(row => row.ProfileId)
                .Select(group => new { group.Key, Count = group.Select(row => row.MembershipId).Distinct().Count() })
                .ToDictionaryAsync(row => row.Key, row => row.Count, token);
            return new RoleProfileList(
                [.. rows.Select(row => Describe(row, members.GetValueOrDefault(row.Id)))],
                [.. Enum.GetValues<Permission>().Where(permission =>
                    !RoleProfile.Kept.Contains(permission) && AccessRules.IsAllowed(own, permission, null))]);
        }, cancellationToken);

    public Task<RoleProfileItem> CreateAsync(
        ActiveSession active, NewRoleProfile request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var wanted = Validate(request.Name, request.Permissions);
        return WriteAsync(active, key, collection, async token =>
        {
            await access.RequireHeldAsync(active, [new ProfileGrant(wanted, null)], token);
            if (await context.RoleProfiles.CountAsync(token) >= MostProfiles)
            {
                throw new RejectedException(RejectionKind.Conflict, "role_profile.limit_reached");
            }

            var profile = new RoleProfile
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                Permissions = Names(wanted),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(profile);
            events.Audit("role_profile.created", Subject, profile.Id, active.UserId, new { After = profile.Permissions });
            return profile;
        }, cancellationToken);
    }

    /// <summary>
    /// The change holds at once for everybody who has the role. So the caller needs what the role gives before and after it,
    /// and cannot widen for others what they could not give them.
    /// </summary>
    public Task<RoleProfileItem> UpdateAsync(
        ActiveSession active, Guid id, RoleProfileChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var wanted = Validate(change.Name, change.Permissions);
        return WriteAsync(active, key, collection, async token =>
        {
            var profile = await context.RoleProfiles.SingleOrDefaultAsync(row => row.Id == id, token) ?? throw NotFound();
            if (profile.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            var before = RoleProfile.Read(profile.Permissions);
            await access.RequireHeldAsync(active, [new ProfileGrant(before.Union(wanted).ToHashSet(), null)], token);
            events.Audit("role_profile.updated", Subject, id, active.UserId, new
            {
                Before = Names(before),
                After = Names(wanted),
                WasActive = profile.IsActive,
                change.IsActive,
            });
            profile.Name = change.Name.Trim();
            profile.Permissions = Names(wanted);
            profile.IsActive = change.IsActive;
            profile.Version++;
            return profile;
        }, cancellationToken);
    }

    public Task<MemberProfiles> ReadMemberAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.AssignRoles, async (scope, token) =>
        {
            var member = await FindMemberAsync(scope, id, token);
            return Describe(member, scope, await context.RoleProfileGrants.AsNoTracking()
                .Where(row => row.MembershipId == id).ToListAsync(token));
        }, cancellationToken);

    public Task<MemberProfiles> SetMemberAsync(
        ActiveSession active, Guid id, MemberProfilesChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        if (change.Grants is null || change.Grants.Any(grant => grant is null))
        {
            throw FieldChecks.NotSupported(GrantsField);
        }

        var wanted = change.Grants.ToHashSet();
        return access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.AssignRoles, token);
            if (!wanted.All(grant => Covers(scope, grant.FacilityId)))
            {
                throw Forbidden();
            }

            var member = await FindMemberAsync(scope, id, token);
            if (member.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            var present = (await context.RoleProfileGrants.Where(row => row.MembershipId == id).ToListAsync(token))
                .Where(row => Covers(scope, row.FacilityId)).ToList();
            var before = present.Select(ToPlace).ToHashSet();
            var added = wanted.Except(before).ToList();

            // As for the roles: after a trial something can still be taken away, but nobody gets more (ADR-0039).
            if (added.Count > 0 && !await gate.MayWriteAsync(token))
            {
                throw new RejectedException(RejectionKind.Forbidden, "trial.ended");
            }

            await RequireUsableAsync(added, token);
            await RequireHeldAsync(active, [.. added, .. before.Except(wanted)], token);
            context.RemoveRange(present.Where(row => !wanted.Contains(ToPlace(row))));
            var rows = added.ConvertAll(grant => new RoleProfileGrant
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                MembershipId = id,
                ProfileId = grant.ProfileId,
                FacilityId = grant.FacilityId,
                CreatedAt = clock.GetUtcNow(),
            });
            context.AddRange(rows);
            member.Version++;

            // Timers and bookings hang on the role of a technician, which no own role gives. So nobody has to be told.
            events.Audit(
                "member.role_profiles_changed", MembershipEnd.Subject, id, active.UserId,
                new { Before = before, After = wanted });
            idempotency.Complete(key, $"{collection}/{id}/role-profiles");
            await context.SaveOrRejectAsync(VersionConflict, token);
            return Describe(member, scope, [.. present.Where(row => wanted.Contains(ToPlace(row))), .. rows]);
        }, cancellationToken);
    }

    private static bool Covers(AccessScope scope, Guid? facilityId) =>
        facilityId is { } id ? scope.Includes(id) : scope.IsWholeOrganization;

    private static ProfilePlace ToPlace(RoleProfileGrant row) => new(row.ProfileId, row.FacilityId);

    private static List<string> Names(IEnumerable<Permission> permissions) =>
        [.. permissions.Order().Select(permission => permission.ToString())];

    private static RoleProfileItem Describe(RoleProfile row, int members) => new(
        row.Id, row.Name, [.. RoleProfile.Read(row.Permissions).Order()], row.IsActive, row.Version, members);

    private static MemberProfiles Describe(Membership member, AccessScope scope, IEnumerable<RoleProfileGrant> rows) => new(
        member.Id, member.Version,
        [.. rows.Where(row => Covers(scope, row.FacilityId)).Select(ToPlace)
            .OrderBy(row => row.ProfileId).ThenBy(row => row.FacilityId)]);

    private static HashSet<Permission> Validate(string? name, IReadOnlyList<Permission>? permissions)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        if (permissions is null || permissions.Count == 0)
        {
            errors[PermissionsField] = ["required"];
        }
        else if (permissions.Any(permission => !Enum.IsDefined(permission)))
        {
            errors[PermissionsField] = ["not_supported"];
        }
        else if (permissions.Any(RoleProfile.Kept.Contains))
        {
            errors[PermissionsField] = ["role_profile.kept"];
        }

        RejectedException.ThrowIfAny(errors);
        return [.. permissions!];
    }

    private Task<RoleProfileItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<RoleProfile>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.AssignRoles, token);
            if (!scope.IsWholeOrganization)
            {
                throw Forbidden();
            }

            var profile = await change(token);
            idempotency.Complete(key, $"{collection}/{profile.Id}");
            await context.SaveOrRejectAsync("role_profile.name_taken", token);
            var members = await context.RoleProfileGrants.Where(row => row.ProfileId == profile.Id)
                .Select(row => row.MembershipId).Distinct().CountAsync(token);
            return Describe(profile, members);
        }, cancellationToken);

    /// <summary>Somebody who gives roles at one site changes only people who work there, as with the roles. A person of a vendor has none.</summary>
    private async Task<Membership> FindMemberAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var member = await context.Memberships.SingleOrDefaultAsync(
            row => row.Id == id && row.VendorId == null, cancellationToken);
        if (member is null || (scope.FacilityIds is { } facilities && !await context.RoleAssignments.AnyAsync(
            row => row.MembershipId == id && facilities.Contains(row.FacilityId!.Value), cancellationToken)))
        {
            throw NotFound();
        }

        return member;
    }

    private async Task RequireUsableAsync(IReadOnlyCollection<ProfilePlace> added, CancellationToken cancellationToken)
    {
        var profiles = added.Select(grant => grant.ProfileId).Distinct().ToArray();
        var facilities = added.Select(grant => grant.FacilityId).OfType<Guid>().Distinct().ToArray();
        if (await context.RoleProfiles.CountAsync(row => profiles.Contains(row.Id) && row.IsActive, cancellationToken)
                != profiles.Length
            || await context.Facilities.CountAsync(row => facilities.Contains(row.Id) && row.IsActive, cancellationToken)
                != facilities.Length)
        {
            throw FieldChecks.NotSupported(GrantsField);
        }
    }

    /// <summary>One out of use counts with all that it holds, because it can come back.</summary>
    private async Task RequireHeldAsync(
        ActiveSession active, List<ProfilePlace> changed, CancellationToken cancellationToken)
    {
        var ids = changed.Select(grant => grant.ProfileId).Distinct().ToArray();
        var permissions = await context.RoleProfiles.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => RoleProfile.Read(row.Permissions), cancellationToken);
        await access.RequireHeldAsync(
            active, changed.Select(grant => new ProfileGrant(permissions[grant.ProfileId], grant.FacilityId)),
            cancellationToken);
    }

    private static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");
}
