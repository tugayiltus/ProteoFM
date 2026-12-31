using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <param name="IsOutside">An outside system sent the period. Nobody can remove it here.</param>
public sealed record AbsenceItem(Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool IsOutside = false);

/// <param name="Id">The membership of the person.</param>
/// <param name="WorkTypeIds">The only kinds of work that the person does. Empty: every kind.</param>
/// <param name="Absences">The ones that are not over.</param>
/// <param name="Version">0 while nobody has written the profile.</param>
public sealed record WorkforcePerson(
    Guid Id, string Name, IReadOnlyList<Guid> SkillIds, IReadOnlyList<Guid> WorkTypeIds,
    IReadOnlyList<AbsenceItem> Absences, int Version);

public sealed record WorkforceProfileChange(
    [property: JsonRequired] int Version, IReadOnlyList<Guid> SkillIds, IReadOnlyList<Guid> WorkTypeIds);

public sealed record NewAbsence(DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>Keeps what the technicians of a site can do and when they are not there.</summary>
public sealed class WorkforceService(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, IdempotencyGuard idempotency,
    EventRecorder events, LeavePlanners planners, TimeProvider clock)
{
    private const string Subject = "member";

    public Task<Page<WorkforcePerson>> ListAsync(
        ActiveSession active, Guid facilityId, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            RequireScope(scope, facilityId);
            var rows = Named(assignments.TechniciansOf(facilityId, default), search, active.Language);
            var found = await rows.Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<WorkforcePerson>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Writes the profile of a technician. One planner of any site of the person is enough.</summary>
    public Task<WorkforcePerson> ChangeProfileAsync(
        ActiveSession active, Guid membershipId, WorkforceProfileChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return WriteAsync(active, membershipId, key, async token =>
        {
            var skillIds = change.SkillIds?.Distinct().ToList() ?? throw FieldChecks.NotSupported("skillIds");
            if (await context.Skills.CountAsync(row => skillIds.Contains(row.Id), token) != skillIds.Count)
            {
                throw FieldChecks.NotSupported("skillIds");
            }

            await SkillService.RequireWorkTypesAsync(context, change.WorkTypeIds, token);
            var profile = await context.WorkforceProfiles.SingleOrDefaultAsync(
                row => row.MembershipId == membershipId, token);
            if ((profile?.Version ?? 0) != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (profile is null)
            {
                context.Add(new WorkforceProfile
                {
                    TenantId = active.TenantId,
                    MembershipId = membershipId,
                    SkillIds = skillIds,
                    WorkTypeIds = [.. change.WorkTypeIds.Distinct()],
                });
            }
            else
            {
                profile.SkillIds = skillIds;
                profile.WorkTypeIds = [.. change.WorkTypeIds.Distinct()];
                profile.Version++;
            }

            events.Audit("workforce.profile_changed", Subject, membershipId, active.UserId);
            return location;
        }, cancellationToken);
    }

    public Task<WorkforcePerson> AddAbsenceAsync(
        ActiveSession active, Guid membershipId, NewAbsence request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        if (request.EndsAt <= request.StartsAt || request.EndsAt <= now || request.EndsAt > now.AddYears(5))
        {
            throw FieldChecks.NotSupported("endsAt");
        }

        if (request.StartsAt < now.AddYears(-1))
        {
            throw FieldChecks.NotSupported("startsAt");
        }

        // The schedule counts in whole minutes, so a part of a minute is absent as a whole.
        var startsAt = request.StartsAt.ToUniversalTime();
        startsAt = startsAt.AddTicks(-(startsAt.Ticks % TimeSpan.TicksPerMinute));
        var endsAt = AssignmentAssistant.NextMinute(request.EndsAt.ToUniversalTime());
        return WriteAsync(active, membershipId, key, async token =>
        {
            await planners.RequireOtherAsync(active, membershipId, token);
            var absence = new Absence
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                MembershipId = membershipId,
                StartsAt = startsAt,
                EndsAt = endsAt,
                CreatedAt = now,
            };
            context.Add(absence);
            events.Audit("workforce.absence_added", Subject, membershipId, active.UserId);
            return location;
        }, cancellationToken);
    }

    public Task<WorkforcePerson> RemoveAbsenceAsync(
        ActiveSession active, Guid membershipId, Guid absenceId, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, membershipId, key, async token =>
        {
            // The person takes back their own leave as a request, and nobody else has to agree to that.
            await planners.RequireOtherAsync(active, membershipId, token);
            context.Remove(await context.Absences.SingleOrDefaultAsync(
                row => row.Id == absenceId && row.MembershipId == membershipId, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found"));
            // The person must not read that the leave is approved when the plan does not know about it any more.
            if (await context.LeaveRequests.SingleOrDefaultAsync(row => row.AbsenceId == absenceId, token) is { } leave)
            {
                leave.Close(LeaveStatus.Cancelled);
            }

            events.Audit("workforce.absence_removed", Subject, membershipId, active.UserId);
            return location;
        }, cancellationToken);
    }

    /// <summary>The people by name, limited to those whose name holds the text.</summary>
    internal IQueryable<NamedReference> Named(IQueryable<Membership> members, string? search, string language)
    {
        var rows = members.Join(
            context.MemberProfiles, member => member.UserId, profile => profile.UserId,
            (member, profile) => new { member.Id, profile.DisplayName });
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = SearchPattern.Containing(search);
            rows = rows.Where(row => EF.Functions.ILike(
                row.DisplayName.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
        }

        // The order stands before the record is made, because the database cannot order by a part of a record.
        return rows.OrderByText(row => row.DisplayName, language).ThenBy(row => row.Id)
            .Select(row => new NamedReference(row.Id, row.DisplayName));
    }

    /// <summary>The active technicians of any site in the scope.</summary>
    internal static IQueryable<Membership> TechniciansIn(ProteoDbContext context, AccessScope scope)
    {
        var isEverywhere = scope.IsWholeOrganization;
        var visible = scope.FacilityIds ?? [];
        return context.Memberships.Where(member => member.IsActive
            && context.RoleAssignments.Any(grant => grant.MembershipId == member.Id && grant.Role == Role.Technician
                && (isEverywhere || grant.FacilityId == null || visible.Contains(grant.FacilityId.Value))));
    }

    /// <summary>A person outside of the sites of the planner does not exist for the planner.</summary>
    internal async Task RequireTechnicianAsync(
        AccessScope scope, Guid membershipId, CancellationToken cancellationToken)
    {
        if (!await TechniciansIn(context, scope).AnyAsync(member => member.Id == membershipId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }
    }

    internal static void RequireScope(AccessScope scope, Guid facilityId)
    {
        if (!scope.Includes(facilityId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private Task<WorkforcePerson> WriteAsync(
        ActiveSession active, Guid membershipId, WriteKey? key, Func<CancellationToken, Task<string>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await RequireTechnicianAsync(scope, membershipId, token);
            idempotency.Complete(key, await change(token));
            await context.SaveOrRejectAsync("version.conflict", token);
            var person = await Named(
                context.Memberships.Where(member => member.Id == membershipId), null, active.Language).SingleAsync(token);
            return (await DescribeAsync([person], token))[0];
        }, cancellationToken);

    private async Task<IReadOnlyList<WorkforcePerson>> DescribeAsync(
        List<NamedReference> found, CancellationToken cancellationToken)
    {
        var ids = found.ConvertAll(row => row.Id);
        var now = clock.GetUtcNow();
        var profiles = await context.WorkforceProfiles.AsNoTracking().Where(row => ids.Contains(row.MembershipId))
            .ToDictionaryAsync(row => row.MembershipId, cancellationToken);
        var absences = (await context.Absences.AsNoTracking()
            .Where(row => ids.Contains(row.MembershipId) && row.EndsAt > now).OrderBy(row => row.StartsAt)
            .ToListAsync(cancellationToken)).ToLookup(row => row.MembershipId);
        return [.. found.Select(row =>
        {
            var profile = profiles.GetValueOrDefault(row.Id);
            return new WorkforcePerson(
                row.Id, row.Name, profile?.SkillIds ?? [], profile?.WorkTypeIds ?? [],
                [.. absences[row.Id].Select(absence => new AbsenceItem(absence.Id, absence.StartsAt, absence.EndsAt))],
                profile?.Version ?? 0);
        })];
    }
}
