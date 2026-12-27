using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Translations;

/// <summary>Asks the provider for one translation. This is the only place from which a text leaves the installation.</summary>
public sealed partial class TranslationDelivery(
    ProteoDbContext context, TranslationSources sources, TranslationProtection protection, TranslationSecrets secrets,
    IEnumerable<ITranslationProvider> providers, TrialGate gate, ILogger<TranslationDelivery> logger) : IOutboxConsumer
{
    public const string RequestedEvent = "translation.requested";
    internal const string Unavailable = "translation.unavailable";
    internal const string ChangedTerms = "translation.changed_terms";

    /// <summary>After this many calls the reader learns that it failed, and can ask again.</summary>
    internal const int MostCalls = 3;

    public string Name => "translation-delivery";

    public string EventType => RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var id = JsonSerializer.Deserialize<TranslationRequested>(message.Payload, JsonSerializerOptions.Web)!.TranslationId;
        if (await context.Translations.SingleOrDefaultAsync(
            translation => translation.Id == id && translation.State == TranslationState.Waiting, cancellationToken) is not { } row)
        {
            return;
        }

        if (await FindReadyAsync(row, cancellationToken) is not { } ready)
        {
            context.Remove(row);
            return;
        }

        var texts = await protection.ProtectAsync(ready.Part, row.Language, ready.Terms, cancellationToken);
        SortedDictionary<string, string>? answer = null;
        var code = ChangedTerms;
        try
        {
            answer = await TranslateAsync(row, ready.Settings, ready.Address, texts, cancellationToken);
        }
        catch (Exception error) when (error is HttpRequestException or CryptographicException
            || (error is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            if (error is not DestinationNotApprovedException && message.Attempts < MostCalls)
            {
                throw;
            }

            // The answer of a server can repeat the text, so only the kind of the error is written down.
            LogFailure(row.Id, error.GetType().Name);
            code = Unavailable;
        }

        if (!await HoldAsync(row, ready.Source.WorkOrderId, cancellationToken))
        {
            context.Entry(row).State = EntityState.Detached;
            return;
        }

        // The call takes a while. What was written, handed in or forbidden meanwhile makes the answer worthless.
        if (await FindReadyAsync(row, cancellationToken) is not { } now || now.Source.AuthorId != ready.Source.AuthorId)
        {
            context.Remove(row);
            return;
        }

        row.Version++;
        row.State = answer is null ? TranslationState.Failed : TranslationState.Machine;
        row.Code = answer is null ? code : null;
        row.Texts = answer is null ? null : JsonSerializer.Serialize(answer);
    }

    /// <summary>
    /// Much can change between the question and the answer. What nobody would read any more is neither sent nor stored.
    /// The same holds after a trial, because nobody could turn the sending off any more.
    /// </summary>
    private async Task<Ready?> FindReadyAsync(Translation row, CancellationToken cancellationToken)
    {
        if (!await gate.MayWriteAsync(cancellationToken))
        {
            return null;
        }

        var settings = await context.TranslationSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var source = await sources.LoadAsync(row.Kind, row.SourceId, cancellationToken);
        var part = source?.Parts.SingleOrDefault(candidate => candidate.PartId == row.PartId);
        var glossary = await context.ReadGlossaryAsync(cancellationToken);
        return settings is not { IsOn: true, Address: { } address } || part is null
            || (source!.IsSensitive && !settings.SendsSensitive) || !settings.TargetLanguages.Contains(row.Language)
            || glossary.Number != row.GlossaryNumber || !part.Hash.AsSpan().SequenceEqual(row.SourceHash)
            ? null
            : new Ready(settings, address, source, part, glossary.Terms);
    }

    /// <summary>
    /// Holds the work and then the translation until the result is stored, in the order of the clearing of a person.
    /// </summary>
    /// <returns>False when somebody deleted the translation during the call.</returns>
    private async Task<bool> HoldAsync(Translation row, Guid? workOrderId, CancellationToken cancellationToken)
    {
        if (workOrderId is { } work)
        {
            await context.LockWorkOrderAsync(work, cancellationToken);
        }

        var held = await context.Database.SqlQuery<Guid>(
            $"SELECT id AS \"Value\" FROM org.translations WHERE id = {row.Id} FOR UPDATE").ToListAsync(cancellationToken);
        return held.Count > 0;
    }

    /// <returns>Null when the translation lost something that had to stay.</returns>
    private async Task<SortedDictionary<string, string>?> TranslateAsync(
        Translation row, TranslationSettings settings, string address, IReadOnlyDictionary<string, ProtectedText> texts,
        CancellationToken cancellationToken)
    {
        var worded = texts.Where(text => text.Value.HasWords).ToList();
        var key = settings.ProtectedKey is { } stored ? secrets.Unprotect(row.TenantId, address, stored) : null;
        IReadOnlyList<string> answers = worded.Count == 0
            ? []
            : await providers.Single(provider => provider.Kind == settings.Provider).TranslateAsync(
                new TranslationCall(
                    new Uri(address), key, settings.SourceLanguage, row.Language,
                    [.. worded.Select(text => text.Value.Masked)]),
                cancellationToken);
        var translated = worded.Select(text => text.Key).Zip(answers).ToDictionary(pair => pair.First, pair => pair.Second);
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, text) in texts)
        {
            if (text.Restore(translated.GetValueOrDefault(name, text.Masked)) is not { } restored)
            {
                return null;
            }

            result.Add(name, restored);
        }

        return result;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Translation {TranslationId} failed: {Error}.")]
    private partial void LogFailure(Guid translationId, string error);

    private sealed record Ready(
        TranslationSettings Settings, string Address, SourceText Source, SourcePart Part, IReadOnlyList<GlossaryTerm> Terms);
}

/// <summary>The payload of the event. It names the record only, never a text.</summary>
internal sealed record TranslationRequested(int Schema, Guid TranslationId)
{
    public const int CurrentSchema = 1;
}
