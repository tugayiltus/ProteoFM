using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Organizations;

public sealed record NewTeam(Guid FacilityId, string Name);

public sealed record TeamChange(int Version, string Name);

public sealed record LeaderChange(int Version, Guid? LeaderId = null);

/// <param name="Search">Part of the name.</param>
/// <param name="FacilityId">Only teams of this site.</param>
/// <param name="Active">Only active or only inactive teams.</param>
public sealed record TeamFilter(string? Search, Guid? FacilityId, bool? Active);

/// <param name="Id">The team.</param>
/// <param name="FacilityId">The site. It never changes.</param>
/// <param name="Name">Unique in the site.</param>
/// <param name="LeaderId">The membership of the leader, always one of the members.</param>
/// <param name="Members">Everyone in the team.</param>
/// <param name="IsActive">An inactive team takes nobody new.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record TeamItem(
    Guid Id, Guid FacilityId, string Name, Guid? LeaderId, IReadOnlyList<PersonItem> Members, bool IsActive,
    int Version);

/// <summary>The teams of the sites. Leading a team gives no permission.</summary>
public sealed class TeamService(
    ProteoDbContext context, OrganizationAccess access, PersonDirectory people, IdempotencyGuard idempotency,
    EventRecorder events, SensitiveHandover handover, TimeProvider clock)
{
    private const string Subject = "team";
    private const string NameTaken = "team.name_taken";

    public Task<Page<TeamItem>> ListAsync(
        ActiveSession active, TeamFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewTeams, async (scope, token) =>
        {
            var rows = Visible(scope).AsNoTracking().Where(row =>
                (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                && (filter.Active == null || row.IsActive == filter.Active));
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var pattern = SearchPattern.Containing(filter.Search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<TeamItem>(await DescribeAsync(found, active.Language, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<TeamItem> CreateAsync(
        ActiveSession active, NewTeam request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name);
        return access.ExecuteAsync(active, Permission.ManageTeams, async (scope, token) =>
        {
            if (!scope.Includes(request.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            await idempotency.EnterAsync(key, token);
            if (!await IsFacilityActiveAsync(request.FacilityId, token))
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            var team = new Team
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                Name = request.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(team);
            events.Audit("team.created", Subject, team.Id, active.UserId, new { request.FacilityId });
            return await SaveAsync(team, key, collection, active.Language, token);
        }, cancellationToken);
    }

    public Task<TeamItem> UpdateAsync(
        ActiveSession active, Guid id, TeamChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name);
        return ChangeAsync(active, id, change.Version, key, collection, (team, _, _) =>
        {
            team.Name = change.Name.Trim();
            events.Audit("team.updated", Subject, id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Replaces the members. A leader who is no longer among them loses the lead.</summary>
    public Task<TeamItem> SetMembersAsync(
        ActiveSession active, Guid id, MemberSelection selection, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(selection);
        var wanted = selection.MemberIds?.ToHashSet() ?? throw FieldChecks.NotSupported("memberIds");
        return ChangeAsync(active, id, selection.Version, key, collection, async (team, scope, token) =>
        {
            // The members of such a team read sensitive requests. Who that is, only the whole organization decides.
            if (!scope.IsWholeOrganization && await context.RequestCategoryTeams.AnyAsync(row => row.TeamId == id, token))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var present = await context.TeamMembers.Where(row => row.TeamId == id).ToListAsync(token);
            var added = wanted.Except(present.Select(row => row.MembershipId)).ToArray();
            var removed = present.Where(row => !wanted.Contains(row.MembershipId)).ToArray();
            if (added.Length > 0)
            {
                await RequireOpenAsync(team, token);
                if (!await people.WorkInAsync(added, team.FacilityId, token))
                {
                    throw FieldChecks.NotSupported("memberIds");
                }
            }

            if (team.LeaderMembershipId is { } leader && !wanted.Contains(leader))
            {
                team.LeaderMembershipId = null;
            }

            context.RemoveRange(removed);
            context.AddRange(added.Select(member => new TeamMember
            {
                TenantId = active.TenantId,
                TeamId = id,
                MembershipId = member,
            }));
            events.Audit(
                "team.members_changed", Subject, id, active.UserId,
                new { Added = added, Removed = removed.Select(row => row.MembershipId), LeaderId = team.LeaderMembershipId });
            if (removed.Length > 0)
            {
                await SettleSensitiveWorkAsync(active, team, token);
            }
        }, cancellationToken);
    }

    public Task<TeamItem> SetLeaderAsync(
        ActiveSession active, Guid id, LeaderChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return ChangeAsync(active, id, change.Version, key, collection, async (team, _, token) =>
        {
            if (change.LeaderId is { } leader && leader != team.LeaderMembershipId)
            {
                await RequireOpenAsync(team, token);
                if (!await context.TeamMembers.AnyAsync(row => row.TeamId == id && row.MembershipId == leader, token))
                {
                    throw new RejectedException(RejectionKind.Conflict, "team.leader_not_member");
                }

                if (!await people.WorkInAsync([leader], team.FacilityId, token))
                {
                    throw FieldChecks.NotSupported("leaderId");
                }
            }

            events.Audit(
                "team.leader_changed", Subject, id, active.UserId,
                new { Before = team.LeaderMembershipId, After = change.LeaderId });
            team.LeaderMembershipId = change.LeaderId;
        }, cancellationToken);
    }

    public Task<TeamItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return ChangeAsync(active, id, version, key, collection, async (team, _, token) =>
        {
            if (isActive)
            {
                await RequireActiveFacilityAsync(team, token);
            }

            team.IsActive = isActive;
            events.Audit(isActive ? "team.activated" : "team.deactivated", Subject, id, active.UserId);
            if (!isActive)
            {
                await SettleSensitiveWorkAsync(active, team, token);
            }
        }, cancellationToken);
    }

    private static void Validate(string? name)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>
    /// Changes one visible team. The version moves with every change, members and leader included, so that two
    /// changes at the same time cannot leave a leader outside the team.
    /// </summary>
    private Task<TeamItem> ChangeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        Func<Team, AccessScope, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageTeams, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);

            // The members of a team also decide who handles sensitive work, and a category names its teams under this lock.
            var scope = await access.LockAsync(active, Permission.ManageTeams, token);
            var team = await Visible(scope).SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (team.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(team, scope, token);
            team.Version++;
            return await SaveAsync(team, key, collection, active.Language, token);
        }, cancellationToken);

    /// <summary>The members of a team read the sensitive work of its categories, so a change of them also changes the work.</summary>
    private async Task SettleSensitiveWorkAsync(ActiveSession active, Team team, CancellationToken cancellationToken)
    {
        var categories = await context.RequestCategoryTeams.Where(link => link.TeamId == team.Id)
            .Select(link => link.CategoryId).ToArrayAsync(cancellationToken);
        if (categories.Length == 0)
        {
            return;
        }

        await handover.HoldAsync(categories, team.FacilityId, cancellationToken);
        await context.SaveOrRejectAsync("version.conflict", cancellationToken);
        await handover.SettleAsync(active.UserId, categories, team.FacilityId, cancellationToken);
    }

    private IQueryable<Team> Visible(AccessScope scope) => scope.FacilityIds is { } facilities
        ? context.Teams.Where(row => facilities.Contains(row.FacilityId))
        : context.Teams;

    private Task<bool> IsFacilityActiveAsync(Guid facilityId, CancellationToken cancellationToken) =>
        context.Facilities.AnyAsync(row => row.Id == facilityId && row.IsActive, cancellationToken);

    private async Task RequireOpenAsync(Team team, CancellationToken cancellationToken)
    {
        if (!team.IsActive)
        {
            throw new RejectedException(RejectionKind.Conflict, "team.inactive");
        }

        await RequireActiveFacilityAsync(team, cancellationToken);
    }

    private async Task RequireActiveFacilityAsync(Team team, CancellationToken cancellationToken)
    {
        if (!await IsFacilityActiveAsync(team.FacilityId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "team.site_inactive");
        }
    }

    private async Task<TeamItem> SaveAsync(
        Team team, WriteKey? key, string collection, string language, CancellationToken cancellationToken)
    {
        idempotency.Complete(key, $"{collection}/{team.Id}");
        await context.SaveOrRejectAsync(NameTaken, cancellationToken);
        return (await DescribeAsync([team], language, cancellationToken))[0];
    }

    private async Task<List<TeamItem>> DescribeAsync(
        List<Team> rows, string language, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var links = await context.TeamMembers.AsNoTracking().Where(row => ids.Contains(row.TeamId))
            .ToListAsync(cancellationToken);
        var known = await people.ReadSortedAsync(
            [.. links.Select(row => row.MembershipId).Distinct()], language, cancellationToken);
        var members = links.ToLookup(row => row.TeamId, row => row.MembershipId);
        return [.. rows.Select(row => new TeamItem(
            row.Id, row.FacilityId, row.Name, row.LeaderMembershipId,
            [.. known.Where(person => members[row.Id].Contains(person.Id))], row.IsActive, row.Version))];
    }
}
