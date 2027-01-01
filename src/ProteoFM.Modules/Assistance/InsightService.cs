using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <summary>What would be sent, before anything is sent.</summary>
/// <param name="From">The first day that was read. Null when the source has no days.</param>
/// <param name="IsEnough">False when there is too little data. Then nothing can be started.</param>
/// <param name="State"><see cref="AssistanceState.Waiting"/> when it may be sent, or withheld.</param>
/// <param name="Prompt">The whole text for the server, letter by letter.</param>
/// <param name="Digest">Has to come back with the start.</param>
public sealed record InsightPreview(
    InsightKind Kind, Guid? FacilityId, DateOnly? From, DateOnly? To, string? Unit, string Language, DateTimeOffset ReadAt,
    IReadOnlyList<InsightFact> Facts, IReadOnlyList<string> Unanswered, bool IsEnough, AssistanceState State, string Prompt,
    string Digest);

/// <param name="Digest">The one of the preview. Data that changed since then has to be looked at again.</param>
public sealed record NewInsight([property: JsonRequired] InsightOrder Order, [property: JsonRequired] string Digest);

/// <param name="Text">What the note shall say beside the facts.</param>
public sealed record InsightChange([property: JsonRequired] int Version, [property: JsonRequired] string Text);

public sealed record InsightConsent([property: JsonRequired] int Version);

