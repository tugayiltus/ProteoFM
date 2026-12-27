using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.FieldRules;

/// <param name="Version">The version the change is based on. 0 while nobody has saved a draft.</param>
/// <param name="Conditions">All conditions of the type, at most 50.</param>
public sealed record FieldRuleDraft(
    [property: JsonRequired] int Version, [property: JsonRequired] IReadOnlyList<FieldCondition> Conditions);

/// <summary>The draft for a type of work.</summary>
/// <param name="WorkTypeId">The type of work.</param>
/// <param name="Version">Has to come back with a change. 0 while nobody has saved a draft.</param>
/// <param name="Conditions">What the draft asks for.</param>
/// <param name="Faults">Why it cannot be published. Empty when it can.</param>
/// <param name="PublishedNumber">The newest published version. New work gets it.</param>
public sealed record FieldRuleItem(
    Guid WorkTypeId, int Version, IReadOnlyList<FieldCondition> Conditions, IReadOnlyList<FieldRuleFault> Faults,
    int? PublishedNumber);

/// <param name="PublishedByName">Null when the person is not a member any more.</param>
public sealed record FieldRuleVersionItem(int Number, DateTimeOffset PublishedAt, string? PublishedByName);

/// <param name="PublishedByName">Null when the person is not a member any more.</param>
public sealed record FieldRuleVersionDetails(
    int Number, DateTimeOffset PublishedAt, string? PublishedByName, IReadOnlyList<FieldCondition> Conditions);

/// <summary>Published rules that something contradicts which was changed after them.</summary>
/// <param name="WorkTypeId">The type of work.</param>
/// <param name="WorkTypeKey">Names a type of the system. The client translates it.</param>
/// <param name="WorkTypeName">Set exactly when there is no key.</param>
/// <param name="Number">The version that new work gets.</param>
/// <param name="Faults">What contradicts it now.</param>
public sealed record FieldRuleConflictItem(
    Guid WorkTypeId, string? WorkTypeKey, string? WorkTypeName, int Number, IReadOnlyList<FieldRuleFault> Faults);

