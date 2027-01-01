using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Manuals;

/// <param name="FieldId">The field of the draft.</param>
/// <param name="Label">The text of the field as it is now. A person can have changed it since.</param>
/// <param name="IsQuoteChecked">False means that nobody compared the quote with the file yet.</param>
/// <param name="NeedsReview">The manual ended, and nobody confirmed the step since.</param>
public sealed record ProcedureSourceItem(
    Guid FieldId, string Label, Guid ManualId, int Page, string Quote, bool IsQuoteChecked, bool NeedsReview,
    DateTimeOffset? ReviewedAt);

/// <param name="Version">The version of the procedure.</param>
/// <param name="NeedsReview">The draft cannot be published until a person confirmed the steps.</param>
/// <param name="Manuals">The manuals that the steps come from.</param>
public sealed record ProcedureSources(
    int Version, bool NeedsReview, IReadOnlyList<ManualItem> Manuals, IReadOnlyList<ProcedureSourceItem> Steps);

/// <param name="Version">The version of the manual that the person looked at.</param>
public sealed record ReviewedManual([property: JsonRequired] Guid Id, [property: JsonRequired] int Version);

/// <param name="Version">The version of the procedure whose draft the person looked at.</param>
/// <param name="Manuals">Exactly the manuals that need a review.</param>
public sealed record ManualReview(
    [property: JsonRequired] int Version, [property: JsonRequired] IReadOnlyList<ReviewedManual> Manuals);

/// <param name="IsInDraft">Whether the draft has a step from the manual.</param>
/// <param name="NeedsReview">Whether such a step has to be confirmed before the draft can be published.</param>
/// <param name="PublishedNumber">The newest published version, when it has a step from the manual. It stays as it is.</param>
public sealed record ManualProcedure(
    Guid Id, string Code, string Title, bool IsActive, bool IsInDraft, bool NeedsReview, int? PublishedNumber);

