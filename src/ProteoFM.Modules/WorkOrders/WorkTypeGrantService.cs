using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Id">The membership.</param>
/// <param name="WorkTypes">Empty for a member without a limit.</param>
/// <param name="IsOwn">True for the person who asks. Nobody changes their own limit.</param>
public sealed record MemberWorkTypes(
    Guid Id, string DisplayName, string? Email, bool IsActive, int Version, IReadOnlyList<WorkTypeReference> WorkTypes,
    bool IsOwn);

/// <param name="Search">A part of the name or of the email address.</param>
/// <param name="WorkTypeId">Only people whose limit names this type.</param>
/// <param name="Limited">Only people with a limit, or only people without one.</param>
public sealed record MemberWorkTypeFilter(string? Search, Guid? WorkTypeId, bool? Limited);

/// <param name="Version">The version of the member that the person saw.</param>
/// <param name="WorkTypeIds">Replaces the limit. Null removes it, so that every type is open again.</param>
public sealed record WorkTypeGrantChange(int Version, IReadOnlyList<Guid>? WorkTypeIds);

/// <summary>Limits members to some work types. The rule itself stands in <see cref="WorkTypeLimits"/>.</summary>
public sealed class WorkTypeGrantService(
    ProteoDbContext context, OrganizationAccess access, WorkTimer timer, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    /// <summary>The members by name, one page at a time. The people of vendors are no members to limit (ADR-0063).</summary>
    public Task<Page<MemberWorkTypes>> ListAsync(
        ActiveSession active, MemberWorkTypeFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageMembers, async token =>
        {
            var members = context.Memberships.AsNoTracking().Where(member => member.VendorId == null);
            if (filter.WorkTypeId is { } typeId)
            {
                members = members.Where(member => context.WorkTypeGrants.Any(
                    limit => limit.MembershipId == member.Id && limit.WorkTypeId == typeId));
            }

            if (filter.Limited is { } limited)
            {
                members = members.Where(
                    member => context.WorkTypeGrants.Any(limit => limit.MembershipId == member.Id) == limited);
            }

            var rows = members.Join(
                context.MemberProfiles, member => member.UserId, profile => profile.UserId,
                (member, profile) => new
                {
                    member.Id,
                    member.UserId,
                    profile.DisplayName,
                    profile.Email,
                    member.IsActive,
                    member.Version,
                });
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var pattern = SearchPattern.Containing(filter.Search);
                rows = rows.Where(row =>
                    EF.Functions.ILike(row.DisplayName.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(row.Email!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(row => row.DisplayName, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var types = await ReadTypesAsync([.. found.Select(row => row.Id)], token);
            return new Page<MemberWorkTypes>(
                [.. found.Select(row => new MemberWorkTypes(
                    row.Id, row.DisplayName, row.Email, row.IsActive, row.Version, [.. types[row.Id]],
                    row.UserId == active.UserId))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<MemberWorkTypes> SetAsync(
        ActiveSession active, Guid id, WorkTypeGrantChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        if (change.WorkTypeIds is { Count: 0 })
        {
            // Nothing at all is what a member without a role has. An empty list is more likely a mistake.
            RejectedException.ThrowIfAny(
                new Dictionary<string, string[]> { ["workTypeIds"] = ["required"] });
        }

        var wanted = change.WorkTypeIds?.ToHashSet() ?? [];
        return access.ExecuteAsync(active, Permission.ManageMembers, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageMembers, token);
            if (!scope.IsWholeOrganization)
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var member = await context.Memberships.SingleOrDefaultAsync(
                row => row.Id == id && row.VendorId == null, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (member.UserId == active.UserId)
            {
                // Otherwise a limit would hold for administrators only as long as they want it.
                throw new RejectedException(RejectionKind.Forbidden, "work_type_grant.own_limit");
            }

            if (member.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            var present = await context.WorkTypeGrants.Where(row => row.MembershipId == id).ToListAsync(token);
            var before = present.Select(row => row.WorkTypeId).ToHashSet();
            var added = wanted.Except(before).ToList();

            // A type out of use can stay in a limit, because its old work is still there.
            if (await context.WorkTypes.CountAsync(type => added.Contains(type.Id) && type.IsActive, token) != added.Count)
            {
                throw WorkOrderRefusals.WrongTarget("workTypeIds");
            }

            context.RemoveRange(present.Where(row => !wanted.Contains(row.WorkTypeId)));
            context.AddRange(added.Select(typeId => new WorkTypeGrant
            {
                TenantId = active.TenantId,
                MembershipId = id,
                WorkTypeId = typeId,
                CreatedAt = clock.GetUtcNow(),
            }));
            member.Version++;
            if (wanted.Count > 0)
            {
                await timer.StopOutsideAsync(member.UserId, wanted, token);
            }

            events.Audit(
                "member.work_types_changed", MembershipEnd.Subject, id, active.UserId, new { Before = before, After = wanted });
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            var profile = await context.MemberProfiles.AsNoTracking().SingleAsync(row => row.UserId == member.UserId, token);
            return new MemberWorkTypes(
                id, profile.DisplayName, profile.Email, member.IsActive, member.Version,
                [.. (await ReadTypesAsync([id], token))[id]], IsOwn: false);
        }, cancellationToken);
    }

    private async Task<ILookup<Guid, WorkTypeReference>> ReadTypesAsync(
        Guid[] members, CancellationToken cancellationToken) =>
        (await context.WorkTypeGrants.AsNoTracking().Where(row => members.Contains(row.MembershipId))
            .Join(context.WorkTypes, row => row.WorkTypeId, type => type.Id, (row, type) => new
            {
                row.MembershipId,
                Type = new WorkTypeReference(type.Id, type.Key, type.Name),
            })
            .ToListAsync(cancellationToken))
            .OrderBy(row => row.Type.Key ?? row.Type.Name, StringComparer.Ordinal).ThenBy(row => row.Type.Id)
            .ToLookup(row => row.MembershipId, row => row.Type);
}
