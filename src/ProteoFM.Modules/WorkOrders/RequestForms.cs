using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What a person entered in one field, with the words that stood in the form at that time.</summary>
/// <param name="FieldId">The field.</param>
/// <param name="Section">The title of the section.</param>
/// <param name="Label">The question.</param>
/// <param name="Unit">The unit of a number.</param>
/// <param name="Text">The answer to a text or a barcode.</param>
/// <param name="Number">The answer to a number or a score.</param>
/// <param name="Yes">The answer to a checkbox or yes/no.</param>
/// <param name="Options">The labels of the chosen options.</param>
/// <param name="Date">The answer to a date.</param>
/// <param name="Latitude">The answer to a place, in degrees.</param>
/// <param name="Longitude">The answer to a place, in degrees.</param>
/// <param name="File">The answer to a photo, a signature or a file.</param>
public sealed record AnsweredField(
    Guid FieldId, string Section, string Label, string? Unit, string? Text, decimal? Number, bool? Yes,
    IReadOnlyList<string>? Options, DateOnly? Date, decimal? Latitude, decimal? Longitude, PortalFile? File);

/// <summary>The form of a request as it was sent. A later version of the service changes nothing here.</summary>
/// <param name="DefinitionId">The service.</param>
/// <param name="Number">The version of the service.</param>
/// <param name="Title">The title of that version.</param>
/// <param name="Fields">The answered fields, in the order of the form.</param>
public sealed record RequestForm(Guid DefinitionId, int Number, string Title, IReadOnlyList<AnsweredField> Fields);

