using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Translations;

/// <param name="Kind">What is read.</param>
/// <param name="Id">Its id. For an instruction this is the version of the procedure.</param>
public sealed record TranslationSubject(
    [property: JsonRequired] TranslationKind Kind, [property: JsonRequired] Guid Id);

/// <param name="Items">At most 50.</param>
/// <param name="Language">Null takes the language of the reader.</param>
public sealed record TranslationReading([property: JsonRequired] IReadOnlyList<TranslationSubject> Items, string? Language);

/// <summary>One text with its translation. The original is always there.</summary>
/// <param name="Kind">What was asked for.</param>
/// <param name="Id">The id that was asked for.</param>
/// <param name="PartId">The section or field of a procedure, or the source itself.</param>
/// <param name="State">How the translation came to the reader.</param>
/// <param name="Language">The language of the translation.</param>
/// <param name="SourceLanguage">The language of the original.</param>
/// <param name="SourceVersion">Names the exact original. A reviewer sends it back.</param>
/// <param name="Original">The fields of the original by their name.</param>
/// <param name="Texts">The same fields in the other language. Null while there is nothing to show.</param>
/// <param name="Code">Why there is no translation.</param>
/// <param name="TranslationId">Names the translation for a new try or a review.</param>
/// <param name="Version">Has to come back with either.</param>
public sealed record TranslationItem(
    TranslationKind Kind, Guid Id, Guid PartId, TranslationState State, string Language, string SourceLanguage,
    string SourceVersion, IReadOnlyDictionary<string, string> Original, IReadOnlyDictionary<string, string>? Texts,
    string? Code, Guid? TranslationId, int? Version);

/// <param name="Version">The version of the translation that the reviewer saw.</param>
/// <param name="SourceVersion">The original that the reviewer saw.</param>
/// <param name="Texts">The corrected fields. Null approves the translation as it is.</param>
public sealed record TranslationApproval(
    [property: JsonRequired] int Version, [property: JsonRequired] string SourceVersion,
    IReadOnlyDictionary<string, string>? Texts);

