using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Organizations;

public sealed record NewDepartment(string Code, string Name, Guid? ParentId = null, Guid? ManagerId = null);

public sealed record DepartmentChange(
    int Version, string Code, string Name, Guid? ParentId = null, Guid? ManagerId = null);

/// <summary>The complete list of members, not only the new ones.</summary>
public sealed record MemberSelection(int Version, IReadOnlyList<Guid> MemberIds);

/// <param name="Id">The department.</param>
/// <param name="ParentId">The department above.</param>
/// <param name="Path">The names above this one, beginning at the top.</param>
/// <param name="Code">Unique in the organization.</param>
/// <param name="Name">The name.</param>
/// <param name="Manager">Empty when there is none, or when the reader has no right in the whole organization.</param>
/// <param name="Members">Empty when the reader has no right in the whole organization.</param>
/// <param name="ActiveBelow">The active departments that a deactivation would close too.</param>
/// <param name="IsActive">An inactive department takes no new people and no departments below.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record DepartmentItem(
    Guid Id, Guid? ParentId, IReadOnlyList<string> Path, string Code, string Name, PersonItem? Manager,
    IReadOnlyList<PersonItem>? Members, int ActiveBelow, bool IsActive, int Version);

/// <summary>The department tree of an organization. Only rights in the whole organization can change it.</summary>
public sealed class DepartmentService(
    ProteoDbContext context, OrganizationAccess access, PersonDirectory people, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private const string Subject = "department";
    private const string CodeTaken = "department.code_taken";

    public Task<Page<DepartmentItem>> ListAsync(
        ActiveSession active, string? search, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewTeams, async (scope, token) =>
        {
            var rows = context.Departments.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(row.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            // The tree stands in memory anyway, so the pages can follow it from the top down.
            var tree = await ReadTreeAsync(active.Language, token);
            var matches = await rows.Select(row => row.Id).ToHashSetAsync(token);
            var shown = tree.InOrder().Where(matches.Contains).Skip(page.Offset).Take(page.Size).ToList();
            var found = await context.Departments.AsNoTracking().Where(row => shown.Contains(row.Id)).ToListAsync(token);
            return new Page<DepartmentItem>(
                await DescribeAsync(
                    [.. found.OrderBy(row => shown.IndexOf(row.Id))], tree, scope.IsWholeOrganization,
                    active.Language, token),
                matches.Count);
        }, cancellationToken);
    }

    public Task<DepartmentItem> CreateAsync(
        ActiveSession active, NewDepartment request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Code, request.Name);
        return access.ExecuteAsync(active, Permission.ManageTeams, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var tree = await LockTreeAsync(active, token);
            RequireActiveParent(tree, request.ParentId);
            await RequireActiveManagerAsync(request.ManagerId, token);
            var department = new Department
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                ParentId = request.ParentId,
                ManagerMembershipId = request.ManagerId,
                Code = request.Code.Trim(),
                Name = request.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(department);
            events.Audit(
                "department.created", Subject, department.Id, active.UserId,
                new { request.ParentId, request.ManagerId });
            return await SaveAsync(department, key, collection, active.Language, token);
        }, cancellationToken);
    }

    public Task<DepartmentItem> UpdateAsync(
        ActiveSession active, Guid id, DepartmentChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Code, change.Name);
        return access.ExecuteAsync(active, Permission.ManageTeams, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var tree = await LockTreeAsync(active, token);
            var department = await FindAsync(id, change.Version, token);
            var before = new { department.ParentId, ManagerId = department.ManagerMembershipId };
            if (change.ParentId is { } parentId && parentId != department.ParentId)
            {
                if (parentId == id || tree.Below(id).Contains(parentId))
                {
                    throw new RejectedException(RejectionKind.Conflict, "department.cycle");
                }

                RequireActiveParent(tree, parentId);
            }

            // Someone whose access is closed can stay, but nobody without access can become the manager.
            if (change.ManagerId is not null && change.ManagerId != department.ManagerMembershipId)
            {
                RequireActive(department.IsActive);
                await RequireActiveManagerAsync(change.ManagerId, token);
            }

            department.ParentId = change.ParentId;
            department.ManagerMembershipId = change.ManagerId;
            department.Code = change.Code.Trim();
            department.Name = change.Name.Trim();
            department.Version++;
            events.Audit(
                "department.updated", Subject, id, active.UserId,
                new { Before = before, After = new { change.ParentId, change.ManagerId } });
            return await SaveAsync(department, key, collection, active.Language, token);
        }, cancellationToken);
    }

    public Task<DepartmentItem> SetMembersAsync(
        ActiveSession active, Guid id, MemberSelection selection, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(selection);
        var wanted = selection.MemberIds?.ToHashSet() ?? throw FieldChecks.NotSupported("memberIds");
        return access.ExecuteAsync(active, Permission.ManageTeams, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var department = await FindAsync(id, selection.Version, token);
            var present = await context.DepartmentMembers.Where(row => row.DepartmentId == id).ToListAsync(token);
            var added = wanted.Except(present.Select(row => row.MembershipId)).ToArray();
            var removed = present.Where(row => !wanted.Contains(row.MembershipId)).ToArray();
            RequireActive(department.IsActive || added.Length == 0);
            if (!await people.AreActiveAsync(added, token))
            {
                throw FieldChecks.NotSupported("memberIds");
            }

            context.RemoveRange(removed);
            context.AddRange(added.Select(member => new DepartmentMember
            {
                TenantId = active.TenantId,
                DepartmentId = id,
                MembershipId = member,
            }));
            department.Version++;
            events.Audit(
                "department.members_changed", Subject, id, active.UserId,
                new { Added = added, Removed = removed.Select(row => row.MembershipId) });
            return await SaveAsync(department, key, collection, active.Language, token);
        }, cancellationToken);
    }

    /// <summary>A deactivation covers every department below. An activation changes only this one.</summary>
    public Task<DepartmentItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageTeams, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var tree = await LockTreeAsync(active, token);
            var department = await FindAsync(id, version, token);
            if (department.IsActive != isActive)
            {
                var others = 0;
                if (isActive)
                {
                    RequireActiveParent(tree, department.ParentId);
                }
                else
                {
                    var below = tree.Below(id);
                    others = await context.Departments.Where(row => below.Contains(row.Id) && row.IsActive)
                        .ExecuteUpdateAsync(
                            row => row.SetProperty(item => item.IsActive, false)
                                .SetProperty(item => item.Version, item => item.Version + 1),
                            token);
                }

                department.IsActive = isActive;
                department.Version++;
                events.Audit(
                    isActive ? "department.activated" : "department.deactivated", Subject, id, active.UserId,
                    new { Others = others });
            }

            return await SaveAsync(department, key, collection, active.Language, token);
        }, cancellationToken);
    }

    private static void Validate(string? code, string? name)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("code", code, Lengths.Code);
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
    }

    private static void RequireActive(bool isActive)
    {
        if (!isActive)
        {
            throw new RejectedException(RejectionKind.Conflict, "department.inactive");
        }
    }

    private static void RequireActiveParent(DepartmentTree tree, Guid? parentId)
    {
        if (parentId is { } id)
        {
            RequireActive((tree.Find(id) ?? throw FieldChecks.NotSupported("parentId")).IsActive);
        }
    }

    private async Task RequireActiveManagerAsync(Guid? managerId, CancellationToken cancellationToken)
    {
        if (managerId is { } id && !await people.AreActiveAsync([id], cancellationToken))
        {
            throw FieldChecks.NotSupported("managerId");
        }
    }

    /// <summary>
    /// Changes of the tree wait for each other. Otherwise two moves at the same time could build a cycle, or a new
    /// department could stay active below one that is being closed.
    /// </summary>
    private async Task<DepartmentTree> LockTreeAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        var scope = await access.LockAsync(active, Permission.ManageTeams, cancellationToken);
        return scope.IsWholeOrganization
            ? await ReadTreeAsync(active.Language, cancellationToken)
            : throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
    }

    private async Task<DepartmentTree> ReadTreeAsync(string language, CancellationToken cancellationToken) =>
        new(await context.Departments.AsNoTracking()
            .OrderByText(row => row.Name, language).ThenBy(row => row.Id)
            .Select(row => new DepartmentNode(row.Id, row.ParentId, row.Name, row.IsActive))
            .ToListAsync(cancellationToken));

    private async Task<Department> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var department = await context.Departments.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return department.Version == version
            ? department
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }

    private async Task<DepartmentItem> SaveAsync(
        Department department, WriteKey? key, string collection, string language,
        CancellationToken cancellationToken)
    {
        idempotency.Complete(key, $"{collection}/{department.Id}");
        await context.SaveOrRejectAsync(CodeTaken, cancellationToken);
        var tree = await ReadTreeAsync(language, cancellationToken);
        return (await DescribeAsync([department], tree, withPeople: true, language, cancellationToken))[0];
    }

    private async Task<List<DepartmentItem>> DescribeAsync(
        List<Department> rows, DepartmentTree tree, bool withPeople, string language,
        CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var links = withPeople
            ? await context.DepartmentMembers.AsNoTracking().Where(row => ids.Contains(row.DepartmentId))
                .ToListAsync(cancellationToken)
            : [];
        var managers = withPeople ? rows.Select(row => row.ManagerMembershipId).OfType<Guid>() : [];
        var known = await people.ReadSortedAsync(
            [.. links.Select(row => row.MembershipId).Concat(managers).Distinct()], language, cancellationToken);
        var members = links.ToLookup(row => row.DepartmentId, row => row.MembershipId);
        return [.. rows.Select(row => new DepartmentItem(
            row.Id, row.ParentId, tree.PathOf(row.ParentId), row.Code, row.Name,
            known.Find(person => person.Id == row.ManagerMembershipId),
            withPeople ? [.. known.Where(person => members[row.Id].Contains(person.Id))] : null,
            tree.Below(row.Id).Count(id => tree.Find(id)!.IsActive), row.IsActive, row.Version))];
    }
}