/// <summary>Knows which services are open to whom, and holds the answers of a request against the fields of its service.</summary>
public sealed class RequestForms(ProteoDbContext context, TimeProvider clock)
{
    /// <summary>
    /// The services that a person can ask for now: active, published, in a category that takes requests, and open in one of
    /// these facilities for one of the departments of the person.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="facilityIds">The facilities, or null for all of the organization.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    internal async Task<IQueryable<RequestDefinition>> OpenToAsync(
        Guid userId, IReadOnlyList<Guid>? facilityIds, CancellationToken cancellationToken)
    {
        var departments = await DepartmentsOf(userId).ToListAsync(cancellationToken);
        var isEverywhere = facilityIds is null;
        var facilities = facilityIds?.ToList() ?? [];
        var teams = context.HandlingTeams().Where(link => isEverywhere || facilities.Contains(link.FacilityId));
        return context.RequestDefinitions.AsNoTracking().Where(row => row.IsActive
            && context.RequestDefinitionVersions.Any(version => version.DefinitionId == row.Id)
            && (isEverywhere || row.FacilityIds.Count == 0 || row.FacilityIds.Any(id => facilities.Contains(id)))
            && (row.DepartmentIds.Count == 0 || row.DepartmentIds.Any(id => departments.Contains(id)))
            && context.RequestCategories.Any(category => category.Id == row.CategoryId && category.IsActive
                && (!category.IsSensitive || teams.Any(link => link.CategoryId == category.Id
                    && (row.FacilityIds.Count == 0 || row.FacilityIds.Contains(link.FacilityId))))));
    }

    /// <summary>The active departments of a person.</summary>
    internal IQueryable<Guid> DepartmentsOf(Guid userId) => context.DepartmentMembers
        .Where(row => context.Memberships.Any(member => member.Id == row.MembershipId && member.UserId == userId)
            && context.Departments.Any(department => department.Id == row.DepartmentId && department.IsActive))
        .Select(row => row.DepartmentId);

    /// <summary>The newest version of each of these services.</summary>
    internal IQueryable<RequestDefinitionVersion> NewestOf(IQueryable<RequestDefinition> definitions) =>
        context.RequestDefinitionVersions.AsNoTracking().Where(row =>
            definitions.Any(definition => definition.Id == row.DefinitionId)
            && !context.RequestDefinitionVersions.Any(
                later => later.DefinitionId == row.DefinitionId && later.Number > row.Number));

    /// <summary>Checks the form of a new request. Returns null for a request without one.</summary>
    /// <param name="userId">The person who asks.</param>
    /// <param name="request">The request. Its facility is one where the person may ask.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    internal async Task<CheckedForm?> CheckAsync(Guid userId, NewRequest request, CancellationToken cancellationToken)
    {
        var open = await OpenToAsync(userId, [request.FacilityId], cancellationToken);
        if (request.DefinitionVersionId is not { } versionId)
        {
            if (request.Answers is { Count: > 0 })
            {
                throw FieldChecks.NotSupported("answers");
            }

            return await open.AnyAsync(row => row.CategoryId == request.CategoryId, cancellationToken)
                ? throw new RejectedException(RejectionKind.Conflict, "request_definition.required")
                : null;
        }

        var version = await context.RequestDefinitionVersions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == versionId, cancellationToken)
            ?? throw WorkOrderRefusals.WrongTarget("definitionVersionId");
        var categoryId = await open.Where(row => row.Id == version.DefinitionId).Select(row => (Guid?)row.CategoryId)
            .SingleOrDefaultAsync(cancellationToken) ?? throw WorkOrderRefusals.WrongTarget("definitionVersionId");
        if (await context.RequestDefinitionVersions.AnyAsync(
            row => row.DefinitionId == version.DefinitionId && row.Number > version.Number, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "request_definition.changed");
        }

        if (categoryId != request.CategoryId)
        {
            throw WorkOrderRefusals.WrongTarget("categoryId");
        }

        var form = ReadForm(version.Definition);
        var answers = request.Answers ?? [];
        var files = await FindFilesAsync(userId, answers, cancellationToken);
        RequestAnswers.Require(form, RequestAnswers.Convert(
            form, answers,
            (field, id) => id == Guid.Empty ? new FileAnswer(field.Id, id, string.Empty, 0)
                : files.TryGetValue(id, out var file) ? new FileAnswer(field.Id, id, file.ContentType, file.Size) : null));
        return new CheckedForm(
            version.DefinitionId, versionId, [.. answers.Where(answer => !RequestAnswers.IsEmpty(answer))], [.. files.Keys]);
    }

    /// <summary>Notes the answers of a new request. They are saved together with it.</summary>
    internal void Add(WorkOrder request, CheckedForm form) => context.Add(new RequestAnswerSet
    {
        TenantId = request.TenantId,
        WorkOrderId = request.Id,
        DefinitionVersionId = form.VersionId,
        Answers = RequestAnswers.Write(form.Answers),
        CreatedAt = clock.GetUtcNow(),
    });

    /// <summary>
    /// Ties the files of the answers to the request, after it was saved and in the same transaction. A file that another
    /// request took at the same moment is refused.
    /// </summary>
    internal async Task TieFilesAsync(WorkOrder request, CheckedForm form, CancellationToken cancellationToken)
    {
        if (form.FileIds.Count == 0)
        {
            return;
        }

        var tied = await context.UnusedAnswerFilesOf(request.CreatedBy).Where(row => form.FileIds.Contains(row.Id)).ExecuteUpdateAsync(
            row => row.SetProperty(file => file.Purpose, FilePurpose.Request)
                .SetProperty(file => file.WorkOrderId, request.Id), cancellationToken);
        if (tied != form.FileIds.Count)
        {
            throw FieldChecks.NotSupported("answers");
        }
    }

    /// <summary>The form of a request with the words of its own version, or null when it was sent without one.</summary>
    internal async Task<RequestForm?> ReadAsync(
        Guid workOrderId, IReadOnlyList<PortalFile> files, CancellationToken cancellationToken)
    {
        var found = await context.RequestAnswerSets.AsNoTracking().Where(row => row.WorkOrderId == workOrderId)
            .Join(context.RequestDefinitionVersions, row => row.DefinitionVersionId, version => version.Id,
                (row, version) => new { row.Answers, Version = version })
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }

        var answers = RequestAnswers.Read(found.Answers).ToDictionary(answer => answer.FieldId);
        var filesById = files.ToDictionary(file => file.Id);
        var definition = ProcedureJson.Read(found.Version.Definition);
        return new RequestForm(found.Version.DefinitionId, found.Version.Number, found.Version.Title,
        [
            .. definition.Sections.SelectMany(section => section.Fields
                .Where(field => answers.ContainsKey(field.Id))
                .Select(field => Describe(section.Title, field, answers[field.Id], filesById))),
        ]);
    }

    internal static CheckedProcedure ReadForm(string definition) =>
        CheckedProcedure.TryCreate(ProcedureJson.Read(definition), out var form, out _)
            ? form
            : throw new InvalidOperationException("A published form has faults.");

    private static AnsweredField Describe(
        string section, ProcedureField field, RequestAnswer answer, Dictionary<Guid, PortalFile> files) => new(
        field.Id, section, field.Label, (field as NumberField)?.Unit, answer.Text, answer.Number, answer.Yes,
        answer.OptionIds is { } chosen && field is ChoiceField choice
            ? [.. choice.Options.Where(option => chosen.Contains(option.Id)).Select(option => option.Label)]
            : null,
        answer.Date, answer.Latitude, answer.Longitude,
        answer.FileId is { } fileId ? files.GetValueOrDefault(fileId) : null);

    /// <summary>
    /// Only a file of the person that belongs to nothing yet, and that the scanner has not refused. A waiting one is taken,
    /// because nobody can open it before the scan. The same file in two fields is refused by the count of its uses.
    /// </summary>
    private async Task<Dictionary<Guid, StoredFile>> FindFilesAsync(
        Guid userId, IReadOnlyList<RequestAnswer> answers, CancellationToken cancellationToken)
    {
        var ids = answers.Where(answer => answer.FileId is { } id && id != Guid.Empty)
            .GroupBy(answer => answer.FileId!.Value).Where(group => group.Count() == 1).Select(group => group.Key).ToList();
        return ids.Count == 0
            ? []
            : await context.UnusedAnswerFilesOf(userId).AsNoTracking()
                .Where(row => ids.Contains(row.Id) && row.ScanState != FileScanState.Refused
                    && row.ScanState != FileScanState.Uncheckable)
                .ToDictionaryAsync(row => row.Id, cancellationToken);
    }

    /// <summary>A form that fits its version.</summary>
    /// <param name="DefinitionId">The service.</param>
    /// <param name="VersionId">The version.</param>
    /// <param name="Answers">The answers with something in them.</param>
    /// <param name="FileIds">The files of the answers.</param>
    internal sealed record CheckedForm(
        Guid DefinitionId, Guid VersionId, IReadOnlyList<RequestAnswer> Answers, IReadOnlyList<Guid> FileIds);
}
