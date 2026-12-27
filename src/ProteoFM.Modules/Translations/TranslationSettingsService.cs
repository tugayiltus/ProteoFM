using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Translations;

/// <summary>How the organization translates. The access key itself never comes back.</summary>
/// <param name="IsOn">Off means that everybody reads the originals and nothing leaves the installation.</param>
/// <param name="SourceLanguage">The language that people of the organization write in.</param>
/// <param name="TargetLanguages">The languages that texts are translated into.</param>
/// <param name="Provider">The kind of server.</param>
/// <param name="Address">Its base address. The operator has to approve the host.</param>
/// <param name="HasKey">Whether an access key is stored.</param>
/// <param name="NeedsReview">Whether a person approves every translation. Instructions always need it.</param>
/// <param name="SendsSensitive">Whether the server may see sensitive categories, incidents and hidden kinds of work.</param>
/// <param name="GlossaryNumber">The newest version of the glossary, or 0 before the first.</param>
/// <param name="Version">Has to come back with a change. 0 before the first.</param>
public sealed record TranslationSettingsItem(
    bool IsOn, string SourceLanguage, IReadOnlyList<string> TargetLanguages, TranslationProviderKind Provider,
    string? Address, bool HasKey, bool NeedsReview, bool SendsSensitive, int GlossaryNumber, int Version);

/// <summary>Replaces the settings.</summary>
/// <param name="Key">Null keeps the stored key while the address stays the same. An empty text removes it.</param>
public sealed record TranslationSettingsChange(
    [property: JsonRequired] bool IsOn, [property: JsonRequired] string SourceLanguage,
    [property: JsonRequired] IReadOnlyList<string> TargetLanguages,
    [property: JsonRequired] TranslationProviderKind Provider, string? Address, string? Key,
    [property: JsonRequired] bool NeedsReview, [property: JsonRequired] bool SendsSensitive,
    [property: JsonRequired] int Version);

/// <param name="Term">A word or a group of words in the source language.</param>
/// <param name="Texts">What stands for it in each language. In every other language it stays as it is.</param>
public sealed record GlossaryTerm(
    [property: JsonRequired] string Term, [property: JsonRequired] IReadOnlyDictionary<string, string> Texts);

/// <param name="Number">The version, or 0 before the first.</param>
/// <param name="Terms">All its terms.</param>
/// <param name="PublishedAt">Null before the first version.</param>
public sealed record Glossary(int Number, IReadOnlyList<GlossaryTerm> Terms, DateTimeOffset? PublishedAt);

/// <summary>Publishes the next version.</summary>
/// <param name="Number">The version that the change started from.</param>
public sealed record GlossaryChange(
    [property: JsonRequired] int Number, [property: JsonRequired] IReadOnlyList<GlossaryTerm> Terms);