public sealed record InsightRefusalReason([property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <param name="Facts">Made by the program.</param>
/// <param name="Unanswered">Questions without an answer. A note keeps them, whatever its text says.</param>
/// <param name="Explanations">Possible explanations of the server. They are guesses.</param>
/// <param name="Text">The draft of the note.</param>
/// <param name="Reason">Why the person rejected it.</param>
public sealed record InsightItem(
    Guid Id, InsightKind Kind, Guid? MeterId, Guid? InspectionId, InsightReport? Report, DateOnly? From, DateOnly? To,
    string? Unit, string Language, DateTimeOffset ReadAt, IReadOnlyList<InsightFact> Facts, IReadOnlyList<string> Unanswered,
    AnalysisState State, InsightRefusal? Refusal, string? Model, int PromptVersion, IReadOnlyList<string> Explanations,
    string? Text, InsightDecision Decision, string? Reason, DateTimeOffset? DecidedAt, DateTimeOffset CreatedAt, int Version);

/// <summary>Whether the organization offers explanations at the moment.</summary>
public sealed record InsightOffer(bool IsOffered);

/// <summary>An accepted explanation.</summary>
/// <param name="WrittenBy">The person who accepted it. Null when their data was cleared.</param>
public sealed record InsightNote(
    Guid Id, InsightKind Kind, DateOnly? From, DateOnly? To, DateTimeOffset ReadAt, IReadOnlyList<InsightFact> Facts,
    IReadOnlyList<string> Unanswered, string Text, string? WrittenBy, DateTimeOffset WrittenAt);

internal sealed record InsightRequested(int Schema, Guid RunId)
{
    public const int CurrentSchema = 1;
}

/// <summary>
/// Shows, starts and decides explanations (ADR-0085). A run changes nothing but itself: only a person turns it into a note.
/// </summary>
public sealed class InsightService(
    ProteoDbContext context, OrganizationAccess access, InsightSources sources, InsightOrigins origins,
    AssistanceGate gate, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const int MostNotes = 100;

    public Task<InsightPreview> PreviewAsync(ActiveSession active, InsightOrder order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await CheckOnAsync(token);
            var data = await sources.ReadAsync(active, grants, order, token);
            return new InsightPreview(
                data.Order.Kind, data.FacilityId, data.Order.From, data.Order.To, data.Unit, data.Language, data.ReadAt,
                data.Facts, data.Unanswered, data.IsEnough, await StateOfAsync(data, token),
                InsightTexts.Prompt(data.Language, data.Facts), Convert.ToHexStringLower(data.Digest));
        }, cancellationToken);
    }

    public Task<InsightItem> StartAsync(
        ActiveSession active, NewInsight request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await CheckOnAsync(token);
            var data = await sources.ReadAsync(active, grants, request.Order, token);
            if (!data.IsEnough)
            {
                throw Conflict("insight.too_little_data");
            }

            if (await StateOfAsync(data, token) == AssistanceState.Withheld)
            {
                throw Conflict("insight.withheld");
            }

            if (!string.Equals(request.Digest, Convert.ToHexStringLower(data.Digest), StringComparison.OrdinalIgnoreCase))
            {
                throw Conflict("insight.source_changed");
            }

            var order = data.Order;
            var row = new AnalysisRun
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Kind = order.Kind,
                MeterId = order.MeterId,
                InspectionId = order.InspectionId,
                Report = order.ReportId is { } reportId
                    ? new InsightReport(reportId, order.FacilityId, order.TeamId, order.AssetId)
                    : null,
                From = order.From,
                To = order.To,
                Unit = data.Unit,
                Language = data.Language,
                ReadAt = data.ReadAt,
                SourceIds = data.SourceIds,
                WorkIds = data.Origin.WorkIds,
                ProcedureIds = data.Origin.ProcedureIds,
                IsOriginKnown = data.Origin.IsKnown,
                Digest = data.Digest,
                Facts = data.Facts,
                Unanswered = data.Unanswered,
                State = AnalysisState.Waiting,
                PromptVersion = InsightTexts.PromptVersion,
                Explanations = [],
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("insight.started", AnalysisRun.Subject, row.Id, active.UserId, new { row.Kind });
            events.Publish(
                InsightDelivery.RequestedEvent, $"{row.Id}", new InsightRequested(InsightRequested.CurrentSchema, row.Id));
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveChangesAsync(token);
            return Describe(row);
        }, cancellationToken);
    }

    /// <summary>Tells every member whether the help is on. The settings themselves are only for administrators.</summary>
    public Task<InsightOffer> ReadOfferAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) => new InsightOffer(await IsOnAsync(token)), cancellationToken);

    public Task<InsightItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await CheckOnAsync(token);
            var row = await FindAsync(active, id, token);
            await sources.ReadAsync(active, grants, row, token);
            return Describe(row);
        }, cancellationToken);

    /// <summary>Changes the draft of the note. The facts and the words of the server stay as they are.</summary>
    public Task<InsightItem> UpdateAsync(
        ActiveSession active, Guid id, InsightChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("text", change.Text, Lengths.Description);
        RejectedException.ThrowIfAny(errors);
        return DecideAsync(active, id, change.Version, key, location, row =>
        {
            CheckDraft(row);
            row.Text = change.Text.Trim();
        }, cancellationToken);
    }

    /// <summary>Makes the run a note. The person needs the rights at this moment, and the source has to be the same.</summary>
    public Task<InsightItem> AcceptAsync(
        ActiveSession active, Guid id, InsightConsent consent, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consent);
        return DecideAsync(active, id, consent.Version, key, location, row =>
        {
            CheckDraft(row);
            Close(row, InsightDecision.Accepted, active.UserId);
            events.Audit("insight.accepted", AnalysisRun.Subject, row.Id, active.UserId);
        }, cancellationToken);
    }

    public Task<InsightItem> RejectAsync(
        ActiveSession active, Guid id, InsightRefusalReason refusal, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", refusal.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return DecideAsync(active, id, refusal.Version, key, location, row =>
        {
            Close(row, InsightDecision.Rejected, active.UserId);
            row.Reason = refusal.Reason.Trim();
            events.Audit("insight.rejected", AnalysisRun.Subject, row.Id, active.UserId);
        }, cancellationToken, needsSameSource: false);
    }

    /// <summary>
    /// The notes about one source, the newest first, for everybody who sees the source. Two people see different sites in the
    /// same report, so the notes about a report are only for the person who wrote them. They stay readable without the help.
    /// </summary>
    public Task<IReadOnlyList<InsightNote>> ListNotesAsync(
        ActiveSession active, Guid? meterId, Guid? inspectionId, string? reportId, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync<IReadOnlyList<InsightNote>>(active, async (grants, token) =>
        {
            if (new object?[] { meterId, inspectionId, reportId }.Count(source => source is not null) != 1)
            {
                throw FieldChecks.NotSupported("meterId");
            }

            await sources.CheckSeenAsync(grants, active.UserId, meterId, inspectionId, token);
            var found = await context.AnalysisRuns.AsNoTracking()
                .Where(row => row.Decision == InsightDecision.Accepted && row.MeterId == meterId
                    && row.InspectionId == inspectionId && (row.MeterId != null || row.InspectionId != null
                        || row.CreatedBy == active.UserId))
                .OrderByDescending(row => row.DecidedAt).ThenBy(row => row.Id).ToListAsync(token);
            var facilities = reportId is null
                ? [] : await context.Facilities.Select(row => row.Id).ToListAsync(token);
            var shown = found.Where(row => row.Report?.Id == reportId
                    && (row.Report is null || InsightSources.SeesReport(grants, row.Report, facilities)))
                .Take(MostNotes).ToList();
            var writers = shown.Select(row => row.DecidedBy).OfType<Guid>().Distinct().ToList();
            var names = await context.MemberProfiles.Where(person => writers.Contains(person.UserId))
                .ToDictionaryAsync(person => person.UserId, person => person.DisplayName, token);
            return
            [
                .. shown.Select(row => new InsightNote(
                    row.Id, row.Kind, row.From, row.To, row.ReadAt, row.Facts, row.Unanswered, row.Text!,
                    names.GetValueOrDefault(row.DecidedBy!.Value), row.DecidedAt!.Value)),
            ];
        }, cancellationToken);

    /// <summary>
    /// Reads the rights of this moment, holds the run and reads the source again. Whoever comes second sees the decision of
    /// the first one, so two acceptances make one note.
    /// </summary>
    private Task<InsightItem> DecideAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, Action<AnalysisRun> decide,
        CancellationToken cancellationToken, bool needsSameSource = true) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await CheckOnAsync(token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockAnalysisAsync(id, token);
            var row = await FindAsync(active, id, token);
            if (row.Decision != InsightDecision.Open)
            {
                throw Conflict("insight.decided");
            }

            if (row.Version != version)
            {
                throw Conflict("version.conflict");
            }

            var data = await sources.ReadAsync(active, grants, row, token);
            if (needsSameSource && !data.Digest.AsSpan().SequenceEqual(row.Digest))
            {
                throw Conflict("insight.source_changed");
            }

            decide(row);
            row.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return Describe(row);
        }, cancellationToken);

    /// <summary>Nobody else opens a run, because it was read with the rights of this person.</summary>
    private async Task<AnalysisRun> FindAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        await context.AnalysisRuns.SingleOrDefaultAsync(
            row => row.Id == id && row.CreatedBy == active.UserId, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    private async Task CheckOnAsync(CancellationToken cancellationToken)
    {
        if (!await IsOnAsync(cancellationToken))
        {
            throw Conflict("insight.off");
        }
    }

    private async Task<bool> IsOnAsync(CancellationToken cancellationToken) =>
        await gate.CheckAsync(AssistanceService.Explanation, isOpen: true, cancellationToken) != AssistanceState.Off;

    private async Task<AssistanceState> StateOfAsync(InsightData data, CancellationToken cancellationToken) =>
        await gate.CheckAsync(
            AssistanceService.Explanation,
            await origins.IsOpenAsync(data.Origin, cancellationToken), cancellationToken);

    private static void CheckDraft(AnalysisRun row)
    {
        if (row.State != AnalysisState.Done)
        {
            throw Conflict("insight.no_draft");
        }
    }

    private void Close(AnalysisRun row, InsightDecision decision, Guid userId)
    {
        row.Decision = decision;
        row.DecidedBy = userId;
        row.DecidedAt = clock.GetUtcNow();
    }

    private static RejectedException Conflict(string code) => new(RejectionKind.Conflict, code);

    private static InsightItem Describe(AnalysisRun row) => new(
        row.Id, row.Kind, row.MeterId, row.InspectionId, row.Report, row.From, row.To, row.Unit, row.Language, row.ReadAt,
        row.Facts, row.Unanswered, row.State, row.Refusal, row.Model, row.PromptVersion, row.Explanations, row.Text,
        row.Decision, row.Reason, row.DecidedAt, row.CreatedAt, row.Version);
}
