using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

/// <summary>The present answer of a field, and what stands in it.</summary>
internal sealed record PresentAnswer(InspectionAnswer Row, ProcedureAnswer? Content);

/// <summary>A piece of evidence with its file, as long as there is one.</summary>
internal sealed record PresentEvidence(InspectionEvidence Row, StoredFile? File)
{
    /// <summary>A file that nobody has looked at yet counts, as with other work. One that is refused does not.</summary>
    public bool IsUsable => Row.RemovedAt is null
        && File is { ScanState: not (FileScanState.Refused or FileScanState.Uncheckable) };
}

/// <summary>An inspection as it is filled now, held against the rules of its procedure.</summary>
/// <param name="Given">Everything that counts as an answer, also that of hidden fields.</param>
internal sealed record InspectionForm(
    CheckedProcedure Procedure, IReadOnlyList<PresentAnswer> Answers, IReadOnlyList<PresentEvidence> Evidence,
    IReadOnlyList<ProcedureAnswer> Given, ProcedureEvaluation Evaluation)
{
    public InspectionResult Result { get; } = InspectionResult.Of(Procedure, Given, Evaluation);

    public ProcedureField? Find(Guid fieldId) =>
        Procedure.Definition.Sections.SelectMany(section => section.Fields).SingleOrDefault(field => field.Id == fieldId);

    public bool IsVisible(Guid fieldId) => Evaluation.Fields.Any(field => field.FieldId == fieldId && field.IsVisible);
}

/// <summary>Reads the answers of an inspection.</summary>
public sealed class InspectionForms(ProteoDbContext context)
{
    internal async Task<InspectionForm> ReadAsync(Inspection row, CancellationToken cancellationToken)
    {
        var definition = await context.PublishedProcedures.Where(version => version.Id == row.ProcedureVersionId)
            .Select(version => version.Definition).SingleAsync(cancellationToken);
        if (!CheckedProcedure.TryCreate(ProcedureJson.Read(definition), out var procedure, out _))
        {
            throw new InvalidOperationException($"The procedure version {row.ProcedureVersionId} has faults.");
        }

        var revisions = context.InspectionAnswers.AsNoTracking().Where(answer => answer.InspectionId == row.Id);
        var present = await revisions
            .Where(answer => !revisions.Any(later => later.FieldId == answer.FieldId && later.Version > answer.Version))
            .OrderBy(answer => answer.FieldId).ToListAsync(cancellationToken);
        PresentAnswer[] answers =
        [
            .. present.Select(answer => new PresentAnswer(
                answer, answer.Content is { } content ? ProcedureJson.ReadAnswer(content) : null)),
        ];
        var evidence = await (
            from piece in context.InspectionEvidence.AsNoTracking()
            join file in context.Files.AsNoTracking() on piece.FileId equals file.Id into files
            from file in files.DefaultIfEmpty()
            where piece.InspectionId == row.Id
            orderby piece.Id
            select new PresentEvidence(piece, file)).ToListAsync(cancellationToken);
        ProcedureAnswer[] given =
        [
            .. answers.Select(answer => answer.Content).OfType<ProcedureAnswer>(),
            .. FilesOf(row, procedure, evidence),
        ];
        return new InspectionForm(procedure, answers, evidence, given, ProcedureEvaluator.Evaluate(procedure, given));
    }

    /// <summary>
    /// The newest file answers a question for a file. A signature answers one only while nothing has changed since it was
    /// given.
    /// </summary>
    private static IEnumerable<FileAnswer> FilesOf(
        Inspection row, CheckedProcedure procedure, List<PresentEvidence> evidence) =>
        from field in procedure.Definition.Sections.SelectMany(section => section.Fields).OfType<MediaField>()
        let newest = evidence.LastOrDefault(piece => piece.Row.FieldId == field.Id && piece.IsUsable
            && (field is not SignatureField || piece.Row.Covers(row)))
        where newest is not null
        select new FileAnswer(field.Id, newest.File!.Id, newest.File.ContentType, newest.File.Size);
}
