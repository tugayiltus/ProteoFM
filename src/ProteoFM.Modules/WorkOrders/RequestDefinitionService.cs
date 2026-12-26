using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="CategoryId">An active category. A request for this service belongs to it.</param>
/// <param name="Title">What a person can ask for.</param>
/// <param name="Description">When to choose this service.</param>
/// <param name="Icon">The name of a symbol: small letters, digits and hyphens.</param>
/// <param name="Position">The order among the services of one category.</param>
/// <param name="FacilityIds">Where the service is open. Empty: in every facility.</param>
/// <param name="DepartmentIds">For whose members the service is open. Empty: for everybody.</param>
public sealed record NewRequestDefinition(
    [property: JsonRequired] Guid CategoryId, string Title, string? Description = null, string? Icon = null,
    int Position = 0, IReadOnlyList<Guid>? FacilityIds = null, IReadOnlyList<Guid>? DepartmentIds = null);

/// <param name="Version">The version of the service that the change is based on.</param>
/// <param name="CategoryId">Counts at once, also for what is published.</param>
/// <param name="Title">Goes into the next version.</param>
/// <param name="Description">Goes into the next version.</param>
/// <param name="Icon">The name of a symbol: small letters, digits and hyphens.</param>
/// <param name="Position">The order among the services of one category.</param>
/// <param name="FacilityIds">Counts at once. Empty: in every facility.</param>
/// <param name="DepartmentIds">Counts at once. Empty: for everybody.</param>
public sealed record RequestDefinitionChange(
    [property: JsonRequired] int Version, [property: JsonRequired] Guid CategoryId, string Title,
    [property: JsonRequired] string? Description, [property: JsonRequired] string? Icon,
    [property: JsonRequired] int Position, [property: JsonRequired] IReadOnlyList<Guid> FacilityIds,
    [property: JsonRequired] IReadOnlyList<Guid> DepartmentIds);

/// <param name="Id">The service.</param>
/// <param name="CategoryId">The category of its requests.</param>
/// <param name="Title">The title of the next version.</param>
/// <param name="Description">The description of the next version. Can be empty.</param>
/// <param name="Icon">The name of a symbol.</param>
/// <param name="Position">The order among the services of one category.</param>
/// <param name="FacilityIds">Where the service is open. Empty: in every facility.</param>
/// <param name="DepartmentIds">For whose members the service is open. Empty: for everybody.</param>
/// <param name="IsActive">False for an archived service.</param>
/// <param name="PublishedNumber">The newest version. Empty when nothing is published.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record RequestDefinitionItem(
    Guid Id, Guid CategoryId, string Title, string Description, string? Icon, int Position,
    IReadOnlyList<Guid> FacilityIds, IReadOnlyList<Guid> DepartmentIds, bool IsActive, int? PublishedNumber, int Version);

/// <param name="Version">The version of the service that the change is based on.</param>
/// <param name="Definition">The fields. It can have faults, as long as it can be stored.</param>
public sealed record RequestDefinitionDraftChange(
    [property: JsonRequired] int Version, [property: JsonRequired] ProcedureDefinition Definition);

/// <param name="Definition">The fields.</param>
/// <param name="Faults">What keeps the draft from being published.</param>
/// <param name="UnsupportedFieldIds">
/// Fields that a request cannot have: one of a later part of the work, or a picture. They keep the draft from being published
/// too.
/// </param>
/// <param name="Version">Has to come back with the next change of the service.</param>
public sealed record RequestDefinitionDraft(
    ProcedureDefinition Definition, IReadOnlyList<ProcedureFault> Faults, IReadOnlyList<Guid> UnsupportedFieldIds,
    int Version);

/// <param name="FacilityId">The facility in which the person would ask.</param>
/// <param name="Role">The role of the person there.</param>
/// <param name="DepartmentId">The department of the person, if there is one.</param>
/// <param name="Answers">What the person has entered so far. Any id does for a file.</param>
public sealed record RequestDefinitionPreview(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] Role Role, Guid? DepartmentId = null,
    IReadOnlyList<RequestAnswer>? Answers = null);

/// <param name="IsOffered">Whether the portal would show the service to that person once it is published.</param>
/// <param name="Evaluation">What the form asks for after these answers.</param>
public sealed record RequestDefinitionPreviewResult(bool IsOffered, ProcedureEvaluation Evaluation);

public sealed record PublishedDefinitionItem(int Number, string Title, string Description, DateTimeOffset PublishedAt);

/// <param name="Id">The service.</param>
/// <param name="VersionId">What a request names.</param>
/// <param name="Number">1, 2, 3 and so on for one service.</param>
/// <param name="CategoryId">The category that a request names too.</param>
/// <param name="Title">The title of this version.</param>
/// <param name="Description">The description of this version. Can be empty.</param>
/// <param name="Definition">The fields.</param>
public sealed record PublishedDefinition(
    Guid Id, Guid VersionId, int Number, Guid CategoryId, string Title, string Description, ProcedureDefinition Definition);

