using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Translations;

/// <param name="PartId">The section or field of a procedure, or the source itself.</param>
/// <param name="Texts">The fields that have a text, by their name.</param>
/// <param name="Hash">Changes with every change of a text. It is the version of the source.</param>
internal sealed record SourcePart(Guid PartId, IReadOnlyDictionary<string, string> Texts, byte[] Hash)
{
    public static SourcePart Of(Guid partId, params (string Name, string? Text)[] fields)
    {
        var texts = new SortedDictionary<string, string>(
            fields.Where(field => !string.IsNullOrWhiteSpace(field.Text)).ToDictionary(field => field.Name, field => field.Text!),
            StringComparer.Ordinal);
        return new SourcePart(partId, texts, SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(texts)));
    }
}

/// <param name="IsSensitive">Whether the texts need a permission before they leave the installation.</param>
/// <param name="Parts">Those with at least one text.</param>
/// <param name="WorkOrderId">The work that the text belongs to, if there is one.</param>
/// <param name="AuthorId">Who wrote it, when another person can write the same text again.</param>
internal sealed record SourceText(
    bool IsSensitive, IReadOnlyList<SourcePart> Parts, Guid? WorkOrderId = null, Guid? AuthorId = null);

/// <summary>
/// Reads the text of a source as it is now. It asks for no right: see <see cref="TranslationAccess"/>. A text counts as
/// sensitive unless every category and kind of work around it is known to be open.
/// </summary>
public sealed class TranslationSources(ProteoDbContext context)
{
    /// <summary>Not an incident, and not hidden from a member by a limit (ADR-0054).</summary>
    internal IQueryable<Guid> OpenTypes => context.WorkTypes
        .Where(type => type.Key != WorkType.SafetyIncident && !context.WorkTypeGrants.Any(
            limit => !context.WorkTypeGrants.Any(
                other => other.MembershipId == limit.MembershipId && other.WorkTypeId == type.Id)))
        .Select(type => type.Id);

    private IQueryable<Guid> OpenCategories =>
        context.RequestCategories.Where(category => !category.IsSensitive).Select(category => category.Id);

    /// <summary>Kinds whose translation counts only after a person approved it. Permit texts belong here too.</summary>
    internal static bool NeedsApproval(TranslationKind kind) => kind is TranslationKind.Instruction;

    /// <returns>Null when the source is gone.</returns>
    internal async Task<SourceText?> LoadAsync(TranslationKind kind, Guid id, CancellationToken cancellationToken)
    {
        var source = kind switch
        {
            TranslationKind.Work => await LoadWorkAsync(id, isReport: false, cancellationToken),
            TranslationKind.Report => await LoadWorkAsync(id, isReport: true, cancellationToken),
            TranslationKind.Comment => await LoadCommentAsync(id, cancellationToken),
            TranslationKind.Template => await LoadTemplateAsync(id, cancellationToken),
            TranslationKind.Instruction => await LoadInstructionAsync(id, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind has no text of its own."),
        };
        return source is null ? null : source with { Parts = [.. source.Parts.Where(part => part.Texts.Count > 0)] };
    }

    private async Task<SourceText?> LoadWorkAsync(Guid id, bool isReport, CancellationToken cancellationToken)
    {
        var row = await context.WorkOrders.Where(work => work.Id == id)
            .Select(work => new { work.Title, work.Description, work.Solution, work.CreatedBy, work.SubmittedBy })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new SourceText(
                await IsAnySensitiveAsync(context.WorkOrders.Where(work => work.Id == id), cancellationToken),
                [
                    isReport
                        ? SourcePart.Of(id, ("solution", row.Solution))
                        : SourcePart.Of(id, ("title", row.Title), ("description", row.Description)),
                ],
                id,
                isReport ? row.SubmittedBy : row.CreatedBy);
    }

    private async Task<SourceText?> LoadCommentAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await context.Comments.Where(comment => comment.Id == id)
            .Select(comment => new { comment.WorkOrderId, comment.Text }).SingleOrDefaultAsync(cancellationToken);
        return row is not null && await LoadWorkAsync(row.WorkOrderId, isReport: false, cancellationToken) is { } work
            ? work with { Parts = [SourcePart.Of(id, ("text", row.Text))], AuthorId = null }
            : null;
    }

