using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProteoFM.Images;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Translations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assistance;

/// <summary>Asks the server for a draft. This is the only place from which the words of a suggestion leave.</summary>
public sealed partial class SuggestionDelivery(
    ProteoDbContext context, AssistanceGate gate, IDraftProvider provider, SuggestionGrounds grounds,
    SuggestionOrigins origins, TranslationSources sensitivity, IObjectStorage storage, TimeProvider clock, ILogger<SuggestionDelivery> logger)
    : IOutboxConsumer
{
    public const string RequestedEvent = "suggestion.requested";

    public string Name => "suggestion-delivery";

    public string EventType => RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var order = JsonSerializer.Deserialize<SuggestionRequested>(message.Payload, JsonSerializerOptions.Web)!;
        if (await FindWaitingAsync(order.SuggestionId, cancellationToken) is not { } row)
        {
            return;
        }

        var mainField = row.Fields.First(field => field.Name == SuggestionFields.Steps).SourceField;
        var state = await CheckAsync(row, cancellationToken);
        IReadOnlyList<SuggestedField> drafted = [];
        Guid[] cited = [];
        if (state == AssistanceState.Waiting)
        {
            state = AssistanceState.Failed;
            try
            {
                if (await AskAsync(row, cancellationToken) is ({ } answer, { } choices))
                {
                    drafted = DraftReading.Read(answer, choices, mainField, clock.GetUtcNow());
                    cited = DraftReading.Grounds(answer, choices);
                    state = drafted.Count > 0 ? AssistanceState.Done : AssistanceState.Failed;
                }
            }
            catch (Exception error) when (AssistanceGate.IsOutage(error, cancellationToken))
            {
                if (AssistanceGate.ComesAgain(error, message.Attempts))
                {
                    throw;
                }

                // The answer of a server can repeat the words, so only the kind of the error is written down.
                LogFailure(row.Id, error.GetType().Name);
            }
        }

        // The call takes a while. What a person decided or wrote meanwhile counts more than the answer.
        context.Entry(row).State = EntityState.Detached;
        await context.LockSuggestionAsync(row.Id, cancellationToken);
        if (await FindWaitingAsync(row.Id, cancellationToken) is not { } now)
        {
            return;
        }

        if (state == AssistanceState.Done && await CheckAsync(now, cancellationToken) is var later
            && later != AssistanceState.Waiting)
        {
            state = later;
        }

        now.Draft = state;
        if (state == AssistanceState.Done)
        {
            now.Fields = DraftReading.Merge(now.Fields, drafted);
            now.CitedGrounds = cited;

            // Whoever named the asset had not heard what the picture shows. When it shows that asset, nobody is asked.
            now.IsAssetDecided = now.IsAssetDecided
                && (now.Kind != SuggestionKind.Picture || now.Fields.IdOf(SuggestionFields.Asset) is null
                    || drafted.All(field => field.Name != SuggestionFields.AssetLabel));
            now.CategoryId = now.Fields.IdOf(SuggestionFields.Category);
            now.WorkTypeId = now.Fields.IdOf(SuggestionFields.WorkType);
            now.Version++;
        }
    }

    private Task<Suggestion?> FindWaitingAsync(Guid id, CancellationToken cancellationToken) =>
        context.Suggestions.SingleOrDefaultAsync(
            row => row.Id == id && row.Draft == AssistanceState.Waiting && row.State == SuggestionState.Open,
            cancellationToken);

    private async Task<AssistanceState> CheckAsync(Suggestion row, CancellationToken cancellationToken) =>
        await gate.CheckAsync(
            AssistanceService.Drafting,
            await origins.IsOpenAsync(row.CategoryId, row.WorkTypeId, row.FindingId, row.AlarmId, cancellationToken),
            cancellationToken);

    /// <returns>Null when the picture can never be sent.</returns>
    private async Task<(DraftAnswer Answer, DraftChoices Choices)?> AskAsync(
        Suggestion row, CancellationToken cancellationToken)
    {
        var (isUsable, picture) = await ReadPictureAsync(row, cancellationToken);
        if (!isUsable)
        {
            return null;
        }

        // A type that the person may not see would hide the suggestion from them.
        var limits = await context.ReadLimitsAsync(row.CreatedBy, cancellationToken);
        var types = (await sensitivity.OpenTypes.Join(
                    context.WorkTypes.Where(type => type.IsActive), id => id, type => type.Id,
                    (_, type) => new { type.Id, Name = type.Name ?? type.Key! })
                .ToListAsync(cancellationToken))
            .Where(type => limits?.Contains(type.Id) != false).Select(type => new DraftOption(type.Id, type.Name)).ToList();
        var categories = await context.RequestCategories.Where(category => category.IsActive && !category.IsSensitive)
            .Select(category => new DraftOption(category.Id, category.Name)).ToListAsync(cancellationToken);
        var departments = await context.Departments.Where(department => department.IsActive)
            .Select(department => new DraftOption(department.Id, department.Name)).ToListAsync(cancellationToken);

        // The work can have become sensitive after the offer.
        var known = await grounds.OnlyOpenAsync(
            await grounds.LoadAsync(row.OfferedGrounds, row.FacilityId, cancellationToken), cancellationToken);

        var server = await gate.OpenAsync(AssistanceService.Drafting, cancellationToken);
        var answer = await provider.DraftAsync(
            new DraftCall(
                server.Address, server.Key,
                new DraftQuestion(
                    row.Language, row.SourceText, picture, types, categories, departments,
                    [.. known.Select(ground => new DraftGround(ground.Id, ground.Title, ground.Text))])),
            cancellationToken);
        return (answer, new DraftChoices(
            IdsOf(types), IdsOf(categories), IdsOf(departments), known.Select(ground => ground.Id).ToHashSet()));
    }

    /// <summary>The small picture is enough to see what is wrong, and it has no place and no device in it.</summary>
    private async Task<(bool IsUsable, DraftPicture? Picture)> ReadPictureAsync(
        Suggestion row, CancellationToken cancellationToken)
    {
        if (row.FileId is null)
        {
            return (row.Kind != SuggestionKind.Picture, null);
        }

        var file = await context.Files.AsNoTracking().SingleAsync(found => found.Id == row.FileId, cancellationToken);
        if (file.ScanState is FileScanState.Refused or FileScanState.Uncheckable)
        {
            return (false, null);
        }

        if (file.ScanState != FileScanState.Clean)
        {
            throw new FileNotCheckedException();
        }

        if (file.PreviewSize is null || await storage.OpenAsync(
            FileService.ThumbnailKeyOf(file.TenantId, file.Id), cancellationToken) is not { } content)
        {
            return (false, null);
        }

        await using (content)
        {
            using var picture = new MemoryStream();
            await content.CopyToAsync(picture, cancellationToken);
            return (true, new DraftPicture(ImageProtocol.PreviewType, Convert.ToBase64String(picture.ToArray())));
        }
    }

    private static HashSet<Guid> IdsOf(IEnumerable<DraftOption> options) => options.Select(option => option.Id).ToHashSet();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The draft of suggestion {SuggestionId} failed: {Error}.")]
    private partial void LogFailure(Guid suggestionId, string error);
}

/// <summary>The payload of the event. It names the record only, never a word.</summary>
internal sealed record SuggestionRequested(int Schema, Guid SuggestionId)
{
    public const int CurrentSchema = 1;
}
