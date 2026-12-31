using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Translations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assistance;

/// <summary>What a source says by itself, before a server or a person adds anything.</summary>
/// <param name="MainField">The part of the source that holds its words.</param>
/// <param name="IsAssetDecided">True when the source names the asset, or the person did.</param>
/// <param name="IsOriginOpen">False when the source comes from sensitive work.</param>
internal sealed record SourceDraft(
    Guid FacilityId, string Text, int Version, string Language, string MainField, List<SuggestedField> Fields,
    bool IsAssetDecided, bool IsOriginOpen)
{
    public Guid? TranscriptId { get; init; }

    public Guid? FileId { get; init; }

    public Guid? FindingId { get; init; }

    public Guid? AlarmId { get; init; }
}

/// <summary>Reads the sources of suggestions, and ties them to the work that a person approved.</summary>
public sealed class SuggestionSources(
    ProteoDbContext context, TranscriptService transcripts, FindingReader findings, CorrectiveWork corrective,
    MeasurementReader measurements, MeterSettlement settlement, TranslationSources sensitivity, PlaceRules places)
{
    /// <summary>A first line is a title that somebody should look at.</summary>
    private const double Guess = 0.5;

    private const int RunningAlarm = 1;
    private const int EndedAlarm = 2;

    /// <summary>Reads the source with the rights of the person, and holds what must not change meanwhile.</summary>
    internal Task<SourceDraft> ReadAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, NewSuggestion request,
        CancellationToken cancellationToken) => request.Kind switch
        {
            SuggestionKind.Text => ReadTextAsync(grants, request, cancellationToken),
            SuggestionKind.Recording => ReadRecordingAsync(active, grants, request, cancellationToken),
            SuggestionKind.Picture => ReadPictureAsync(active, grants, request, cancellationToken),
            SuggestionKind.Finding => ReadFindingAsync(active, grants, request, cancellationToken),
            SuggestionKind.Measurement => ReadAlarmAsync(active, grants, request, cancellationToken),
            _ => throw FieldChecks.NotSupported("kind"),
        };

    /// <summary>The work that there already is for the same matter.</summary>
    internal async Task<Guid?> FindWorkAsync(
        Guid? transcriptId, Guid? findingId, Guid? alarmId, CancellationToken cancellationToken)
    {
        if (transcriptId is not null)
        {
            return await context.Transcripts.Where(row => row.Id == transcriptId).Select(row => row.WorkOrderId)
                .SingleOrDefaultAsync(cancellationToken);
        }

        if (findingId is not null)
        {
            return await context.Findings.Where(row => row.Id == findingId).Select(row => row.CorrectiveWorkOrderId)
                .SingleOrDefaultAsync(cancellationToken);
        }

        return alarmId is null
            ? null
            : await context.MeasurementAlarms.Where(row => row.Id == alarmId).Select(row => row.WorkOrderId)
                .SingleOrDefaultAsync(cancellationToken)
                ?? await context.SuggestionDecisions
                    .Where(decision => decision.IsApproved && context.Suggestions.Any(
                        row => row.Id == decision.SuggestionId && row.AlarmId == alarmId))
                    .OrderBy(decision => decision.DecidedAt).Select(decision => decision.WorkOrderId)
                    .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Holds the source until the transaction ends, so that two approvals of one matter come one after the other. It comes
    /// before the lock of the suggestion.
    /// </summary>
    internal async Task HoldAsync(Suggestion row, CancellationToken cancellationToken)
    {
        if (row.TranscriptId is { } transcriptId)
        {
            await context.LockTranscriptAsync(transcriptId, cancellationToken);
        }

        if (row.FindingId is { } findingId)
        {
            await context.HoldCleaningProgramAsync(findingId, cancellationToken);
            await context.LockFindingAsync(findingId, cancellationToken);
        }

        if (row.AlarmId is { } alarmId)
        {
            var lockName = $"suggestion-alarm:{alarmId}";
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockName}, 0))", cancellationToken);
        }
    }

    /// <summary>Tells whether the source still says what the person decided about.</summary>
    internal async Task<bool> IsCurrentAsync(Suggestion row, CancellationToken cancellationToken) => row.Kind switch
    {
        SuggestionKind.Recording => await context.Transcripts.AnyAsync(
            source => source.Id == row.TranscriptId && source.Version == row.SourceVersion && source.WorkOrderId == null,
            cancellationToken),
        SuggestionKind.Finding => await context.Findings.AnyAsync(
            source => source.Id == row.FindingId && source.Version == row.SourceVersion, cancellationToken),
        SuggestionKind.Measurement => await context.MeasurementAlarms.AnyAsync(
            source => source.Id == row.AlarmId && (source.EndedAt == null) == (row.SourceVersion == RunningAlarm),
            cancellationToken),
        _ => true,
    };

    /// <summary>Refuses a finding that needs no work any more. The caller holds it.</summary>
    internal async Task RequireReadyAsync(Suggestion row, CancellationToken cancellationToken)
    {
        if (row.FindingId is { } findingId)
        {
            await corrective.RequireReadyAsync(
                await context.Findings.SingleAsync(finding => finding.Id == findingId, cancellationToken), cancellationToken);
        }
    }

    /// <summary>Tells the source about its work. The caller holds the source and saves.</summary>
    internal async Task TieAsync(Suggestion row, Guid workOrderId, Guid userId, CancellationToken cancellationToken)
    {
        if (row.TranscriptId is { } transcriptId)
        {
            var transcript = await context.Transcripts.SingleAsync(source => source.Id == transcriptId, cancellationToken);
            transcript.WorkOrderId = workOrderId;
            transcript.Version++;
        }

        if (row.FileId is { } fileId)
        {
            // It shows what was reported. The photo that a rule asks for after the work is another one.
            await context.Files.Where(file => file.Id == fileId && file.Purpose == FilePurpose.Suggestion)
                .ExecuteUpdateAsync(
                    file => file.SetProperty(found => found.Purpose, FilePurpose.Request)
                        .SetProperty(found => found.WorkOrderId, workOrderId),
                    cancellationToken);
        }

        if (row.FindingId is { } findingId)
        {
            var finding = await context.Findings.SingleAsync(source => source.Id == findingId, cancellationToken);
            finding.OriginWorkOrderId = await corrective.FindOriginIdAsync(finding, cancellationToken);
            await corrective.TieAsync(finding, workOrderId, userId, cancellationToken);
            finding.Version++;
        }
    }

    /// <summary>The team that looks after the measurement.</summary>
    internal Task<Guid?> FindTeamAsync(Guid alarmId, CancellationToken cancellationToken) => context.MeasurementAlarms
        .Where(alarm => alarm.Id == alarmId)
        .Join(context.Meters, alarm => alarm.MeterId, meter => meter.Id, (_, meter) => (Guid?)meter.ReadingTeamId)
        .SingleOrDefaultAsync(cancellationToken);

    private Task<SourceDraft> ReadTextAsync(
        IReadOnlyCollection<AccessGrant> grants, NewSuggestion request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("text", request.Text, Lengths.Description);
        RejectedException.ThrowIfAny(errors);
        return OfWordsAsync(grants, request, request.Text!.Trim(), "text", cancellationToken);
    }

    private async Task<SourceDraft> ReadRecordingAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, NewSuggestion request,
        CancellationToken cancellationToken)
    {
        var transcript = await transcripts.HoldDraftAsync(active, IdOf(request), version: null, cancellationToken);
        if (string.IsNullOrWhiteSpace(transcript.Text))
        {
            throw FieldChecks.NotSupported("sourceId");
        }

        var source = await OfWordsAsync(
            grants, request with { Language = transcript.Language }, transcript.Text, "transcript", cancellationToken);
        return source with { TranscriptId = transcript.Id, Version = transcript.Version };
    }

    private async Task<SourceDraft> ReadPictureAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, NewSuggestion request,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("text", request.Text, Lengths.Description);
        RejectedException.ThrowIfAny(errors);
        var id = IdOf(request);
        var file = await context.Files.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id && row.Purpose == FilePurpose.Answer && row.CreatedBy == active.UserId, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        if (!FileKinds.IsImage(file.ContentType))
        {
            throw FieldChecks.NotSupported("sourceId");
        }

        var source = await OfWordsAsync(grants, request, request.Text?.Trim() ?? "", "picture", cancellationToken);

        // An answer that takes the same picture at this moment finds none, or this finds none.
        return await context.UnusedAnswerFilesOf(active.UserId).Where(row => row.Id == id).ExecuteUpdateAsync(
            row => row.SetProperty(found => found.Purpose, FilePurpose.Suggestion), cancellationToken) == 1
            ? source with { FileId = id }
            : throw new RejectedException(RejectionKind.NotFound, "not_found");
    }

    private async Task<SourceDraft> OfWordsAsync(
        IReadOnlyCollection<AccessGrant> grants, NewSuggestion request, string text, string mainField,
        CancellationToken cancellationToken)
    {
        if (request.FacilityId is not { } facilityId)
        {
            throw FieldChecks.NotSupported("facilityId");
        }

        RequirePlanner(grants, facilityId);
        await places.FindAsync(facilityId, locationId: null, request.AssetId, cancellationToken);
        var words = text.Length == 0 ? null : text;
        return new SourceDraft(
            facilityId, text, Version: 1, LanguageOf(request), mainField,
            FieldsOf(
                mainField,
                [
                    SuggestedField.Of(SuggestionFields.Title, words is null ? null : SuggestionFields.TitleOf(words), mainField, Guess),
                    SuggestedField.Of(SuggestionFields.Summary, words, mainField, Guess),
                    SuggestedField.Of(SuggestionFields.Symptom, words, mainField, 1),
                    SuggestedField.Of(SuggestionFields.Category, request.CategoryId, "categoryId", 1),
                    SuggestedField.Of(SuggestionFields.Asset, request.AssetId, "assetId", 1),
                ]),
            request.AssetId is not null, IsOriginOpen: true);
    }

    private async Task<SourceDraft> ReadFindingAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, NewSuggestion request,
        CancellationToken cancellationToken)
    {
        var finding = await findings.FindAsync(grants, active.UserId, IdOf(request), cancellationToken);
        FindingService.RequirePlanner(finding, grants);
        if (finding.CorrectiveWorkOrderId is not null)
        {
            // The caller leads to that work and needs no draft.
            return new SourceDraft(finding.FacilityId, "", finding.Version, "", "", [], false, false) { FindingId = finding.Id };
        }

        var plan = await corrective.PlanAsync(finding, active.UserId, cancellationToken);
        var words = finding.Description is null ? "title" : "description";
        var text = finding.Description is null ? finding.Title : $"{finding.Title}\n{finding.Description}";
        var fields = await WithDepartmentAsync(
            FieldsOf(
                words,
                [
                    SuggestedField.Of(SuggestionFields.Title, plan.Title, "title", 1),
                    SuggestedField.Of(SuggestionFields.WorkType, plan.TypeId, "rule", 1),
                    CategoryOf(plan.Origin?.CategoryId, request.CategoryId),
                    SuggestedField.Of(SuggestionFields.Priority, plan.Priority.ToString(), "severity", 1),
                    SuggestedField.Of(SuggestionFields.Summary, finding.Description ?? finding.Title, words, 1),
                    SuggestedField.Of(SuggestionFields.Symptom, finding.Description ?? finding.Title, words, 1),
                    SuggestedField.Of(SuggestionFields.Asset, plan.AssetId ?? request.AssetId, "assetId", 1),
                    SuggestedField.Of(SuggestionFields.Location, plan.Place.LocationId, "locationId", 1),
                    SuggestedField.Of(SuggestionFields.DueAt, SuggestionFields.Write(finding.DueAt), "dueAt", 1),
                ]),
            cancellationToken);
        return new SourceDraft(
            finding.FacilityId, FieldChecks.Cut(text, Lengths.Description), finding.Version, LanguageOf(request), words, fields,
            fields.ValueOf(SuggestionFields.Asset) is not null, await IsOpenAsync(plan.Origin?.Id, cancellationToken))
        {
            FindingId = finding.Id,
        };
    }

    private async Task<SourceDraft> ReadAlarmAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, NewSuggestion request,
        CancellationToken cancellationToken)
    {
        var id = IdOf(request);
        var scope = MeasurementReader.ScopeOf(grants);
        var alarm = await context.MeasurementAlarms.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        var meter = await measurements.FindAsync(scope, alarm.MeterId, cancellationToken);
        var place = await settlement.FindPlaceAsync(meter, cancellationToken) ?? throw WorkOrderRefusals.WrongTarget("facilityId");
        RequirePlanner(grants, place.FacilityId);
        var limit = await context.MeasurementLimits.AsNoTracking().SingleAsync(row => row.Id == alarm.LimitId, cancellationToken);
        var reading = await context.MeterReadings.AsNoTracking().SingleAsync(row => row.Id == alarm.ReadingId, cancellationToken);
        var origin = await context.WorkOrders.Where(work => work.Id == reading.WorkOrderId)
            .Select(work => work.CategoryId).SingleOrDefaultAsync(cancellationToken);
        var typeId = await corrective.FindTypeAsync(cancellationToken) ?? throw FindingRefusals.NoWorkType();
        await context.RequireWorkTypeAsync(active.UserId, typeId, cancellationToken);
        var text = $"{meter.Name}: {reading.Value.ToString("0.####", CultureInfo.InvariantCulture)} {meter.Unit}";
        var fields = await WithDepartmentAsync(
            FieldsOf(
                "reading",
                [
                    limit.Title is null
                        ? SuggestedField.Of(SuggestionFields.Title, FieldChecks.Cut(meter.Name, Lengths.Name), "meter.name", Guess)
                        : SuggestedField.Of(SuggestionFields.Title, limit.Title, "limit.title", 1),
                    SuggestedField.Of(SuggestionFields.WorkType, typeId, "rule", 1),
                    CategoryOf(origin, request.CategoryId),
                    SuggestedField.Of(SuggestionFields.Priority, limit.Priority?.ToString(), "limit.priority", 1),
                    SuggestedField.Of(SuggestionFields.Summary, text, "reading", 1),
                    SuggestedField.Of(SuggestionFields.Symptom, text, "reading", 1),
                    SuggestedField.Of(SuggestionFields.Asset, meter.AssetId ?? request.AssetId, "meter.assetId", 1),
                    SuggestedField.Of(SuggestionFields.Location, place.LocationId, "meter.locationId", 1),
                ]),
            cancellationToken);
        return new SourceDraft(
            place.FacilityId, text, alarm.EndedAt is null ? RunningAlarm : EndedAlarm, LanguageOf(request), "reading", fields,
            fields.ValueOf(SuggestionFields.Asset) is not null, await IsOpenAsync(reading.WorkOrderId, cancellationToken))
        {
            AlarmId = alarm.Id,
        };
    }

    private async Task<bool> IsOpenAsync(Guid? originId, CancellationToken cancellationToken) =>
        !await sensitivity.IsAnySensitiveAsync(context.WorkOrders.Where(work => work.Id == originId), cancellationToken);

    /// <summary>The department of the asset is a good guess. A sensitive category never goes to a department.</summary>
    private async Task<List<SuggestedField>> WithDepartmentAsync(
        List<SuggestedField> fields, CancellationToken cancellationToken)
    {
        var assetId = fields.IdOf(SuggestionFields.Asset);
        if (await context.IsSensitiveAsync(fields.IdOf(SuggestionFields.Category), cancellationToken)
            || await context.Assets.Where(asset => asset.Id == assetId && context.Departments.Any(
                    department => department.Id == asset.DepartmentId && department.IsActive))
                .Select(asset => asset.DepartmentId).SingleOrDefaultAsync(cancellationToken) is not { } departmentId)
        {
            return fields;
        }

        return
        [
            .. fields.Select(field => field.Name == SuggestionFields.Department
                ? SuggestedField.Of(SuggestionFields.Department, departmentId, "asset.departmentId", Guess)
                : field),
        ];
    }

    private static SuggestedField CategoryOf(Guid? origin, Guid? chosen) => origin is null
        ? SuggestedField.Of(SuggestionFields.Category, chosen, "categoryId", 1)
        : SuggestedField.Of(SuggestionFields.Category, origin, "workOrder.categoryId", 1);

    /// <summary>All fields in their order. What the source does not say stays empty.</summary>
    private static List<SuggestedField> FieldsOf(string mainField, IReadOnlyList<SuggestedField> known) =>
    [
        .. SuggestionFields.All.Select(name => known.FirstOrDefault(field => field.Name == name)
            ?? SuggestedField.Of(name, value: null, mainField, 0)),
    ];

    private static void RequirePlanner(IReadOnlyCollection<AccessGrant> grants, Guid facilityId)
    {
        if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId))
        {
            throw SuggestionAccess.Forbidden();
        }
    }

    private static Guid IdOf(NewSuggestion request) => request.SourceId ?? throw FieldChecks.NotSupported("sourceId");

    private static string LanguageOf(NewSuggestion request) => request.Language ?? Languages.Default;
}
