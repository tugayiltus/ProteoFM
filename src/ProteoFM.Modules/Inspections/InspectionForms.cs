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
    /// <summary>A file that nobody has looked at yet counts until the hand-in. One that is refused does not.</summary>
    public bool IsUsable => Row.RemovedAt is null
        && File is { ScanState: not (FileScanState.Refused or FileScanState.Uncheckable) };

    /// <summary>The scan can still refuse it.</summary>
    public bool IsWaiting => IsUsable && File is { ScanState: not FileScanState.Clean };

    /// <summary>It stands there without a file that anybody can open.</summary>
    public bool IsRefused => Row.RemovedAt is null && !IsUsable;

    /// <summary>Only a file that the scan let through was a reason to take the form.</summary>
    public bool CountsIn(Inspection inspection) =>
        IsUsable && (inspection.Status != InspectionStatus.HandedIn || !IsWaiting);
}

/// <summary>An inspection as it is filled now, held against the rules of its procedure.</summary>
/// <param name="Given">Everything that counts as an answer, also that of hidden fields.</param>
/// <param name="SignaturesCount">False while refused evidence stands at a visible question that a signature would cover.</param>
internal sealed record InspectionForm(
    CheckedProcedure Procedure, IReadOnlyList<PresentAnswer> Answers, IReadOnlyList<PresentEvidence> Evidence,
    IReadOnlyList<ProcedureAnswer> Given, ProcedureEvaluation Evaluation, bool SignaturesCount)
{
    public InspectionResult Result => InspectionResult.Of(Procedure, Given, Evaluation);

    public ProcedureField? Find(Guid fieldId) =>
        Procedure.Definition.Sections.SelectMany(section => section.Fields).SingleOrDefault(field => field.Id == fieldId);

    public bool IsVisible(Guid fieldId) => Evaluation.Fields.Any(field => field.FieldId == fieldId && field.IsVisible);

    /// <summary>The visible questions with refused evidence that nobody has taken away. A signature is no evidence here.</summary>
    public IReadOnlyCollection<Guid> FieldsWithRefusedEvidence =>
        FieldsOf(piece => piece.IsRefused && Find(piece.Row.FieldId) is not SignatureField);

    /// <summary>The visible questions whose evidence or present signature the scan can still refuse.</summary>
    public IReadOnlyCollection<Guid> FieldsWithWaitingEvidence(Inspection inspection) => FieldsOf(
        piece => piece.IsWaiting && (Find(piece.Row.FieldId) is not SignatureField || piece.Row.Covers(inspection)));

    /// <summary>
    /// A signature ends with the next change of the answers, and also when the scan refuses evidence that it covered.
    /// </summary>
    public bool IsSigned(PresentEvidence piece, Inspection inspection) =>
        SignaturesCount && piece.CountsIn(inspection) && piece.Row.Covers(inspection);

    /// <summary>The newest marked copy stands for its photo, and the original when no copy counts.</summary>
    public bool IsShown(PresentEvidence piece, Inspection inspection)
    {
        if (Find(piece.Row.FieldId) is SignatureField)
        {
            return IsSigned(piece, inspection);
        }

        var originalId = piece.Row.OriginalId ?? piece.Row.Id;
        var counting = Evidence.Where(other => other.CountsIn(inspection)).ToList();
        var shown = counting.LastOrDefault(other => other.Row.OriginalId == originalId)
            ?? counting.SingleOrDefault(other => other.Row.Id == originalId);
        return shown?.Row.Id == piece.Row.Id;
    }

    /// <summary>The server decides it, so nobody can call a marked photo an original.</summary>
    public EvidenceCategory CategoryOf(PresentEvidence piece) => (Find(piece.Row.FieldId), piece.File) switch
    {
        (SignatureField, _) => EvidenceCategory.Signature,
        _ when piece.Row.OriginalId is not null => EvidenceCategory.MarkedPhoto,
        (SoundField, _) => EvidenceCategory.Sound,
        (PhotoField, _) => EvidenceCategory.Photo,
        (_, { } file) when FileKinds.IsImage(file.ContentType) => EvidenceCategory.Photo,
        _ => EvidenceCategory.File,
    };

    private Guid[] FieldsOf(Func<PresentEvidence, bool> isMeant) =>
        [.. Evidence.Where(isMeant).Select(piece => piece.Row.FieldId).Distinct().Where(IsVisible)];
}

/// <summary>Reads the answers of an inspection.</summary>
public sealed class InspectionForms(ProteoDbContext context)
{
    internal async Task<InspectionForm> ReadAsync(Inspection row, CancellationToken cancellationToken)
    {
        var procedure = await ReadProcedureAsync(row.ProcedureVersionId, cancellationToken);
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
        return Compose(row, procedure, answers, evidence);
    }

