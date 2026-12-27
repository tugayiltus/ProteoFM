using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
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
internal sealed record SourceText(bool IsSensitive, IReadOnlyList<SourcePart> Parts);

/// <summary>Reads the text of a source as it is now. It asks for no right: see <see cref="TranslationAccess"/>.</summary>
public sealed class TranslationSources(ProteoDbContext context)
{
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
            .Select(work => new { work.Title, work.Description, work.Solution, work.WorkTypeId, work.CategoryId })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new SourceText(
                await context.IsSensitiveAsync(row.CategoryId, cancellationToken)
                    || await IsGuardedAsync(row.WorkTypeId, cancellationToken),
                [
                    isReport
                        ? SourcePart.Of(id, ("solution", row.Solution))
                        : SourcePart.Of(id, ("title", row.Title), ("description", row.Description)),
                ]);
    }

    private async Task<SourceText?> LoadCommentAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await context.Comments.Where(comment => comment.Id == id)
            .Select(comment => new { comment.WorkOrderId, comment.Text }).SingleOrDefaultAsync(cancellationToken);
        return row is not null && await LoadWorkAsync(row.WorkOrderId, isReport: false, cancellationToken) is { } work
            ? work with { Parts = [SourcePart.Of(id, ("text", row.Text))] }
            : null;
    }

    private async Task<SourceText?> LoadTemplateAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await context.WorkOrderTemplates.Where(template => template.Id == id)
            .Select(template => new { template.Name, template.Title, template.Description, template.WorkTypeId })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new SourceText(
                await IsGuardedAsync(row.WorkTypeId, cancellationToken),
                [SourcePart.Of(id, ("name", row.Name), ("title", row.Title), ("description", row.Description))]);
    }

    /// <summary>Only what a person reads. Answers and signatures belong to an inspection and are no source at all.</summary>
    private async Task<SourceText?> LoadInstructionAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await context.PublishedProcedures.Where(version => version.Id == id)
            .Select(version => new { version.Title, version.Description, version.Definition })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new SourceText(
                IsSensitive: false,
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

    /// <summary>An incident, or a type of work that a limit hides from at least one member (ADR-0054).</summary>
    private async Task<bool> IsGuardedAsync(Guid workTypeId, CancellationToken cancellationToken) =>
        await context.WorkTypes.AnyAsync(
            type => type.Id == workTypeId && type.Key == WorkType.SafetyIncident, cancellationToken)
        || await context.WorkTypeGrants.AnyAsync(
            limit => !context.WorkTypeGrants.Any(
                other => other.MembershipId == limit.MembershipId && other.WorkTypeId == workTypeId), cancellationToken);
}