/// <summary>Gives a reader the text of others in the own language (ADR-0070). It never calls a provider itself.</summary>
public sealed class TranslationService(
    ProteoDbContext context, OrganizationAccess access, TranslationAccess sight, TranslationSources sources,
    TranslationProtection protection, IdempotencyGuard idempotency, EventRecorder events, TrialGate gate,
    TimeProvider clock)
{
    internal const int MostItems = 50;

    /// <summary>A translation can be longer than its original.</summary>
    private const int LongestText = 2 * Lengths.Description;
    private const int ReviewBatch = 100;
    private const string Subject = "translation";
    internal const string NotApproved = "translation.not_approved";
    private const string Sensitive = "translation.sensitive";
    private const string SourceChanged = "translation.source_changed";
    private const string VersionConflict = "version.conflict";

    /// <summary>
    /// Asks for the right to each source before it looks at a translation. A source that is gone or hidden is left out. What
    /// has no translation yet is written down for the worker, but not after a trial: nobody could turn the sending off any more.
    /// </summary>
    public Task<IReadOnlyList<TranslationItem>> ReadAsync(
        ActiveSession active, TranslationReading reading, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(reading);
        if (reading.Items is null || reading.Items.Count > MostItems
            || reading.Items.Any(item => item is null || !Enum.IsDefined(item.Kind)))
        {
            throw FieldChecks.NotSupported("items");
        }

        var language = active.LanguageFor(reading.Language);
        return access.ExecuteForMemberAsync<IReadOnlyList<TranslationItem>>(active, async (grants, token) =>
        {
            var settings = await ReadSettingsAsync(token);
            var glossary = await context.ReadGlossaryNumberAsync(token);
            var mayRequest = await gate.MayWriteAsync(token);
            List<TranslationItem> items = [];
            foreach (var asked in reading.Items.Distinct())
            {
                if (await sight.FindSourceAsync(asked.Kind, asked.Id, active.UserId, token) is not { } found
                    || !await sight.MaySeeAsync(grants, active.UserId, found.Kind, found.Id, token)
                    || await sources.LoadAsync(found.Kind, found.Id, token) is not { } source)
                {
                    continue;
                }

                var isWanted = settings.IsOn && settings.TargetLanguages.Contains(language);
                var isAllowed = !source.IsSensitive || settings.SendsSensitive;
                var known = isWanted && isAllowed
                    ? await FindAsync(found, language, glossary, token)
                    : [];
                foreach (var part in source.Parts)
                {
                    var shown = !isWanted ? new Shown(TranslationState.Original, null, null, null)
                        : !isAllowed ? new Shown(TranslationState.Original, null, Sensitive, null)
                        : known.Find(row => row.PartId == part.PartId && row.SourceHash.AsSpan().SequenceEqual(part.Hash))
                            is { } row ? Show(row, settings)
                        : !mayRequest ? new Shown(TranslationState.Original, null, null, null)
                        : Show(await RequestAsync(active.TenantId, found, part, language, glossary, token), settings);
                    items.Add(Describe(asked, part, language, settings.SourceLanguage, shown));
                }
            }

            await context.SaveChangesAsync(token);
            return items;
        }, cancellationToken);
    }

    /// <summary>Lets the worker try a failed translation again. Whoever may read the source may ask.</summary>
    public Task<TranslationItem> RetryAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var (row, part) = await FindVisibleAsync(active, grants, id, token);
            if (row.Version != version || row.State != TranslationState.Failed)
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            row.State = TranslationState.Waiting;
            row.Code = null;
            row.Version++;
            Publish(row);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(VersionConflict, token);
            var settings = await ReadSettingsAsync(token);
            return Describe(new TranslationSubject(row.Kind, row.SourceId), part, row.Language, settings.SourceLanguage, Show(row, settings));
        }, cancellationToken);
    }

    /// <summary>
    /// The oldest translations that a person has to approve, also failed ones: a person can write those. It leaves out what
    /// the reviewer may not read, and what no reader would get any more.
    /// </summary>
    public Task<IReadOnlyList<TranslationItem>> ListForReviewAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync<IReadOnlyList<TranslationItem>>(active, async (grants, token) =>
        {
            RequireReviewer(grants);
            var settings = await ReadSettingsAsync(token);
            List<TranslationItem> items = [];
            if (!settings.IsOn)
            {
                return items;
            }

            var glossary = await context.ReadGlossaryNumberAsync(token);
            var waiting = await context.Translations.AsNoTracking()
                .Where(row => row.GlossaryNumber == glossary && settings.TargetLanguages.Contains(row.Language)
                    && (row.State == TranslationState.Machine || row.State == TranslationState.Failed))
                .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToListAsync(token);
            var seen = new Dictionary<(TranslationKind, Guid), SourceText?>();
            foreach (var row in waiting.Where(row => IsReviewed(row.Kind, settings)))
            {
                if (items.Count == ReviewBatch)
                {
                    break;
                }

                if (!seen.TryGetValue((row.Kind, row.SourceId), out var source))
                {
                    source = await sight.MaySeeAsync(grants, active.UserId, row.Kind, row.SourceId, token)
                        ? await sources.LoadAsync(row.Kind, row.SourceId, token)
                        : null;
                    seen.Add((row.Kind, row.SourceId), source);
                }

                if (source?.Parts.SingleOrDefault(part => part.PartId == row.PartId) is { } current
                    && current.Hash.AsSpan().SequenceEqual(row.SourceHash))
                {
                    items.Add(Describe(
                        new TranslationSubject(row.Kind, row.SourceId), current, row.Language, settings.SourceLanguage,
                        new Shown(row.State, Read(row), row.Code, row)));
                }
            }

            return items;
        }, cancellationToken);
    }

    /// <summary>Approves the translation of exactly the original that the reviewer saw.</summary>
    public Task<TranslationItem> ApproveAsync(
        ActiveSession active, Guid id, TranslationApproval approval, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(approval);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            RequireReviewer(grants);
            await idempotency.EnterAsync(key, token);
            var (row, part) = await FindVisibleAsync(active, grants, id, token);
            var glossary = await context.ReadGlossaryAsync(token);
            if (row.GlossaryNumber != glossary.Number || !part.Hash.AsSpan().SequenceEqual(row.SourceHash)
                || VersionOf(part) != approval.SourceVersion)
            {
                throw new RejectedException(RejectionKind.Conflict, SourceChanged);
            }

            if (row.Version != approval.Version || row.State == TranslationState.Waiting
                || (approval.Texts is null && row.Texts is null))
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            if (approval.Texts is { } texts)
            {
                row.Texts = JsonSerializer.Serialize(await CheckAsync(part, row.Language, texts, glossary.Terms, token));
            }

            row.State = TranslationState.Reviewed;
            row.Code = null;
            row.ReviewedBy = active.UserId;
            row.ReviewedAt = clock.GetUtcNow();
            row.Version++;
            events.Audit(
                "translation.approved", Subject, row.Id, active.UserId,
                new { Kind = row.Kind.ToString(), row.SourceId, row.PartId, row.Language, approval.SourceVersion });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(VersionConflict, token);
            var settings = await ReadSettingsAsync(token);
            return Describe(
                new TranslationSubject(row.Kind, row.SourceId), part, row.Language, settings.SourceLanguage, Show(row, settings));
        }, cancellationToken);
    }

    /// <summary>
    /// Refuses a step that rests on a critical text while the person would read a translation of it that nobody approved.
    /// Without translation into that language the person reads the original, and that is what was published.
    /// It belongs into the transaction of the step.
    /// </summary>
    public async Task RequireApprovedTranslationAsync(
        TranslationKind kind, Guid sourceId, string language, CancellationToken cancellationToken)
    {
        var settings = await ReadSettingsAsync(cancellationToken);
        if (!TranslationSources.NeedsApproval(kind) || !settings.IsOn || !settings.TargetLanguages.Contains(language))
        {
            return;
        }

        var source = await sources.LoadAsync(kind, sourceId, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        var known = await FindAsync(
            (kind, sourceId), language, await context.ReadGlossaryNumberAsync(cancellationToken), cancellationToken);
        if (!source.Parts.All(part => known.Exists(row => row.PartId == part.PartId
            && row.State == TranslationState.Reviewed && row.SourceHash.AsSpan().SequenceEqual(part.Hash))))
        {
            throw new RejectedException(RejectionKind.Conflict, NotApproved);
        }
    }

    private async Task<TranslationSettings> ReadSettingsAsync(CancellationToken cancellationToken) =>
        await context.TranslationSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken)
        ?? new TranslationSettings
        {
            TenantId = Guid.Empty,
            SourceLanguage = Languages.Default,
            TargetLanguages = [],
            Provider = TranslationProviderKind.LibreTranslate,
        };

    private static void RequireReviewer(IReadOnlyCollection<AccessGrant> grants)
    {
        if (AccessRules.ScopeOf(grants, Permission.ManageOrgSettings) is null)
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private Task<List<Translation>> FindAsync(
        (TranslationKind Kind, Guid Id) source, string language, int glossary, CancellationToken cancellationToken) =>
        context.Translations.AsNoTracking()
            .Where(row => row.Kind == source.Kind && row.SourceId == source.Id && row.Language == language
                && row.GlossaryNumber == glossary)
            .ToListAsync(cancellationToken);

    /// <summary>The right to the source comes first. Without it the translation does not exist.</summary>
    private async Task<(Translation Row, SourcePart Part)> FindVisibleAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid id, CancellationToken cancellationToken)
    {
        var row = await context.Translations.SingleOrDefaultAsync(translation => translation.Id == id, cancellationToken);
        if (row is null
            || !await sight.MaySeeAsync(grants, active.UserId, row.Kind, row.SourceId, cancellationToken)
            || await sources.LoadAsync(row.Kind, row.SourceId, cancellationToken) is not { } source)
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }

        return (row, source.Parts.SingleOrDefault(part => part.PartId == row.PartId)
            ?? throw new RejectedException(RejectionKind.Conflict, SourceChanged));
    }

    /// <summary>Two readers at the same moment make one record and one call.</summary>
    private async Task<Translation> RequestAsync(
        Guid tenantId, (TranslationKind Kind, Guid Id) source, SourcePart part, string language, int glossary,
        CancellationToken cancellationToken)
    {
        // Nobody reads a translation of an older original or with an older glossary again.
        await context.Translations.Where(row => row.Kind == source.Kind && row.SourceId == source.Id
                && row.PartId == part.PartId && row.Language == language
                && (row.SourceHash != part.Hash || row.GlossaryNumber != glossary))
            .ExecuteDeleteAsync(cancellationToken);
        var row = new Translation
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Kind = source.Kind,
            SourceId = source.Id,
            PartId = part.PartId,
            SourceHash = part.Hash,
            Language = language,
            GlossaryNumber = glossary,
            State = TranslationState.Waiting,
            CreatedAt = clock.GetUtcNow(),
        };
        var added = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO org.translations (id, tenant_id, kind, source_id, part_id, source_hash, language, glossary_number,
                state, created_at, version)
            VALUES ({row.Id}, {tenantId}, {row.Kind.ToString()}, {row.SourceId}, {row.PartId}, {row.SourceHash}, {language},
                {glossary}, {row.State.ToString()}, {row.CreatedAt}, {row.Version})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        if (added > 0)
        {
            Publish(row);
            return row;
        }

        return (await FindAsync(source, language, glossary, cancellationToken))
            .Find(other => other.PartId == part.PartId && other.SourceHash.AsSpan().SequenceEqual(part.Hash)) ?? row;
    }

    private void Publish(Translation row) => events.Publish(
        TranslationDelivery.RequestedEvent, $"{TranslationDelivery.RequestedEvent}:{row.Id}:{row.Version}",
        new TranslationRequested(TranslationRequested.CurrentSchema, row.Id));

    private static bool IsReviewed(TranslationKind kind, TranslationSettings settings) =>
        settings.NeedsReview || TranslationSources.NeedsApproval(kind);

    /// <summary>A machine translation that has to be approved is not shown to a reader, only that it waits.</summary>
    private static Shown Show(Translation row, TranslationSettings settings) =>
        row.State == TranslationState.Machine && IsReviewed(row.Kind, settings)
            ? new Shown(TranslationState.Waiting, null, NotApproved, row)
            : new Shown(row.State, Read(row), row.Code, row);

    private static Dictionary<string, string>? Read(Translation row) =>
        row.Texts is { } texts ? JsonSerializer.Deserialize<Dictionary<string, string>>(texts) : null;

    private static TranslationItem Describe(
        TranslationSubject asked, SourcePart part, string language, string sourceLanguage, Shown shown) => new(
        asked.Kind, asked.Id, part.PartId, shown.State, language, sourceLanguage, VersionOf(part), part.Texts, shown.Texts,
        shown.Code, shown.Row?.Id, shown.Row?.Version);

    private static string VersionOf(SourcePart part) => Convert.ToHexStringLower(part.Hash);

    /// <summary>A person may not lose a code, a name or a number either.</summary>
    private async Task<SortedDictionary<string, string>> CheckAsync(
        SourcePart part, string language, IReadOnlyDictionary<string, string> texts, IReadOnlyList<GlossaryTerm> terms,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        foreach (var name in part.Texts.Keys)
        {
            errors.CheckText($"texts.{name}", texts.GetValueOrDefault(name), LongestText);
        }

        foreach (var name in texts.Keys.Except(part.Texts.Keys))
        {
            errors[$"texts.{name}"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        var kept = await protection.ProtectAsync(part, language, terms, cancellationToken);
        return kept.All(field => field.Value.StandsIn(texts[field.Key]))
            ? new SortedDictionary<string, string>(texts.ToDictionary(), StringComparer.Ordinal)
            : throw new RejectedException(RejectionKind.Conflict, TranslationDelivery.ChangedTerms);
    }

    private sealed record Shown(
        TranslationState State, IReadOnlyDictionary<string, string>? Texts, string? Code, Translation? Row);
}