/// <summary>Keeps the settings and the glossary of the translation (ADR-0070).</summary>
public sealed class TranslationSettingsService(
    ProteoDbContext context, OrganizationAccess access, ApprovedDestinations destinations, TranslationSecrets secrets,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    internal const int MostTerms = 500;
    internal const int LongestAddress = 500;
    internal const int LongestKey = 500;
    private const string Subject = "organization";
    private const string VersionConflict = "version.conflict";
    private static readonly string[] Required = ["required"];
    private static readonly string[] NotSupported = ["not_supported"];

    public Task<TranslationSettingsItem> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageOrgSettings, async token => Describe(
            await context.TranslationSettings.AsNoTracking().SingleOrDefaultAsync(token),
            await context.ReadGlossaryNumberAsync(token)), cancellationToken);

    public Task<TranslationSettingsItem> UpdateAsync(
        ActiveSession active, TranslationSettingsChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var address = Check(change);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageOrgSettings, token);
            var row = await context.TranslationSettings.SingleOrDefaultAsync(token);
            if (change.Version != (row?.Version ?? 0))
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            if (row is null)
            {
                row = new TranslationSettings
                {
                    TenantId = active.TenantId,
                    SourceLanguage = change.SourceLanguage,
                    TargetLanguages = [],
                    Provider = change.Provider,
                };
                context.Add(row);
            }
            else
            {
                row.Version++;
            }

            // A key must never reach a server that it was not entered for.
            if (change.Key is not null || row.Address != address)
            {
                row.ProtectedKey = address is null || string.IsNullOrEmpty(change.Key)
                    ? null
                    : secrets.Protect(active.TenantId, address, change.Key);
            }

            row.IsOn = change.IsOn;
            row.SourceLanguage = change.SourceLanguage;
            row.TargetLanguages = [.. change.TargetLanguages.Order(StringComparer.Ordinal)];
            row.Provider = change.Provider;
            row.Address = address;
            row.NeedsReview = change.NeedsReview;
            row.SendsSensitive = change.SendsSensitive;
            events.Audit(
                "translation.settings_changed", Subject, active.TenantId, active.UserId,
                new { row.IsOn, row.NeedsReview, row.SendsSensitive });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(VersionConflict, token);
            return Describe(row, await context.ReadGlossaryNumberAsync(token));
        }, cancellationToken);
    }

    public Task<Glossary> ReadGlossaryAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageOrgSettings, async token => await context.ReadGlossaryAsync(token), cancellationToken);

    public Task<Glossary> PublishGlossaryAsync(
        ActiveSession active, GlossaryChange change, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        CheckTerms(change.Terms);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageOrgSettings, token);
            if (change.Number != await context.ReadGlossaryNumberAsync(token))
            {
                throw new RejectedException(RejectionKind.Conflict, VersionConflict);
            }

            IReadOnlyList<GlossaryTerm> terms =
            [
                .. change.Terms.Select(term => new GlossaryTerm(
                    term.Term.Trim(), term.Texts.ToDictionary(text => text.Key, text => text.Value.Trim()))),
            ];
            var row = new TranslationGlossary
            {
                TenantId = active.TenantId,
                Number = change.Number + 1,
                Terms = JsonSerializer.Serialize(terms, JsonSerializerOptions.Web),
                PublishedBy = active.UserId,
                PublishedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("translation.glossary_published", Subject, active.TenantId, active.UserId, new { row.Number });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(VersionConflict, token);
            return new Glossary(row.Number, terms, row.PublishedAt);
        }, cancellationToken);
    }

    private static TranslationSettingsItem Describe(TranslationSettings? row, int glossary) => row is null
        ? new TranslationSettingsItem(
            false, Languages.Default, [], TranslationProviderKind.LibreTranslate, null, false, false, false, glossary, 0)
        : new TranslationSettingsItem(
            row.IsOn, row.SourceLanguage, row.TargetLanguages, row.Provider, row.Address, row.ProtectedKey is not null,
            row.NeedsReview, row.SendsSensitive, glossary, row.Version);

    /// <returns>The address as it is stored.</returns>
    private string? Check(TranslationSettingsChange change)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Languages.IsSupported(change.SourceLanguage))
        {
            errors["sourceLanguage"] = NotSupported;
        }

        var targets = change.TargetLanguages ?? [];
        if (targets.Any(language => !Languages.IsSupported(language) || language == change.SourceLanguage)
            || targets.Distinct(StringComparer.Ordinal).Count() != targets.Count)
        {
            errors["targetLanguages"] = NotSupported;
        }
        else if (change.IsOn && targets.Count == 0)
        {
            errors["targetLanguages"] = Required;
        }

        if (!Enum.IsDefined(change.Provider))
        {
            errors["provider"] = NotSupported;
        }

        errors.CheckOptionalText("key", change.Key, LongestKey);
        errors.CheckOptionalText("address", change.Address, LongestAddress);
        var address = string.IsNullOrWhiteSpace(change.Address) ? null : change.Address.Trim();
        if (address is null)
        {
            if (change.IsOn)
            {
                errors["address"] = Required;
            }
        }
        else if (!errors.ContainsKey("address"))
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || !ApprovedDestinations.IsWebAddress(uri)
                || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            {
                errors["address"] = ["invalid"];
            }
            else if (!destinations.Allows(uri))
            {
                errors["address"] = ["destination_not_approved"];
            }
        }

        RejectedException.ThrowIfAny(errors);
        return address;
    }

    private static void CheckTerms(IReadOnlyList<GlossaryTerm>? terms)
    {
        var errors = new Dictionary<string, string[]>();
        if (terms is null || terms.Count > MostTerms)
        {
            errors["terms"] = NotSupported;
            RejectedException.ThrowIfAny(errors);
            return;
        }

        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (index, term) in terms.Index())
        {
            var field = $"terms[{index}]";
            errors.CheckText($"{field}.term", term?.Term, Lengths.Name);
            if (term?.Texts is null)
            {
                errors[$"{field}.texts"] = Required;
                continue;
            }

            // Two entries for one word would leave open which of them counts.
            if (!string.IsNullOrWhiteSpace(term.Term) && !known.Add(term.Term.Trim()))
            {
                errors[$"{field}.term"] = ["invalid"];
            }

            foreach (var (language, text) in term.Texts)
            {
                errors.CheckText($"{field}.texts.{language}", text, Lengths.Name);
                errors.CheckOptionalLanguage($"{field}.texts.{language}", language);
            }
        }

        RejectedException.ThrowIfAny(errors);
    }
}

internal static class GlossaryReads
{
    public static Task<int> ReadGlossaryNumberAsync(this ProteoDbContext context, CancellationToken cancellationToken) =>
        context.TranslationGlossaries.Select(row => row.Number).OrderByDescending(number => number)
            .FirstOrDefaultAsync(cancellationToken);

    public static async Task<Glossary> ReadGlossaryAsync(this ProteoDbContext context, CancellationToken cancellationToken) =>
        await context.TranslationGlossaries.AsNoTracking().OrderByDescending(row => row.Number)
            .FirstOrDefaultAsync(cancellationToken) is { } row
            ? new Glossary(
                row.Number, JsonSerializer.Deserialize<List<GlossaryTerm>>(row.Terms, JsonSerializerOptions.Web)!, row.PublishedAt)
            : new Glossary(0, [], null);
}
