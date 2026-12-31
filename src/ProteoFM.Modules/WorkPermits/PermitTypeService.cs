using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.WorkPermits;

/// <param name="Key">Names a type of the system. The client translates it.</param>
/// <param name="Name">Set exactly when there is no key.</param>
public sealed record PermitTypeReference(Guid Id, string? Key, string? Name);

/// <param name="PublishedNumber">The version that a new permit gets. Null when nobody can ask for one yet.</param>
public sealed record WorkPermitTypeItem(
    Guid Id, string? Key, string? Name, bool IsActive, int? PublishedNumber, int Version);

/// <summary>A kind of work or a category whose work needs a permit of the type. Exactly one of them is set.</summary>
public sealed record PermitRequirementItem(Guid Id, WorkTypeReference? WorkType, NamedReference? Category);

/// <param name="Draft">What the next version will say.</param>
/// <param name="Published">What a new permit gets now. Null before the first version.</param>
/// <param name="Requirements">What needs a permit of the type. A single work order stands with the work.</param>
public sealed record WorkPermitTypeDetails(
    WorkPermitTypeItem Item, PermitTerms Draft, PermitTerms? Published, IReadOnlyList<PermitRequirementItem> Requirements);

public sealed record NewWorkPermitType(string Name);

/// <param name="Name">The new name. A type of the system keeps its own and gets none.</param>
public sealed record WorkPermitTypeChange(
    [property: JsonRequired] int Version, string? Name, [property: JsonRequired] bool IsActive);

public sealed record PermitTermsDraft([property: JsonRequired] int Version, PermitTerms Terms);

/// <param name="Version">The version of the type whose draft the person has read.</param>
public sealed record PermitTermsPublication([property: JsonRequired] int Version);

/// <summary>What needs a permit of the type from now on.</summary>
/// <param name="WorkTypeIds">Every work of these kinds.</param>
/// <param name="CategoryIds">Every work of these categories.</param>
public sealed record PermitRequirementChange(
    [property: JsonRequired] int Version, IReadOnlyList<Guid> WorkTypeIds, IReadOnlyList<Guid> CategoryIds);

/// <param name="PublishedByName">Null when the person is not a member any more.</param>
public sealed record WorkPermitTypeVersionItem(
    int Number, DateTimeOffset PublishedAt, string? PublishedByName, PermitTerms Terms);