/// <summary>Drafts and publishes what has to be true before work of a type goes on.</summary>
public sealed class FieldRuleService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "field_rule";
    private const int MostConditions = 50;
    private const int MostGroups = 100;

    public Task<FieldRuleItem> ReadAsync(ActiveSession active, Guid typeId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await RequireTypeAsync(typeId, token);
            return await DescribeAsync(typeId, token);
        }, cancellationToken);

    public Task<FieldRuleItem> SaveAsync(
        ActiveSession active, Guid typeId, FieldRuleDraft draft, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(draft);
        RejectedException.ThrowIfAny(ErrorsOf(draft.Conditions));
        return WriteAsync(active, typeId, draft.Version, key, location, (row, _) =>
        {
            if (row is null)
            {
                context.Add(new FieldRuleSet
                {
                    TenantId = active.TenantId,
                    WorkTypeId = typeId,
                    Draft = FieldRuleJson.Write(draft.Conditions),
                    CreatedAt = clock.GetUtcNow(),
                });
            }
            else
            {
                row.Draft = FieldRuleJson.Write(draft.Conditions);
            }

            events.Audit("field_rule.saved", Subject, typeId, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Work that is created from now on gets these conditions. Present work keeps its own.</summary>
    public Task<FieldRuleItem> PublishAsync(
        ActiveSession active, Guid typeId, int version, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, typeId, version, key, location, async (row, token) =>
        {
            var draft = row ?? throw FieldRuleRefusals.NotFound();
            var faults = await FindFaultsAsync(FieldRuleJson.Read(draft.Draft), token);
            if (faults.Exists(fault => fault.Kind != FieldRuleFaultKind.CategoryConflict))
            {
                throw FieldRuleRefusals.HasFaults();
            }

            if (faults.Count > 0)
            {
                throw FieldRuleRefusals.Conflicts(faults);
            }

            var last = await context.FieldRuleVersions.Where(one => one.WorkTypeId == typeId)
                .MaxAsync(one => (int?)one.Number, token) ?? 0;
            context.Add(new FieldRuleVersion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                WorkTypeId = typeId,
                Number = last + 1,
                Definition = draft.Draft,
                PublishedAt = clock.GetUtcNow(),
                PublishedBy = active.UserId,
            });
            events.Audit("field_rule.published", Subject, typeId, active.UserId, new { number = last + 1 });
        }, cancellationToken);
    }

    /// <summary>
    /// The active types whose published rules do not fit the lists any more: a category asks for another photo since then,
    /// or a team, a department or a person is not active any more.
    /// </summary>
    public Task<IReadOnlyList<FieldRuleConflictItem>> ListConflictsAsync(
        ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync<IReadOnlyList<FieldRuleConflictItem>>(active, Permission.ManageCategories, async token =>
        {
            var published = await context.FieldRuleVersions.AsNoTracking()
                .Where(row => !context.FieldRuleVersions.Any(
                    newer => newer.WorkTypeId == row.WorkTypeId && newer.Number > row.Number))
                .Join(
                    context.WorkTypes.Where(type => type.IsActive), row => row.WorkTypeId, type => type.Id,
                    (row, type) => new { type.Id, type.Key, type.Name, row.Number, row.Definition })
                .OrderBy(row => row.Id).ToListAsync(token);
            List<FieldRuleConflictItem> found = [];
            foreach (var row in published)
            {
                var faults = await FindFaultsAsync(FieldRuleJson.Read(row.Definition), token);
                if (faults.Count > 0)
                {
                    found.Add(new(row.Id, row.Key, row.Name, row.Number, faults));
                }
            }

            return found;
        }, cancellationToken);

    /// <summary>The published versions, the newest first.</summary>
    public Task<Page<FieldRuleVersionItem>> ListVersionsAsync(
        ActiveSession active, Guid typeId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await RequireTypeAsync(typeId, token);
            var rows = context.FieldRuleVersions.AsNoTracking().Where(row => row.WorkTypeId == typeId);
            var found = await rows.OrderByDescending(row => row.Number).Skip(page.Offset).Take(page.Size)
                .Select(row => new FieldRuleVersionItem(
                    row.Number, row.PublishedAt,
                    context.MemberProfiles.Where(profile => profile.UserId == row.PublishedBy)
                        .Select(profile => profile.DisplayName).FirstOrDefault()))
                .ToListAsync(token);
            return new Page<FieldRuleVersionItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<FieldRuleVersionDetails> ReadVersionAsync(
        ActiveSession active, Guid typeId, int number, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var found = await context.FieldRuleVersions.AsNoTracking()
                .Where(row => row.WorkTypeId == typeId && row.Number == number)
                .Select(row => new
                {
                    row.Definition,
                    row.PublishedAt,
                    Name = context.MemberProfiles.Where(profile => profile.UserId == row.PublishedBy)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                }).SingleOrDefaultAsync(token) ?? throw FieldRuleRefusals.NotFound();
            return new FieldRuleVersionDetails(
                number, found.PublishedAt, found.Name, FieldRuleJson.Read(found.Definition));
        }, cancellationToken);

    private Task<FieldRuleItem> WriteAsync(
        ActiveSession active, Guid typeId, int version, WriteKey? key, string location,
        Func<FieldRuleSet?, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await RequireTypeAsync(typeId, token);
            var row = await context.FieldRuleSets.SingleOrDefaultAsync(one => one.WorkTypeId == typeId, token);
            if ((row?.Version ?? 0) != version)
            {
                throw FieldRuleRefusals.Changed();
            }

            await change(row, token);
            if (row is not null)
            {
                // Ends the wait of a second person who publishes or changes the same draft.
                row.Version++;
            }

            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await DescribeAsync(typeId, token);
        }, cancellationToken);

    private async Task RequireTypeAsync(Guid typeId, CancellationToken cancellationToken)
    {
        if (!await context.WorkTypes.AnyAsync(row => row.Id == typeId, cancellationToken))
        {
            throw FieldRuleRefusals.NotFound();
        }
    }

    private async Task<FieldRuleItem> DescribeAsync(Guid typeId, CancellationToken cancellationToken)
    {
        var row = await context.FieldRuleSets.AsNoTracking()
            .SingleOrDefaultAsync(one => one.WorkTypeId == typeId, cancellationToken);
        var published = await context.FieldRuleVersions.Where(one => one.WorkTypeId == typeId)
            .MaxAsync(one => (int?)one.Number, cancellationToken);
        var conditions = row is null ? [] : FieldRuleJson.Read(row.Draft);
        return new FieldRuleItem(
            typeId, row?.Version ?? 0, conditions, await FindFaultsAsync(conditions, cancellationToken), published);
    }

    private async Task<List<FieldRuleFault>> FindFaultsAsync(
        IReadOnlyList<FieldCondition> conditions, CancellationToken cancellationToken)
    {
        var faults = FieldRuleCheck.FaultsOf(conditions);
        var teamIds = conditions.SelectMany(condition => condition.TeamIds ?? []).ToHashSet();
        var departmentIds = conditions.SelectMany(condition => condition.DepartmentIds ?? []).ToHashSet();
        var memberIds = conditions.Select(condition => condition.MemberId).OfType<Guid>().ToHashSet();
        var teams = await context.Teams.Where(row => teamIds.Contains(row.Id) && row.IsActive)
            .Select(row => row.Id).ToListAsync(cancellationToken);
        var departments = await context.Departments.Where(row => departmentIds.Contains(row.Id) && row.IsActive)
            .Select(row => row.Id).ToListAsync(cancellationToken);
        var members = await context.Memberships
            .Where(row => memberIds.Contains(row.Id) && row.IsActive && row.VendorId == null)
            .Select(row => row.Id).ToListAsync(cancellationToken);
        foreach (var condition in conditions)
        {
            if ((condition.TeamIds ?? []).Except(teams).Any())
            {
                faults.Add(new(FieldRuleFaultKind.UnknownTarget, condition.Id, "teamIds"));
            }

            if ((condition.DepartmentIds ?? []).Except(departments).Any())
            {
                faults.Add(new(FieldRuleFaultKind.UnknownTarget, condition.Id, "departmentIds"));
            }

            if (condition.MemberId is { } memberId && !members.Contains(memberId))
            {
                faults.Add(new(FieldRuleFaultKind.UnknownTarget, condition.Id, "memberId"));
            }
        }

        var categories = await context.RequestCategories.AsNoTracking().Where(row => row.IsActive)
            .OrderBy(row => row.Name).ToListAsync(cancellationToken);
        faults.AddRange(FieldRuleConflicts.Find(conditions, categories));
        return faults;
    }

    /// <summary>What cannot even be stored. Everything else is a fault that the draft may have.</summary>
    private static Dictionary<string, string[]> ErrorsOf(IReadOnlyList<FieldCondition>? conditions)
    {
        var errors = new Dictionary<string, string[]>();
        if (conditions is null || conditions.Contains(null!))
        {
            errors["conditions"] = ["required"];
            return errors;
        }

        if (conditions.Count > MostConditions
            || conditions.Any(row => row.TeamIds?.Count > MostGroups || row.DepartmentIds?.Count > MostGroups))
        {
            errors["conditions"] = ["not_supported"];
        }

        foreach (var condition in conditions)
        {
            errors.CheckOptionalText("subject", condition.Subject, Lengths.Name);
        }

        return errors;
    }
}