    /// <summary>The work that was opened from a template has the same words.</summary>
    private async Task<SourceText?> LoadTemplateAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await context.WorkOrderTemplates.Where(template => template.Id == id)
            .Select(template => new { template.Name, template.Title, template.Description })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new SourceText(
                await context.WorkOrderTemplates.AnyAsync(
                    template => template.Id == id && !OpenTypes.Contains(template.WorkTypeId), cancellationToken)
                    || await IsAnySensitiveAsync(context.WorkOrders.Where(work => work.TemplateId == id), cancellationToken),
                [SourcePart.Of(id, ("name", row.Name), ("title", row.Title), ("description", row.Description))]);
    }

    /// <summary>Only what a person reads. Answers and signatures belong to an inspection and are no source at all.</summary>
    private async Task<SourceText?> LoadInstructionAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await context.PublishedProcedures.Where(version => version.Id == id)
            .Select(version => new { version.Title, version.Description, version.Definition, version.ProcedureId })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new SourceText(
                await IsProcedureSensitiveAsync(row.ProcedureId, cancellationToken),
                [
                    SourcePart.Of(id, ("title", row.Title), ("description", row.Description)),
                    .. ProcedureJson.Read(row.Definition).Sections.SelectMany(section => section.Fields.Select(PartOf)
                        .Prepend(SourcePart.Of(section.Id, ("title", section.Title)))),
                ]);
    }

    private static SourcePart PartOf(ProcedureField field) => SourcePart.Of(
        field.Id,
        [
            ("label", field.Label), ("instructions", field.Instructions), ("note", field.Note),
            .. field is ChoiceField choice
                ? choice.Options.Select(option => ($"option.{option.Id}", (string?)option.Label))
                : [],
        ]);

    /// <summary>
    /// One sensitive use is enough, of any version of the procedure. A program and an inspection without work have neither a
    /// category nor a kind of work, so they decide nothing.
    /// </summary>
    internal async Task<bool> IsProcedureSensitiveAsync(Guid id, CancellationToken cancellationToken)
    {
        // A procedure also takes part in the work of every procedure that names it as its last control.
        var users = await context.Database.SqlQuery<Guid>(
            $"""
            WITH RECURSIVE users (id) AS (
                SELECT {id}
                UNION
                SELECT version.procedure_id FROM org.procedure_versions version
                JOIN users ON version.definition ->> 'lastControlProcedureId' = users.id::text)
            SELECT id AS "Value" FROM users
            """).ToListAsync(cancellationToken);
        var versions = context.PublishedProcedures.Where(version => users.Contains(version.ProcedureId))
            .Select(version => version.Id);
        return await context.Procedures.AnyAsync(
                procedure => users.Contains(procedure.Id) && procedure.WorkTypeId != null
                    && !OpenTypes.Contains(procedure.WorkTypeId.Value), cancellationToken)
            || await context.WorkOrderTemplates.AnyAsync(
                template => users.Contains(template.ProcedureId!.Value) && !OpenTypes.Contains(template.WorkTypeId),
                cancellationToken)
            || await context.MaintenancePlanRevisions.AnyAsync(
                revision => users.Contains(revision.ProcedureId!.Value)
                    && (!OpenTypes.Contains(revision.WorkTypeId) || !OpenCategories.Contains(revision.CategoryId)),
                cancellationToken)
            || await IsAnySensitiveAsync(
                context.WorkOrders.Where(work => versions.Contains(work.ProcedureVersionId!.Value)
                    || context.LastControls.Any(
                        control => control.WorkOrderId == work.Id && versions.Contains(control.ProcedureVersionId))
                    || context.Inspections.Any(
                        inspection => inspection.WorkOrderId == work.Id
                            && versions.Contains(inspection.ProcedureVersionId))),
                cancellationToken);
    }

    /// <summary>Text without a type hides nothing.</summary>
    internal async Task<bool> IsOpenTypeAsync(Guid? typeId, CancellationToken cancellationToken) =>
        typeId is null || await OpenTypes.AnyAsync(id => id == typeId, cancellationToken);

    internal Task<bool> IsAnySensitiveAsync(
        IQueryable<MaintenancePlanRevision> revisions, CancellationToken cancellationToken) =>
        revisions.AnyAsync(
            revision => !OpenTypes.Contains(revision.WorkTypeId) || !OpenCategories.Contains(revision.CategoryId),
            cancellationToken);

    internal Task<bool> IsAnySensitiveAsync(IQueryable<WorkOrder> works, CancellationToken cancellationToken) =>
        works.AnyAsync(
            work => !OpenTypes.Contains(work.WorkTypeId)
                || (work.CategoryId != null && !OpenCategories.Contains(work.CategoryId.Value)),
            cancellationToken);
}
