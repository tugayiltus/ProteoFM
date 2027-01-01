using System.Collections.Immutable;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Manuals;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// Keeps the library of procedures. Whoever manages the lists of the organization writes it and sees the drafts. Whoever
/// plans work reads what is published.
/// </summary>
public sealed class ProcedureService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    internal const string Subject = "procedure";
    internal const string CodeTaken = "procedure.code_taken";
    private const string VersionConflict = "version.conflict";

    private static readonly ProcedureDefinition Empty = new() { Sections = [] };

    public Task<Page<ProcedureItem>> ListAsync(
        ActiveSession active, ProcedureFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return ReadAsync(active, async (visible, token) =>
        {
            var rows = Narrow(visible, filter);
            var found = await Describe(rows.OrderByText(row => row.Title, active.Language).ThenBy(row => row.Code)
                .Skip(page.Offset).Take(page.Size)).ToListAsync(token);
            return new Page<ProcedureItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// What a person can begin an inspection with that stands alone. The library itself stays closed for technicians: they
    /// learn which published procedures there are and nothing about their drafts, versions or files.
    /// </summary>
    public Task<Page<InspectionProcedure>> ListForInspectionsAsync(
        ActiveSession active, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            if (!grants.OfType<Grant>().Any(grant => grant.Role == Role.Technician)
                && AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is null)
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var rows = Narrow(
                context.Procedures.AsNoTracking(),
                new ProcedureFilter(search, null, null, null, null, IsActive: true, IsPublished: true));
            var found = await rows.OrderByText(row => row.Title, active.Language).ThenBy(row => row.Code)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new InspectionProcedure(
                    row.Id, row.Code, row.Title,
                    context.PublishedProcedures.Where(one => one.ProcedureId == row.Id).Max(one => one.Number)))
                .ToListAsync(token);
            return new Page<InspectionProcedure>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ProcedureItem> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        ReadAsync(active, (visible, token) => FindItemAsync(visible, id, token), cancellationToken);

    public Task<ProcedureItem> CreateAsync(
        ActiveSession active, NewProcedure procedure, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(procedure);
        Check(procedure.Code, procedure.Title, procedure.Description, procedure.Sector, procedure.SubSector);
        return WriteAsync(active, key, collection, CodeTaken, async token =>
        {
            await RequireCategoryAsync(procedure.AssetCategoryId, token);
            await RequireTypeAsync(procedure.WorkTypeId, token);
            var row = new Procedure
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Code = procedure.Code.Trim(),
                Title = procedure.Title.Trim(),
                Description = Clean(procedure.Description) ?? "",
                Sector = procedure.Sector,
                SubSector = Clean(procedure.SubSector),
                AssetCategoryId = procedure.AssetCategoryId,
                WorkTypeId = procedure.WorkTypeId,
                Draft = WriteDraft(Empty, KnownReferences.None, out _),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("procedure.created", Subject, row.Id, active.UserId);
            return row;
        }, ItemOfAsync, cancellationToken);
    }

    public Task<ProcedureItem> UpdateAsync(
        ActiveSession active, Guid id, ProcedureChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Check(change.Code, change.Title, change.Description, change.Sector, change.SubSector);
        return WriteAsync(active, key, collection, CodeTaken, async token =>
        {
            var row = await FindOpenAsync(id, change.Version, token);
            if (row.AssetCategoryId != change.AssetCategoryId)
            {
                await RequireCategoryAsync(change.AssetCategoryId, token);
            }

            if (row.WorkTypeId != change.WorkTypeId)
            {
                await RequireTypeAsync(change.WorkTypeId, token);
            }

            row.Code = change.Code.Trim();
            row.Title = change.Title.Trim();
            row.Description = Clean(change.Description) ?? "";
            row.Sector = change.Sector;
            row.SubSector = Clean(change.SubSector);
            row.AssetCategoryId = change.AssetCategoryId;
            row.WorkTypeId = change.WorkTypeId;
            row.Version++;
            events.Audit("procedure.updated", Subject, id, active.UserId);
            return row;
        }, ItemOfAsync, cancellationToken);
    }

    /// <summary>Refuses a person who may not write the library, before anybody reads what was sent.</summary>
    public Task RequireWriterAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, _ => Task.FromResult(true), cancellationToken);

    /// <summary>Refuses a person who may not read the library, before anybody reads what was sent.</summary>
    public Task RequireReaderAsync(ActiveSession active, CancellationToken cancellationToken) =>
        ReadAsync(active, (_, _) => Task.FromResult(true), cancellationToken);

    public Task<ProcedureDraft> GetDraftAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageCategories,
            async token =>
            {
                var row = await FindAsync(context.Procedures.AsNoTracking(), id, token);
                var definition = ProcedureJson.Read(row.Draft);
                var known = await context.FindReferencesAsync(id, definition, token);
                return new ProcedureDraft(
                    definition, ProcedurePublishing.FindFaults(definition, FileKinds.Storable, known, out _), row.Version);
            }, cancellationToken);

    /// <summary>Takes a draft with faults too. Only what cannot be stored at all is refused.</summary>
    public Task<ProcedureDraft> SaveDraftAsync(
        ActiveSession active, Guid id, ProcedureDraftChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        ImmutableArray<ProcedureFault> faults = [];
        return WriteAsync(active, key, collection, VersionConflict, async token =>
        {
            await context.LockProcedureAsync(id, token);
            var row = await FindOpenAsync(id, change.Version, token);
            var known = await context.FindReferencesAsync(id, change.Definition, token);
            row.Draft = WriteDraft(change.Definition, known, out faults);
            row.Version++;
            events.Audit("procedure.draft_saved", Subject, id, active.UserId);
            return row;
        }, (row, _) => Task.FromResult(new ProcedureDraft(change.Definition, faults, row.Version)), cancellationToken);
    }

    /// <summary>Makes the next version from the draft. The draft stays and can be changed for the version after it.</summary>
    public Task<ProcedureItem> PublishAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, VersionConflict, async token =>
        {
            await context.LockProcedureAsync(id, token);
            var row = await FindOpenAsync(id, version, token);
            var draft = ProcedureJson.Read(row.Draft);
            if (await context.KeepUnreviewedAsync(id, draft, await context.TodayAsync(clock, token), token) is not [])
            {
                throw new RejectedException(RejectionKind.Conflict, "procedure.review_needed");
            }

            var known = await context.FindReferencesAsync(id, draft, token);
            var last = await context.PublishedProcedures.Where(one => one.ProcedureId == id)
                .MaxAsync(one => (int?)one.Number, token) ?? 0;
            if (!ProcedurePublishing.TryPublish(
                id, last + 1, draft, FileKinds.Storable, known, out var published, out _))
            {
                throw HasFaults();
            }

            var versionId = Guid.CreateVersion7();
            context.Add(new PublishedProcedure
            {
                Id = versionId,
                TenantId = active.TenantId,
                ProcedureId = id,
                Number = published.Number,
                Title = row.Title,
                Description = row.Description,
                Definition = ProcedureJson.Write(published.Procedure),
                PublishedAt = clock.GetUtcNow(),
            });
            context.AddRange(ProcedureReferences.FileIds(draft).Select(fileId => new PublishedProcedureFile
            {
                TenantId = active.TenantId,
                VersionId = versionId,
                ProcedureId = id,
                FileId = fileId,
            }));

            // Ends the wait of a second person who publishes or changes the same draft.
            row.Version++;
            events.Audit("procedure.published", Subject, id, active.UserId);
            return row;
        }, ItemOfAsync, cancellationToken);
    }

    /// <summary>
    /// Starts a new procedure. It takes the fields and the marks over, except a mark that is not in use any more. It has no
    /// link to its source: it gets a right of its own to the files, and nobody is responsible in it, because a person was
    /// chosen for the source only. A role stays.
    /// </summary>
    public Task<ProcedureItem> CopyAsync(
        ActiveSession active, Guid id, ProcedureCopy copy, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(copy);
        Check(copy.Code, copy.Title, description: null, sector: null, subSector: null);
        return WriteAsync(active, key, collection, CodeTaken, async token =>
        {
            // Otherwise somebody could delete a file of the draft before the copy has it.
            await context.LockProcedureAsync(id, token);
            var source = await FindAsync(context.Procedures.AsNoTracking(), id, token);
            var definition = WithoutPersons(ProcedureJson.Read(copy.Number is { } number
                ? (await FindVersionAsync(id, number, token)).Definition
                : source.Draft));
            var fileIds = ProcedureReferences.FileIds(definition);
            var files = await context.FilesOfProcedure(id)
                .Where(file => fileIds.Contains(file.Id) && file.ScanState != FileScanState.Refused)
                .Select(file => file.Id).ToListAsync(token);
            var row = new Procedure
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Code = copy.Code.Trim(),
                Title = copy.Title.Trim(),
                Description = source.Description,
                Sector = source.Sector,
                SubSector = source.SubSector,
                AssetCategoryId = await context.AssetCategories
                    .Where(category => category.Id == source.AssetCategoryId && category.IsActive)
                    .Select(category => (Guid?)category.Id).SingleOrDefaultAsync(token),
                WorkTypeId = await context.WorkTypes
                    .Where(type => type.Id == source.WorkTypeId && type.IsActive)
                    .Select(type => (Guid?)type.Id).SingleOrDefaultAsync(token),
                Draft = WriteDraft(definition, KnownReferences.None, out _),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            context.AddRange(files.Select(
                fileId => new ProcedureFile { TenantId = active.TenantId, ProcedureId = row.Id, FileId = fileId }));
            context.AddRange((await context.FindSourcesAsync(id, definition, token)).Select(source => new ProcedureSource
            {
                TenantId = active.TenantId,
                ProcedureId = row.Id,
                FieldId = source.FieldId,
                ManualId = source.ManualId,
                Page = source.Page,
                Quote = source.Quote,
                IsQuoteChecked = source.IsQuoteChecked,
            }));
            events.Audit("procedure.copied", Subject, row.Id, active.UserId);
            return row;
        }, ItemOfAsync, cancellationToken);
    }

    /// <summary>Starts a procedure whose draft has one section. The caller checked the code, the title and the right.</summary>
    internal Procedure StartWith(ActiveSession active, string code, string title, ProcedureSection section)
    {
        var row = new Procedure
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            Code = code.Trim(),
            Title = title.Trim(),
            Description = "",
            Draft = WriteDraft(Empty with { Sections = [section] }, KnownReferences.None, out _),
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(row);
        events.Audit("procedure.created", Subject, row.Id, active.UserId);
        return row;
    }

    /// <summary>Adds a section behind the others of a draft. The caller checked the right.</summary>
    internal async Task<Procedure> AddSectionAsync(
        ActiveSession active, Guid id, int version, ProcedureSection section, CancellationToken cancellationToken)
    {
        await context.LockProcedureAsync(id, cancellationToken);
        var row = await FindOpenAsync(id, version, cancellationToken);
        var draft = ProcedureJson.Read(row.Draft);
        draft = draft with { Sections = [.. draft.Sections, section] };
        row.Draft = WriteDraft(draft, await context.FindReferencesAsync(id, draft, cancellationToken), out _);
        row.Version++;
        events.Audit("procedure.draft_saved", Subject, id, active.UserId);
        return row;
    }

    /// <summary>
    /// Starts a new procedure from a ready form. It notes where it came from, and nothing else ties it to the ready form: a
    /// later version of that form changes nothing here.
    /// </summary>
    public Task<ProcedureItem> CopyReadyFormAsync(
        ActiveSession active, ReadyForm form, GalleryCopy copy, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(copy);
        var language = active.LanguageFor(copy.Language);
        var item = ProcedureGallery.Describe(form, language);
        var title = Clean(copy.Title) ?? item.Title;
        Check(copy.Code, title, description: null, sector: null, subSector: null);
        return WriteAsync(active, key, collection, CodeTaken, async token =>
        {
            if (copy.Version != form.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            var row = new Procedure
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Code = copy.Code.Trim(),
                Title = title,
                Description = item.Description,
                Sector = item.Sector,
                SubSector = item.SubSector.Name,
                WorkTypeId = await context.WorkTypes.Where(type => type.Key == item.WorkKind && type.IsActive)
                    .Select(type => (Guid?)type.Id).SingleOrDefaultAsync(token),
                Draft = ProcedureJson.Write(form.Texts[language].Procedure),
                GalleryCode = form.Code,
                GalleryVersion = form.Version,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("procedure.copied", Subject, row.Id, active.UserId);
            return row;
        }, ItemOfAsync, cancellationToken);
    }

    /// <summary>Archives a procedure or brings it back. Its versions stay readable either way.</summary>
    public Task<ProcedureItem> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, VersionConflict, async token =>
        {
            var row = await FindAsync(id, version, token);
            if (row.IsActive != isActive)
            {
                row.IsActive = isActive;
                row.Version++;
                events.Audit(isActive ? "procedure.activated" : "procedure.archived", Subject, id, active.UserId);
            }

            return row;
        }, ItemOfAsync, cancellationToken);
    }

    public Task<Page<PublishedProcedureItem>> ListVersionsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return ReadAsync(active, async (visible, token) =>
        {
            if (!await visible.AnyAsync(row => row.Id == id, token))
            {
                throw NotFound();
            }

            var rows = context.PublishedProcedures.Where(row => row.ProcedureId == id);
            var found = await rows.OrderByDescending(row => row.Number).Skip(page.Offset).Take(page.Size)
                .Select(row => new PublishedProcedureItem(row.Number, row.Title, row.Description, row.PublishedAt))
                .ToListAsync(token);
            return new Page<PublishedProcedureItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PublishedProcedureDetail> GetVersionAsync(
        ActiveSession active, Guid id, int number, CancellationToken cancellationToken) =>
        ReadAsync(
            active, async (_, token) => await context.DescribeAsync(await FindVersionAsync(id, number, token), token),
            cancellationToken);

    /// <summary>Says what the draft asks for after these answers. Stores nothing.</summary>
    public Task<ProcedureEvaluation> PreviewDraftAsync(
        ActiveSession active, Guid id, ProcedurePreview preview, CancellationToken cancellationToken)
    {
        var answers = AnswersOf(preview);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var row = await FindAsync(context.Procedures.AsNoTracking(), id, token);
            return Evaluate(row.Draft, answers);
        }, cancellationToken);
    }

    /// <summary>Says what a published version asks for after these answers. Stores nothing.</summary>
    public Task<ProcedureEvaluation> PreviewVersionAsync(
        ActiveSession active, Guid id, int number, ProcedurePreview preview, CancellationToken cancellationToken)
    {
        var answers = AnswersOf(preview);
        return ReadAsync(
            active, async (_, token) => Evaluate((await FindVersionAsync(id, number, token)).Definition, answers),
            cancellationToken);
    }

    private static void Check(string? code, string? title, string? description, BusinessSector? sector, string? subSector)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("code", code, Lengths.Code);
        errors.CheckText("title", title, Lengths.Name);
        errors.CheckOptionalText("description", description, Lengths.Description);
        errors.CheckOptionalText("subSector", subSector, Lengths.Name);
        if (sector is { } chosen && !Enum.IsDefined(chosen))
        {
            errors["sector"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <param name="definition">The draft.</param>
    /// <param name="known">What is there of everything that it refers to.</param>
    /// <param name="faults">What keeps it from being published.</param>
    private static string WriteDraft(
        ProcedureDefinition definition, KnownReferences known, out ImmutableArray<ProcedureFault> faults)
    {
        faults = ProcedurePublishing.FindFaults(definition, FileKinds.Storable, known, out var json);
        if (json is not null)
        {
            return json;
        }

        var error = faults.Any(fault => fault.Kind == ProcedureFaultKind.TooLarge) ? "too_long" : "not_supported";
        throw new RejectedException(RejectionKind.Invalid, "validation.failed")
        {
            Errors = new Dictionary<string, string[]> { ["definition"] = [error] },
        };
    }

    private static ProcedureDefinition WithoutPersons(ProcedureDefinition definition) => definition with
    {
        Sections =
        [
            .. definition.Sections.Select(section => section with
            {
                Fields = [.. section.Fields.Select(field => field with { ResponsibleId = null })],
            }),
        ],
    };

    internal static ImmutableArray<ProcedureAnswer> AnswersOf(ProcedurePreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return preview.Answers.HasGap() ? throw FieldChecks.NotSupported("answers") : preview.Answers;
    }

    private static ProcedureEvaluation Evaluate(string definition, ImmutableArray<ProcedureAnswer> answers) =>
        CheckedProcedure.TryCreate(ProcedureJson.Read(definition), out var procedure, out _)
            ? ProcedureEvaluator.Evaluate(procedure, answers)
            : throw HasFaults();

    private static RejectedException HasFaults() => new(RejectionKind.Conflict, "procedure.has_faults");

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static async Task<Procedure> FindAsync(
        IQueryable<Procedure> rows, Guid id, CancellationToken cancellationToken) =>
        await rows.SingleOrDefaultAsync(row => row.Id == id, cancellationToken) ?? throw NotFound();

    private IQueryable<Procedure> Narrow(IQueryable<Procedure> rows, ProcedureFilter filter)
    {
        var subSector = Clean(filter.SubSector);
        if (!FieldChecks.CanBeStored(subSector))
        {
            throw FieldChecks.NotSupported("subSector");
        }

        rows = rows.Where(row =>
            (filter.IsActive == null || row.IsActive == filter.IsActive)
            && (filter.Sector == null || row.Sector == filter.Sector)
            && (subSector == null || row.SubSector == subSector)
            && (filter.AssetCategoryId == null || row.AssetCategoryId == filter.AssetCategoryId)
            && (filter.WorkTypeId == null || row.WorkTypeId == filter.WorkTypeId)
            && (filter.IsPublished == null
                || context.PublishedProcedures.Any(one => one.ProcedureId == row.Id) == filter.IsPublished));
        if (string.IsNullOrWhiteSpace(filter.Search))
        {
            return rows;
        }

        var pattern = SearchPattern.Containing(filter.Search);
        return rows.Where(row =>
            EF.Functions.ILike(row.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Title.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
    }

    /// <summary>Hands the procedures over that the person sees: all of them, or only those with a published version.</summary>
    private Task<T> ReadAsync<T>(
        ActiveSession active, Func<IQueryable<Procedure>, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, (grants, token) =>
        {
            var rows = context.Procedures.AsNoTracking();
            if (AccessRules.ScopeOf(grants, Permission.ManageCategories) is { IsWholeOrganization: true })
            {
                return read(rows, token);
            }

            return AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is not null
                ? read(rows.Where(row => context.PublishedProcedures.Any(one => one.ProcedureId == row.Id)), token)
                : throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }, cancellationToken);

    private Task<T> WriteAsync<T>(
        ActiveSession active, WriteKey? key, string collection, string duplicateCode,
        Func<CancellationToken, Task<Procedure>> change, Func<Procedure, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var row = await change(token);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync(duplicateCode, token);
            return await read(row, token);
        }, cancellationToken);

    private IQueryable<ProcedureItem> Describe(IQueryable<Procedure> rows) => rows.Select(row => new ProcedureItem(
        row.Id, row.Code, row.Title, row.Description, row.Sector, row.SubSector,
        context.AssetCategories.Where(category => category.Id == row.AssetCategoryId)
            .Select(category => new ProcedureCategory(category.Id, category.Code, category.Name)).SingleOrDefault(),
        context.WorkTypes.Where(type => type.Id == row.WorkTypeId)
            .Select(type => new WorkTypeItem(type.Id, type.Key, type.Name, type.IsActive, type.Version)).SingleOrDefault(),
        row.IsActive,
        context.PublishedProcedures.Where(one => one.ProcedureId == row.Id).Max(one => (int?)one.Number),
        row.GalleryCode == null ? null : new ProcedureOrigin(row.GalleryCode, row.GalleryVersion!.Value),
        row.Version));

    private Task<ProcedureItem> ItemOfAsync(Procedure row, CancellationToken cancellationToken) =>
        FindItemAsync(context.Procedures.AsNoTracking(), row.Id, cancellationToken);

    private async Task<ProcedureItem> FindItemAsync(
        IQueryable<Procedure> rows, Guid id, CancellationToken cancellationToken) =>
        await Describe(rows.Where(row => row.Id == id)).SingleOrDefaultAsync(cancellationToken) ?? throw NotFound();

    private async Task<PublishedProcedure> FindVersionAsync(Guid id, int number, CancellationToken cancellationToken) =>
        await context.PublishedProcedures.AsNoTracking()
            .SingleOrDefaultAsync(row => row.ProcedureId == id && row.Number == number, cancellationToken)
        ?? throw NotFound();

    private async Task<Procedure> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await FindAsync(context.Procedures, id, cancellationToken);
        return row.Version == version ? row : throw new RejectedException(RejectionKind.Conflict, VersionConflict);
    }

    /// <summary>Finds a procedure that can be changed. An archived one has to be brought back first.</summary>
    private async Task<Procedure> FindOpenAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await FindAsync(id, version, cancellationToken);
        return row.IsActive ? row : throw new RejectedException(RejectionKind.Conflict, "procedure.archived");
    }

    private async Task RequireCategoryAsync(Guid? id, CancellationToken cancellationToken)
    {
        if (id is not null && !await context.AssetCategories.AnyAsync(row => row.Id == id && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("assetCategoryId");
        }
    }

    private async Task RequireTypeAsync(Guid? id, CancellationToken cancellationToken)
    {
        if (id is not null && !await context.WorkTypes.AnyAsync(row => row.Id == id && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("workTypeId");
        }
    }
}