/// <summary>
/// Says which steps of a draft come from which manual, and takes the word of a person that they are still right after the
/// manual ended (ADR-0086).
/// </summary>
public sealed class ProcedureSourceService(
    ProteoDbContext context, OrganizationAccess access, ManualService manuals, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    public Task<ProcedureSources> ListAsync(ActiveSession active, Guid procedureId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var row = await context.Procedures.AsNoTracking().SingleOrDefaultAsync(found => found.Id == procedureId, token)
                ?? throw ManualRefusals.NotFound();
            return await DescribeAsync(row, token);
        }, cancellationToken);

    /// <summary>Confirms the steps of a draft whose manual ended. It changes no step and publishes nothing.</summary>
    public Task<ProcedureSources> ReviewAsync(
        ActiveSession active, Guid procedureId, ManualReview review, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(review);
        if (review.Manuals is not { Count: > 0 } || review.Manuals.Any(manual => manual is null))
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["manuals"] = ["required"] });
        }

        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await context.LockProcedureAsync(procedureId, token);
            var row = await context.Procedures.AsNoTracking().SingleOrDefaultAsync(found => found.Id == procedureId, token)
                ?? throw ManualRefusals.NotFound();
            if (!row.IsActive)
            {
                throw ManualRefusals.Conflict("procedure.archived");
            }

            var draft = ProcedureJson.Read(row.Draft);
            var unreviewed = await context.KeepUnreviewedAsync(
                procedureId, draft, await context.TodayAsync(clock, token), token);

            // A manual that ended or changed after the person looked has to be looked at too.
            if (row.Version != review.Version
                || !unreviewed.Select(manual => new ReviewedManual(manual.Id, manual.Version)).ToHashSet()
                    .SetEquals(review.Manuals))
            {
                throw ManualRefusals.Conflict("version.conflict");
            }

            var manualIds = unreviewed.Select(manual => manual.Id).ToList();
            var fieldIds = ProcedureReferences.FieldsOf(draft).Select(field => field.Id).ToList();
            var now = clock.GetUtcNow();
            await context.ProcedureSources
                .Where(source => source.ProcedureId == procedureId && manualIds.Contains(source.ManualId)
                    && fieldIds.Contains(source.FieldId) && source.ReviewedAt == null)
                .ExecuteUpdateAsync(
                    source => source.SetProperty(one => one.ReviewedAt, now)
                        .SetProperty(one => one.ReviewedBy, active.UserId),
                    token);
            events.Audit(
                "procedure.manual_reviewed", ProcedureService.Subject, procedureId, active.UserId, new { manualIds });
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await DescribeAsync(row, token);
        }, cancellationToken);
    }

    /// <summary>The procedures with steps from a manual, for the person who has to look at them after it ended.</summary>
    public Task<IReadOnlyList<ManualProcedure>> ListProceduresAsync(
        ActiveSession active, Guid manualId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var manual = await context.Manuals.AsNoTracking().SingleOrDefaultAsync(found => found.Id == manualId, token)
                ?? throw ManualRefusals.NotFound();
            var hasEnded = manual.HasEnded(await context.TodayAsync(clock, token));
            var sources = (await context.ProcedureSources.AsNoTracking().Where(source => source.ManualId == manualId)
                .ToListAsync(token)).ToLookup(source => source.ProcedureId);
            var ids = sources.Select(group => group.Key).ToList();
            var rows = await context.Procedures.AsNoTracking().Where(row => ids.Contains(row.Id))
                .OrderBy(row => row.Code).ToListAsync(token);
            var newest = await context.PublishedProcedures.AsNoTracking()
                .Where(row => ids.Contains(row.ProcedureId) && !context.PublishedProcedures.Any(
                    later => later.ProcedureId == row.ProcedureId && later.Number > row.Number))
                .ToDictionaryAsync(row => row.ProcedureId, token);
            return (IReadOnlyList<ManualProcedure>)
            [
                .. rows.Select(row => Describe(row, newest.GetValueOrDefault(row.Id), sources[row.Id], hasEnded))
                    .Where(item => item.IsInDraft || item.PublishedNumber is not null),
            ];
        }, cancellationToken);

    private static ManualProcedure Describe(
        Procedure row, PublishedProcedure? newest, IEnumerable<ProcedureSource> sources, bool hasEnded)
    {
        var inDraft = In(row.Draft, sources);
        return new ManualProcedure(
            row.Id, row.Code, row.Title, row.IsActive, inDraft.Count > 0,
            hasEnded && inDraft.Any(source => source.ReviewedAt is null),
            newest is not null && In(newest.Definition, sources).Count > 0 ? newest.Number : null);
    }

    private static List<ProcedureSource> In(string definition, IEnumerable<ProcedureSource> sources)
    {
        var fieldIds = ProcedureReferences.FieldsOf(ProcedureJson.Read(definition)).Select(field => field.Id).ToHashSet();
        return [.. sources.Where(source => fieldIds.Contains(source.FieldId))];
    }

    private async Task<ProcedureSources> DescribeAsync(Procedure row, CancellationToken cancellationToken)
    {
        var draft = ProcedureJson.Read(row.Draft);
        var sources = (await context.FindSourcesAsync(row.Id, draft, cancellationToken))
            .ToDictionary(source => source.FieldId);
        var ids = sources.Values.Select(source => source.ManualId).ToHashSet();
        var used = await context.Manuals.AsNoTracking().Where(manual => ids.Contains(manual.Id))
            .OrderBy(manual => manual.Title).ThenBy(manual => manual.Id).ToListAsync(cancellationToken);
        var today = await context.TodayAsync(clock, cancellationToken);
        var ended = used.Where(manual => manual.HasEnded(today)).Select(manual => manual.Id).ToHashSet();
        return new ProcedureSources(
            row.Version, sources.Values.Any(source => source.ReviewedAt is null && ended.Contains(source.ManualId)),
            await manuals.DescribeAsync(used, today, cancellationToken),
            [
                .. ProcedureReferences.FieldsOf(draft).Where(field => sources.ContainsKey(field.Id))
                    .Select(field => (field, source: sources[field.Id]))
                    .Select(one => new ProcedureSourceItem(
                        one.field.Id, one.field.Label, one.source.ManualId, one.source.Page, one.source.Quote,
                        one.source.IsQuoteChecked, one.source.ReviewedAt is null && ended.Contains(one.source.ManualId),
                        one.source.ReviewedAt)),
            ]);
    }
}

internal static class ProcedureSourceQueries
{
    /// <summary>The sources of the steps that a definition has. A field that is gone has no say any more.</summary>
    public static Task<List<ProcedureSource>> FindSourcesAsync(
        this ProteoDbContext context, Guid procedureId, ProcedureDefinition definition, CancellationToken cancellationToken)
    {
        var fieldIds = ProcedureReferences.FieldsOf(definition).Select(field => field.Id).ToList();
        return context.ProcedureSources.AsNoTracking()
            .Where(row => row.ProcedureId == procedureId && fieldIds.Contains(row.FieldId)).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The ended manuals whose steps in a definition nobody confirmed. It holds every manual of the definition until the end
    /// of the transaction, so none can be withdrawn meanwhile.
    /// </summary>
    public static async Task<IReadOnlyList<Manual>> KeepUnreviewedAsync(
        this ProteoDbContext context, Guid procedureId, ProcedureDefinition definition, DateOnly today,
        CancellationToken cancellationToken)
    {
        var manuals = new List<Manual>();
        var ids = (await context.FindSourcesAsync(procedureId, definition, cancellationToken))
            .Select(source => source.ManualId).Distinct().Order().ToList();
        foreach (var id in ids)
        {
            manuals.Add(await context.KeepManualAsync(id, cancellationToken) ?? throw ManualRefusals.NotFound());
        }

        // Read again: a withdrawal that this waited for has taken the reviews back.
        var open = (await context.FindSourcesAsync(procedureId, definition, cancellationToken))
            .Where(source => source.ReviewedAt is null).Select(source => source.ManualId).ToHashSet();
        return [.. manuals.Where(manual => manual.HasEnded(today) && open.Contains(manual.Id))];
    }
}