/// <summary>Keeps the services of the catalog: their drafts, what is published, and for whom they are open.</summary>
public sealed class RequestDefinitionService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "request_definition";
    private const string VersionConflict = "version.conflict";
    private const int MostTargets = 500;

    private static readonly ProcedureDefinition Empty = new() { Sections = [] };

    public Task<Page<RequestDefinitionItem>> ListAsync(
        ActiveSession active, string? search, Guid? categoryId, bool? isActive, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var rows = context.RequestDefinitions.AsNoTracking().Where(row =>
                (categoryId == null || row.CategoryId == categoryId) && (isActive == null || row.IsActive == isActive));
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Title.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderBy(row => row.Position).ThenBy(row => row.Title).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<RequestDefinitionItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<RequestDefinitionItem> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageCategories,
            async token => await DescribeAsync(await FindAsync(id, token), token), cancellationToken);

    public Task<RequestDefinitionItem> CreateAsync(
        ActiveSession active, NewRequestDefinition definition, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(definition);
        var facilities = definition.FacilityIds ?? [];
        var departments = definition.DepartmentIds ?? [];
        Check(definition.Title, definition.Description, definition.Icon, definition.Position, facilities, departments);
        return WriteAsync(active, key, collection, async token =>
        {
            await RequireCategoryAsync(definition.CategoryId, token);
            var row = new RequestDefinition
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                CategoryId = definition.CategoryId,
                Title = definition.Title.Trim(),
                Description = CatalogChecks.Clean(definition.Description) ?? "",
                Icon = definition.Icon,
                Position = definition.Position,
                FacilityIds = await FindFacilitiesAsync(facilities, [], token),
                DepartmentIds = await FindDepartmentsAsync(departments, [], token),
                Draft = Write(Empty),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("request_definition.created", Subject, row.Id, active.UserId);
            return row;
        }, DescribeAsync, cancellationToken);
    }

    public Task<RequestDefinitionItem> UpdateAsync(
        ActiveSession active, Guid id, RequestDefinitionChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Check(change.Title, change.Description, change.Icon, change.Position, change.FacilityIds, change.DepartmentIds);
        return WriteAsync(active, key, collection, async token =>
        {
            var row = await FindOpenAsync(id, change.Version, token);
            if (row.CategoryId != change.CategoryId)
            {
                await RequireCategoryAsync(change.CategoryId, token);
            }

            row.CategoryId = change.CategoryId;
            row.Title = change.Title.Trim();
            row.Description = CatalogChecks.Clean(change.Description) ?? "";
            row.Icon = change.Icon;
            row.Position = change.Position;
            row.FacilityIds = await FindFacilitiesAsync(change.FacilityIds, row.FacilityIds, token);
            row.DepartmentIds = await FindDepartmentsAsync(change.DepartmentIds, row.DepartmentIds, token);
            row.Version++;
            events.Audit(
                "request_definition.updated", Subject, id, active.UserId,
                new { change.CategoryId, change.FacilityIds, change.DepartmentIds });
            return row;
        }, DescribeAsync, cancellationToken);
    }

    /// <summary>Refuses a person who may not write the catalog, before anybody reads what was sent.</summary>
    public Task RequireWriterAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, _ => Task.FromResult(true), cancellationToken);

    public Task<RequestDefinitionDraft> GetDraftAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var row = await FindAsync(id, token);
            return DescribeDraft(ProcedureJson.Read(row.Draft), row.Version);
        }, cancellationToken);

    /// <summary>Takes a draft with faults too. Only what cannot be stored at all is refused.</summary>
    public Task<RequestDefinitionDraft> SaveDraftAsync(
        ActiveSession active, Guid id, RequestDefinitionDraftChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return WriteAsync(active, key, collection, async token =>
        {
            var row = await FindOpenAsync(id, change.Version, token);
            row.Draft = Write(change.Definition);
            row.Version++;
            events.Audit("request_definition.draft_saved", Subject, id, active.UserId);
            return row;
        }, (row, _) => Task.FromResult(DescribeDraft(change.Definition, row.Version)), cancellationToken);
    }

    /// <summary>Shows the draft as a person with this role in this facility would meet it. Stores nothing.</summary>
    public Task<RequestDefinitionPreviewResult> PreviewAsync(
        ActiveSession active, Guid id, RequestDefinitionPreview preview, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preview);
        RequestAnswers.CheckCount(preview.Answers);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var row = await FindAsync(id, token);
            if (!await context.Facilities.AnyAsync(facility => facility.Id == preview.FacilityId, token))
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            if (!CheckedProcedure.TryCreate(ProcedureJson.Read(row.Draft), out var form, out _))
            {
                throw Faulty();
            }

            // A preview has no file, so one that fits stands in for it.
            var answers = RequestAnswers.Convert(form, preview.Answers ?? [], (field, fileId) =>
                new FileAnswer(field.Id, fileId, field.ContentTypes[0], 1));
            var isOffered = AccessRules.IsAllowed([new Grant(preview.Role, preview.FacilityId)], Permission.CreateRequests, preview.FacilityId)
                && row.IsActive
                && (row.FacilityIds.Count == 0 || row.FacilityIds.Contains(preview.FacilityId))
                && (row.DepartmentIds.Count == 0
                    || (preview.DepartmentId is { } department && row.DepartmentIds.Contains(department)))
                && await context.RequestCategories.AnyAsync(category => category.Id == row.CategoryId && category.IsActive
                    && (!category.IsSensitive || context.HandlingTeams().Any(
                        link => link.CategoryId == category.Id && link.FacilityId == preview.FacilityId)), token);
            return new RequestDefinitionPreviewResult(isOffered, ProcedureEvaluator.Evaluate(form, answers));
        }, cancellationToken);
    }

    /// <summary>Makes the next version from the draft. The draft stays and can be changed for the version after it.</summary>
    public Task<RequestDefinitionItem> PublishAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var row = await FindOpenAsync(id, version, token);
            var draft = ProcedureJson.Read(row.Draft);
            var last = await context.RequestDefinitionVersions.Where(one => one.DefinitionId == id)
                .MaxAsync(one => (int?)one.Number, token) ?? 0;
            if (UnsupportedOf(draft).Count > 0 || !TryPublish(id, last + 1, draft, out var published, out _))
            {
                throw Faulty();
            }

            // Each of these fields takes one photo, and all of them become photos of one request.
            if (RequestAnswers.FieldsOf(draft).Count(field => field is MediaField) > FileService.MostRequestPhotos)
            {
                throw new RejectedException(RejectionKind.Conflict, "request_definition.too_many_files");
            }

            context.Add(new RequestDefinitionVersion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                DefinitionId = id,
                Number = published.Number,
                Title = row.Title,
                Description = row.Description,
                Definition = Write(published.Procedure.Definition),
                PublishedAt = clock.GetUtcNow(),
            });

            // Ends the wait of a second person who publishes or changes the same draft.
            row.Version++;
            events.Audit("request_definition.published", Subject, id, active.UserId, new { published.Number });
            return row;
        }, DescribeAsync, cancellationToken);
    }

    /// <summary>Archives a service or brings it back. Its versions and requests stay readable either way.</summary>
    public Task<RequestDefinitionItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var row = await FindAsync(id, version, token);
            if (row.IsActive != isActive)
            {
                row.IsActive = isActive;
                row.Version++;
                events.Audit(
                    isActive ? "request_definition.activated" : "request_definition.archived", Subject, id, active.UserId);
            }

            return row;
        }, DescribeAsync, cancellationToken);
    }

    public Task<Page<PublishedDefinitionItem>> ListVersionsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await FindAsync(id, token);
            var rows = context.RequestDefinitionVersions.Where(row => row.DefinitionId == id);
            var found = await rows.OrderByDescending(row => row.Number).Skip(page.Offset).Take(page.Size)
                .Select(row => new PublishedDefinitionItem(row.Number, row.Title, row.Description, row.PublishedAt))
                .ToListAsync(token);
            return new Page<PublishedDefinitionItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PublishedDefinition> GetVersionAsync(
        ActiveSession active, Guid id, int number, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var definition = await FindAsync(id, token);
            var row = await context.RequestDefinitionVersions.AsNoTracking()
                .SingleOrDefaultAsync(one => one.DefinitionId == id && one.Number == number, token) ?? throw NotFound();
            return Describe(row, definition.CategoryId);
        }, cancellationToken);

    internal static PublishedDefinition Describe(RequestDefinitionVersion row, Guid categoryId) => new(
        row.DefinitionId, row.Id, row.Number, categoryId, row.Title, row.Description, ProcedureJson.Read(row.Definition));

    private static void Check(
        string? title, string? description, string? icon, int position, IReadOnlyList<Guid>? facilities,
        IReadOnlyList<Guid>? departments)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("title", title, Lengths.Name);
        errors.CheckOptionalText("description", description, Lengths.Description);
        errors.CheckIcon(icon);
        errors.CheckPosition(position);
        if (facilities is null || facilities.Count > MostTargets)
        {
            errors["facilityIds"] = ["not_supported"];
        }

        if (departments is null || departments.Count > MostTargets)
        {
            errors["departmentIds"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static RequestDefinitionDraft DescribeDraft(ProcedureDefinition draft, int version)
    {
        TryPublish(Guid.Empty, 1, draft, out _, out var faults);
        return new RequestDefinitionDraft(draft, faults, UnsupportedOf(draft), version);
    }

    /// <summary>
    /// A form has no files of its own, and whoever fills it in may see neither the members nor every asset. So a form that
    /// refers to a file, a member or an asset is not published.
    /// </summary>
    private static bool TryPublish(
        Guid id, int number, ProcedureDefinition draft, [NotNullWhen(true)] out ProcedureVersion? version,
        out ImmutableArray<ProcedureFault> faults) =>
        ProcedurePublishing.TryPublish(id, number, draft, FileKinds.Images, KnownReferences.None, out version, out faults);

    private static IReadOnlyList<Guid> UnsupportedOf(ProcedureDefinition draft) =>
    [
        .. RequestAnswers.FieldsOf(draft).Where(field => field.Phase != ProcedurePhase.Start || field is PictureField)
            .Select(field => field.Id),
    ];

    /// <summary>The text for the database. A definition that cannot be read again is refused with a word on why.</summary>
    private static string Write(ProcedureDefinition definition) =>
        ProcedureJson.TryWrite(definition, out var json, out var faults)
            ? json
            : throw new RejectedException(RejectionKind.Invalid, "validation.failed")
            {
                Errors = new Dictionary<string, string[]> { ["definition"] = [CodeFor(faults)] },
            };

    private static string CodeFor(ImmutableArray<ProcedureFault> faults) => faults.Any(fault => fault.Kind is
        ProcedureFaultKind.TooLarge or ProcedureFaultKind.TooManyFields or ProcedureFaultKind.TooManySections
        or ProcedureFaultKind.ConditionTooLarge or ProcedureFaultKind.ConditionTooDeep) ? "too_long" : "not_supported";

    private static RejectedException Faulty() => new(RejectionKind.Conflict, "request_definition.faulty");

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private Task<T> WriteAsync<T>(
        ActiveSession active, WriteKey? key, string collection,
        Func<CancellationToken, Task<RequestDefinition>> change,
        Func<RequestDefinition, CancellationToken, Task<T>> describe, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var row = await change(token);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync(VersionConflict, token);
            return await describe(row, token);
        }, cancellationToken);

    private async Task RequireCategoryAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await context.RequestCategories.AnyAsync(row => row.Id == id && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("categoryId");
        }
    }

    /// <summary>A new one has to be active. One that the service already names can stay.</summary>
    private async Task<List<Guid>> FindFacilitiesAsync(
        IReadOnlyList<Guid> wanted, List<Guid> present, CancellationToken cancellationToken)
    {
        var ids = wanted.Distinct().ToList();
        var added = ids.Except(present).ToList();
        return await context.Facilities.CountAsync(row => added.Contains(row.Id) && row.IsActive, cancellationToken) == added.Count
            ? ids
            : throw FieldChecks.NotSupported("facilityIds");
    }

    private async Task<List<Guid>> FindDepartmentsAsync(
        IReadOnlyList<Guid> wanted, List<Guid> present, CancellationToken cancellationToken)
    {
        var ids = wanted.Distinct().ToList();
        var added = ids.Except(present).ToList();
        return await context.Departments.CountAsync(row => added.Contains(row.Id) && row.IsActive, cancellationToken) == added.Count
            ? ids
            : throw FieldChecks.NotSupported("departmentIds");
    }

    private async Task<RequestDefinition> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await context.RequestDefinitions.SingleOrDefaultAsync(row => row.Id == id, cancellationToken) ?? throw NotFound();

    private async Task<RequestDefinition> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await FindAsync(id, cancellationToken);
        return row.Version == version ? row : throw new RejectedException(RejectionKind.Conflict, VersionConflict);
    }

    private async Task<RequestDefinition> FindOpenAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await FindAsync(id, version, cancellationToken);
        return row.IsActive ? row : throw new RejectedException(RejectionKind.Conflict, "request_definition.archived");
    }

    private async Task<RequestDefinitionItem> DescribeAsync(RequestDefinition row, CancellationToken cancellationToken) =>
        (await DescribeAsync([row], cancellationToken))[0];

    private async Task<IReadOnlyList<RequestDefinitionItem>> DescribeAsync(
        List<RequestDefinition> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToList();
        var numbers = await context.RequestDefinitionVersions.Where(row => ids.Contains(row.DefinitionId))
            .GroupBy(row => row.DefinitionId).Select(group => new { group.Key, Number = group.Max(row => row.Number) })
            .ToDictionaryAsync(row => row.Key, row => row.Number, cancellationToken);
        return
        [
            .. rows.Select(row => new RequestDefinitionItem(
                row.Id, row.CategoryId, row.Title, row.Description, row.Icon, row.Position, row.FacilityIds,
                row.DepartmentIds, row.IsActive, numbers.TryGetValue(row.Id, out var number) ? number : null, row.Version)),
        ];
    }
}