/// <summary>The types of permits of an organization, what they say and what needs them.</summary>
public sealed class PermitTypeService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "work_permit_type";

    private const string NameTaken = "work_permit_type.name_taken";
    private const int MostRequirements = 200;

    /// <summary>The types by name, those of the system first. Whoever sees work may read which permits there are.</summary>
    /// <param name="active">The signed-in person.</param>
    /// <param name="isActive">Only the types in use or only the others.</param>
    /// <param name="page">The part of the list.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public Task<Page<WorkPermitTypeItem>> ListAsync(
        ActiveSession active, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewWorkOrders, async (_, token) =>
        {
            var rows = context.WorkPermitTypes.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            var found = await Describe(rows.OrderBy(row => row.Key == null).ThenByText(row => row.Name, active.Language)
                .ThenBy(row => row.Key).Skip(page.Offset).Take(page.Size)).ToListAsync(token);
            return new Page<WorkPermitTypeItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WorkPermitTypeDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, token => DescribeAsync(id, token), cancellationToken);

    public Task<WorkPermitTypeDetails> CreateAsync(
        ActiveSession active, NewWorkPermitType request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        CheckName(request.Name);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await RequireFreeNameAsync(request.Name, except: null, token);
            var type = new WorkPermitType
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(type);
            events.Audit("work_permit_type.created", Subject, type.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{type.Id}");
            await context.SaveOrRejectAsync(NameTaken, token);
            return await DescribeAsync(type.Id, token);
        }, cancellationToken);
    }

    /// <summary>Renames a type or takes it out of use. One that work needs stays, because the work would lose its protection.</summary>
    public Task<WorkPermitTypeDetails> UpdateAsync(
        ActiveSession active, Guid id, WorkPermitTypeChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return WriteAsync(active, id, change.Version, key: null, string.Empty, async (type, token) =>
        {
            if (type.Key is null)
            {
                CheckName(change.Name);
                await RequireFreeNameAsync(change.Name!, id, token);
                type.Name = change.Name!.Trim();
            }
            else if (change.Name is not null)
            {
                throw PermitRefusals.SystemType();
            }

            if (!change.IsActive
                && await context.WorkPermitRequirements.AnyAsync(
                    row => row.PermitTypeId == id && row.LiftedAt == null, token))
            {
                throw PermitRefusals.TypeRequired();
            }

            type.IsActive = change.IsActive;
            events.Audit("work_permit_type.updated", Subject, id, active.UserId, new { change.IsActive });
        }, cancellationToken);
    }

    public Task<WorkPermitTypeDetails> SaveDraftAsync(
        ActiveSession active, Guid id, PermitTermsDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(draft);
        PermitTerms.Check(draft.Terms);
        return WriteAsync(active, id, draft.Version, key: null, string.Empty, async (type, token) =>
        {
            await RequireSkillsAsync(draft.Terms.SkillIds, token);
            type.Draft = PermitTermsJson.Write(draft.Terms.Trimmed());
            events.Audit("work_permit_type.saved", Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>
    /// New permits get these terms. A permit of the version before is not approved or started any more, and work under it
    /// does not begin again. Work that runs at this moment goes on until its permit ends.
    /// </summary>
    public Task<WorkPermitTypeDetails> PublishAsync(
        ActiveSession active, Guid id, PermitTermsPublication publication, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(publication);
        return WriteAsync(active, id, publication.Version, key, location, async (type, token) =>
        {
            var terms = type.Draft is null ? PermitTerms.Empty : PermitTermsJson.Read(type.Draft);
            if (!terms.IsComplete)
            {
                throw PermitRefusals.TypeIncomplete();
            }

            await RequireSkillsAsync(terms.SkillIds, token);
            var number = 1 + (await context.WorkPermitTypeVersions.Where(row => row.PermitTypeId == id)
                .MaxAsync(row => (int?)row.Number, token) ?? 0);
            context.Add(new WorkPermitTypeVersion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                PermitTypeId = id,
                Number = number,
                Terms = type.Draft!,
                PublishedAt = clock.GetUtcNow(),
                PublishedBy = active.UserId,
            });
            events.Audit("work_permit_type.published", Subject, id, active.UserId, new { number });
        }, cancellationToken);
    }

    /// <summary>
    /// Says which kinds and categories need a permit of the type. It counts from the next start of their work. Nobody can
    /// ask for a permit of a type without a version, so such a type is refused here.
    /// </summary>
    public Task<WorkPermitTypeDetails> RequireAsync(
        ActiveSession active, Guid id, PermitRequirementChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        CheckIds(errors, "workTypeIds", change.WorkTypeIds);
        CheckIds(errors, "categoryIds", change.CategoryIds);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, id, change.Version, key: null, string.Empty, async (type, token) =>
        {
            if (change.WorkTypeIds.Count + change.CategoryIds.Count > 0
                && (!type.IsActive || await context.NewestPermitTermsAsync(id, token) is null))
            {
                throw PermitRefusals.TypeUnpublished();
            }

            await RequireKnownAsync(change, token);
            var present = await context.WorkPermitRequirements
                .Where(row => row.PermitTypeId == id && row.WorkOrderId == null).ToListAsync(token);
            context.RemoveRange(present.Where(row => row.WorkTypeId is { } kind
                ? !change.WorkTypeIds.Contains(kind)
                : !change.CategoryIds.Contains(row.CategoryId!.Value)));
            context.AddRange(change.WorkTypeIds.Except(present.Select(row => row.WorkTypeId).OfType<Guid>())
                .Select(kind => New(active, id, workTypeId: kind)));
            context.AddRange(change.CategoryIds.Except(present.Select(row => row.CategoryId).OfType<Guid>())
                .Select(category => New(active, id, categoryId: category)));
            events.Audit(
                "work_permit_type.required", Subject, id, active.UserId, new { change.WorkTypeIds, change.CategoryIds });
        }, cancellationToken);
    }

    /// <summary>The published versions, the newest first.</summary>
    public Task<Page<WorkPermitTypeVersionItem>> ListVersionsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            if (!await context.WorkPermitTypes.AnyAsync(row => row.Id == id, token))
            {
                throw PermitRefusals.NotFound();
            }

            var rows = context.WorkPermitTypeVersions.AsNoTracking().Where(row => row.PermitTypeId == id);
            var found = await rows.OrderByDescending(row => row.Number).Skip(page.Offset).Take(page.Size)
                .Select(row => new
                {
                    row.Number,
                    row.PublishedAt,
                    Name = context.MemberProfiles.Where(profile => profile.UserId == row.PublishedBy)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                    row.Terms,
                }).ToListAsync(token);
            return new Page<WorkPermitTypeVersionItem>(
                [.. found.Select(row => new WorkPermitTypeVersionItem(
                    row.Number, row.PublishedAt, row.Name, PermitTermsJson.Read(row.Terms)))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The index of the database refuses only the same letters. Here capital letters make no difference.</summary>
    private async Task RequireFreeNameAsync(string name, Guid? except, CancellationToken cancellationToken)
    {
        var same = SearchPattern.Exactly(name.Trim());
        if (await context.WorkPermitTypes.AnyAsync(
            row => row.Id != except && row.Name != null && EF.Functions.ILike(row.Name, same, SearchPattern.Escape),
            cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, NameTaken);
        }
    }

    private static void CheckName(string? name)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
    }

    private static void CheckIds(Dictionary<string, string[]> errors, string field, IReadOnlyList<Guid>? ids)
    {
        if (ids is null || ids.Count > MostRequirements || ids.Distinct().Count() != ids.Count)
        {
            errors[field] = ["not_supported"];
        }
    }

    private WorkPermitRequirement New(
        ActiveSession active, Guid typeId, Guid? workTypeId = null, Guid? categoryId = null) => new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            PermitTypeId = typeId,
            WorkTypeId = workTypeId,
            CategoryId = categoryId,
            CreatedBy = active.UserId,
            CreatedAt = clock.GetUtcNow(),
        };

    private async Task RequireSkillsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count != await context.Skills.CountAsync(row => row.IsActive && ids.Contains(row.Id), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("skillIds");
        }
    }

    /// <summary>What the type already names may have gone out of use since.</summary>
    private async Task RequireKnownAsync(PermitRequirementChange change, CancellationToken cancellationToken)
    {
        if (change.WorkTypeIds.Count != await context.WorkTypes.CountAsync(
            row => change.WorkTypeIds.Contains(row.Id), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("workTypeIds");
        }

        if (change.CategoryIds.Count != await context.RequestCategories.CountAsync(
            row => change.CategoryIds.Contains(row.Id), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("categoryIds");
        }
    }

    private Task<WorkPermitTypeDetails> WriteAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Func<WorkPermitType, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var type = await context.WorkPermitTypes.SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw PermitRefusals.NotFound();
            if (type.Version != version)
            {
                throw PermitRefusals.Changed();
            }

            await change(type, token);
            type.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(NameTaken, token);
            return await DescribeAsync(id, token);
        }, cancellationToken);

    private IQueryable<WorkPermitTypeItem> Describe(IQueryable<WorkPermitType> rows) =>
        rows.Select(row => new WorkPermitTypeItem(
            row.Id, row.Key, row.Name, row.IsActive,
            context.WorkPermitTypeVersions.Where(one => one.PermitTypeId == row.Id).Max(one => (int?)one.Number),
            row.Version));

    private async Task<WorkPermitTypeDetails> DescribeAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = context.WorkPermitTypes.AsNoTracking().Where(row => row.Id == id);
        var item = await Describe(rows).SingleOrDefaultAsync(cancellationToken) ?? throw PermitRefusals.NotFound();
        var draft = await rows.Select(row => row.Draft).SingleAsync(cancellationToken);
        var published = await context.NewestPermitTermsAsync(id, cancellationToken);
        var kinds = await context.WorkPermitRequirements.Where(row => row.PermitTypeId == id)
            .Join(context.WorkTypes, row => row.WorkTypeId, kind => kind.Id, (row, kind) => new { row.Id, Kind = kind })
            .OrderBy(row => row.Kind.Key).ThenBy(row => row.Kind.Name).ThenBy(row => row.Id)
            .Select(row => new PermitRequirementItem(
                row.Id, new WorkTypeReference(row.Kind.Id, row.Kind.Key, row.Kind.Name), null))
            .ToListAsync(cancellationToken);
        var categories = await context.WorkPermitRequirements.Where(row => row.PermitTypeId == id)
            .Join(context.RequestCategories, row => row.CategoryId, category => category.Id,
                (row, category) => new { row.Id, Category = category })
            .OrderBy(row => row.Category.Name).ThenBy(row => row.Id)
            .Select(row => new PermitRequirementItem(row.Id, null, new NamedReference(row.Category.Id, row.Category.Name)))
            .ToListAsync(cancellationToken);
        return new(
            item, draft is null ? PermitTerms.Empty : PermitTermsJson.Read(draft),
            published is null ? null : PermitTermsJson.Read(published.Terms), [.. kinds, .. categories]);
    }
}
