using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

/// <param name="FieldId">The field that it answers or supports.</param>
/// <param name="OriginalId">The photo that this one is an edited copy of.</param>
/// <param name="Upload">The file.</param>
public sealed record NewEvidence(Guid FieldId, Guid? OriginalId, Upload Upload);

/// <summary>Takes photos, files and signatures of an inspection.</summary>
public sealed class InspectionEvidenceService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, InspectionWriter writer,
    InspectionForms forms, FileService files, EventRecorder events, TimeProvider clock)
{
    /// <summary>The pieces of one inspection, without those that were taken away and signatures that have ended.</summary>
    private const int MostPieces = 200;

    /// <summary>All rows of one inspection, so that nobody fills the store by adding and taking away.</summary>
    private const int MostRows = 1000;

    private const string MarksField = "marks";

    public async Task<InspectionDetails> AddAsync(
        ActiveSession active, Guid id, NewEvidence evidence, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(evidence);

        // Nobody makes the server read and decode a file that it would refuse anyway.
        await access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            // Whoever repeats an upload hears that it is there, whatever happened to the inspection since.
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var row = await writer.HoldAsync(active, grants, id, token);
            await CheckAsync(row, evidence, FileService.CheckType(evidence.Upload, FilePurpose.Inspection), token);
            return true;
        }, cancellationToken);
        return await files.StoreAsync(
            active.TenantId, active.UserId, new FileService.FileOwner(FilePurpose.Inspection), evidence.Upload,
            (file, stored) => writer.FillAsync(active, id, key, location, async (row, token) =>
            {
                var form = await CheckAsync(row, evidence, file.ContentType, token);
                CheckFile(form, evidence.FieldId, file);
                var piece = new InspectionEvidence
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    InspectionId = id,
                    FieldId = evidence.FieldId,
                    FileId = file.Id,
                    OriginalId = evidence.OriginalId,
                    CreatedBy = active.UserId,
                    CreatedAt = file.CreatedAt,
                };
                context.Add(file);
                context.Add(piece);
                NoteChange(row, form, evidence.FieldId);
                events.Audit(
                    "inspection.evidence_added", Inspection.Subject, id, active.UserId, new { evidenceId = piece.Id });
            }, stored), cancellationToken);
    }

    public Task<InspectionDetails> NoteAsync(
        ActiveSession active, Guid id, Guid pieceId, InspectionEvidenceNote note, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(note);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", note.Note, Lengths.Reason);
        if (note.Marks is { } named && (named.Count is 0 or > PhotoMark.Most || named.Any(mark => mark is not { IsSound: true })))
        {
            errors[MarksField] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, pieceId, key, location, (row, form, piece) =>
        {
            if (piece.SignedAt is not null)
            {
                throw InspectionRefusals.WrongStatus();
            }

            if (piece.Version != note.Version)
            {
                throw InspectionRefusals.Outdated();
            }

            if (note.Marks is { } marks)
            {
                if (piece.OriginalId is null || piece.Marks.Count > 0)
                {
                    throw FieldChecks.NotSupported(MarksField);
                }

                piece.Marks = [.. marks];
            }

            piece.Note = string.IsNullOrWhiteSpace(note.Note) ? null : note.Note.Trim();
            NoteChange(row, form, piece.FieldId);
        }, cancellationToken);
    }

    /// <summary>
    /// The piece and its file stay. A marked copy that goes leaves its original as the answer. An original cannot go before its
    /// copies, because a marked photo without its original proves nothing.
    /// </summary>
    public Task<InspectionDetails> RemoveAsync(
        ActiveSession active, Guid id, Guid pieceId, string location, CancellationToken cancellationToken) =>
        ChangeAsync(active, id, pieceId, key: null, location, (row, form, piece) =>
        {
            if (form.Evidence.Any(copy => copy.Row.OriginalId == piece.Id && copy.Row.RemovedAt is null))
            {
                throw InspectionRefusals.OriginalInUse();
            }

            piece.RemovedAt = clock.GetUtcNow();
            piece.RemovedBy = active.UserId;
            NoteChange(row, form, piece.FieldId);
            events.Audit(
                "inspection.evidence_removed", Inspection.Subject, id, active.UserId, new { evidenceId = pieceId });
        }, cancellationToken);

    /// <summary>Binds the picture of a signature to the answers as the person has seen them. That happens once.</summary>
    public Task<InspectionDetails> SignAsync(
        ActiveSession active, Guid id, Guid pieceId, InspectionDeclaration declaration, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("role", declaration.Role, Lengths.Name);
        errors.CheckText("declaration", declaration.Declaration, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, pieceId, key, location, (row, form, piece) =>
        {
            if (form.Find(piece.FieldId) is not SignatureField)
            {
                throw InspectionRefusals.NotFound();
            }

            if (piece.SignedAt is not null)
            {
                throw InspectionRefusals.WrongStatus();
            }

            if (declaration.AnswersVersion != row.AnswersVersion)
            {
                throw InspectionRefusals.Outdated();
            }

            // The signature would not count, so the person first takes that evidence away.
            if (form.FieldsWithRefusedEvidence is { Count: > 0 } refused)
            {
                throw InspectionRefusals.EvidenceNotClean(refused, AnswerFault.FileRefused);
            }

            piece.SignerRole = declaration.Role.Trim();
            piece.Declaration = declaration.Declaration.Trim();
            piece.SignedAnswersVersion = declaration.AnswersVersion;
            piece.SignedAt = clock.GetUtcNow();
            events.Audit("inspection.signed", Inspection.Subject, id, active.UserId, new { evidenceId = pieceId });
        }, cancellationToken);
    }

    /// <summary>A signature is about the answers and no part of them, so two people can sign the same state.</summary>
    private static void NoteChange(Inspection row, InspectionForm form, Guid fieldId)
    {
        if (form.Find(fieldId) is not SignatureField)
        {
            row.AnswersVersion++;
        }
    }

    /// <summary>A question for a file says which files it takes. The size is the one that is stored.</summary>
    private static void CheckFile(InspectionForm form, Guid fieldId, StoredFile file)
    {
        if (form.Find(fieldId) is not MediaField)
        {
            return;
        }

        var answer = new FileAnswer(fieldId, file.Id, file.ContentType, file.Size);
        var others = form.Given.Where(given => given.FieldId != fieldId || given is NotApplicableAnswer);
        if (ProcedureEvaluator.Evaluate(form.Procedure, [.. others, answer])
            .Fields.Single(field => field.FieldId == fieldId).Fault is { } fault)
        {
            throw InspectionRefusals.WrongAnswer(fault);
        }
    }

    private async Task<InspectionForm> CheckAsync(
        Inspection row, NewEvidence evidence, string contentType, CancellationToken cancellationToken)
    {
        var form = await forms.ReadAsync(row, cancellationToken);
        if (form.Find(evidence.FieldId) is null or PictureField)
        {
            throw InspectionRefusals.NotFound();
        }

        if (!form.IsVisible(evidence.FieldId))
        {
            throw InspectionRefusals.HiddenField();
        }

        if (evidence.OriginalId is { } originalId
            && !(FileKinds.IsImage(contentType) && form.Evidence.Any(piece => piece.Row.Id == originalId
                && piece.Row.FieldId == evidence.FieldId && piece.Row.OriginalId is null && piece.IsUsable
                && FileKinds.IsImage(piece.File!.ContentType))))
        {
            throw FieldChecks.NotSupported("originalId");
        }

        var present = form.Evidence.Count(piece => piece.Row.RemovedAt is null
            && (piece.Row.SignedAt is null || piece.Row.Covers(row)));
        if (present >= MostPieces || form.Evidence.Count >= MostRows)
        {
            throw InspectionRefusals.TooManyFiles();
        }

        return form;
    }

    private Task<InspectionDetails> ChangeAsync(
        ActiveSession active, Guid id, Guid pieceId, WriteKey? key, string location,
        Action<Inspection, InspectionForm, InspectionEvidence> change, CancellationToken cancellationToken) =>
        writer.FillAsync(active, id, key, location, async (row, token) =>
        {
            var form = await forms.ReadAsync(row, token);
            var piece = form.Evidence.SingleOrDefault(piece => piece.Row.Id == pieceId)?.Row;
            if (piece is not { RemovedAt: null } || !form.IsVisible(piece.FieldId))
            {
                throw InspectionRefusals.NotFound();
            }

            context.Attach(piece);
            change(row, form, piece);
            piece.Version++;
        }, cancellationToken);
}