    /// <summary>Reads many at once, with the same number of queries for any number of them.</summary>
    internal async Task<IReadOnlyDictionary<Guid, InspectionForm>> ReadAsync(
        IReadOnlyCollection<Inspection> rows, CancellationToken cancellationToken)
    {
        var versionIds = rows.Select(row => row.ProcedureVersionId).Distinct().ToList();
        var definitions = await context.PublishedProcedures.Where(version => versionIds.Contains(version.Id))
            .Select(version => new { version.Id, version.Definition }).ToListAsync(cancellationToken);
        var procedures = definitions.ToDictionary(
            version => version.Id,
            version => CheckedProcedure.TryCreate(ProcedureJson.Read(version.Definition), out var procedure, out _)
                ? procedure
                : throw new InvalidOperationException($"The procedure version {version.Id} has faults."));

        var ids = rows.Select(row => row.Id).ToList();
        var revisions = context.InspectionAnswers.AsNoTracking().Where(answer => ids.Contains(answer.InspectionId));
        var answers = (await revisions
            .Where(answer => !revisions.Any(later => later.InspectionId == answer.InspectionId
                && later.FieldId == answer.FieldId && later.Version > answer.Version))
            .OrderBy(answer => answer.FieldId).ToListAsync(cancellationToken))
            .ToLookup(
                answer => answer.InspectionId,
                answer => new PresentAnswer(
                    answer, answer.Content is { } content ? ProcedureJson.ReadAnswer(content) : null));
        var evidence = (await (
            from piece in context.InspectionEvidence.AsNoTracking()
            join file in context.Files.AsNoTracking() on piece.FileId equals file.Id into files
            from file in files.DefaultIfEmpty()
            where ids.Contains(piece.InspectionId)
            orderby piece.Id
            select new PresentEvidence(piece, file)).ToListAsync(cancellationToken))
            .ToLookup(piece => piece.Row.InspectionId);
        return rows.ToDictionary(
            row => row.Id,
            row => Compose(row, procedures[row.ProcedureVersionId], [.. answers[row.Id]], [.. evidence[row.Id]]));
    }

    private static InspectionForm Compose(
        Inspection row, CheckedProcedure procedure, PresentAnswer[] answers, List<PresentEvidence> evidence)
    {
        ProcedureAnswer[] given =
        [
            .. answers.Select(answer => answer.Content).OfType<ProcedureAnswer>(),
            .. FilesOf<MediaField>(procedure, evidence, (field, piece) => field is not SignatureField && piece.CountsIn(row)),
        ];
        var form = new InspectionForm(procedure, answers, evidence, given, ProcedureEvaluator.Evaluate(procedure, given), false);

        // A signature can show further questions, so whether it counts is known only with its answer in place.
        given =
        [
            .. given,
            .. FilesOf<SignatureField>(procedure, evidence, (_, piece) => piece.CountsIn(row) && piece.Row.Covers(row)),
        ];
        var signed = form with
        {
            Given = given,
            Evaluation = ProcedureEvaluator.Evaluate(procedure, given),
            SignaturesCount = true,
        };
        return signed.FieldsWithRefusedEvidence.Count == 0 ? signed : form;
    }

    /// <summary>Whether a form of this version would have a score when nobody answers it.</summary>
    internal async Task<bool> HasScoreAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var procedure = await ReadProcedureAsync(versionId, cancellationToken);
        return InspectionResult.Of(procedure, [], ProcedureEvaluator.Evaluate(procedure, [])).Score is not null;
    }

    internal async Task<CheckedProcedure> ReadProcedureAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var definition = await context.PublishedProcedures.Where(version => version.Id == versionId)
            .Select(version => version.Definition).SingleAsync(cancellationToken);
        return CheckedProcedure.TryCreate(ProcedureJson.Read(definition), out var procedure, out _)
            ? procedure
            : throw new InvalidOperationException($"The procedure version {versionId} has faults.");
    }

    /// <summary>The newest file that counts answers the question.</summary>
    private static IEnumerable<FileAnswer> FilesOf<TField>(
        CheckedProcedure procedure, List<PresentEvidence> evidence, Func<TField, PresentEvidence, bool> counts)
        where TField : MediaField =>
        from field in procedure.Definition.Sections.SelectMany(section => section.Fields).OfType<TField>()
        let newest = evidence.LastOrDefault(piece => piece.Row.FieldId == field.Id && counts(field, piece))
        where newest is not null
        select new FileAnswer(field.Id, newest.File!.Id, newest.File.ContentType, newest.File.Size);
}
