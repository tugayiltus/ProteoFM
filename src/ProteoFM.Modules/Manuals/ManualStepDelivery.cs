using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Manuals;

/// <summary>Asks the server for the steps of a manual. This is the only place from which a manual leaves.</summary>
public sealed partial class ManualStepDelivery(
    ProteoDbContext context, AssistanceGate gate, IDraftProvider provider, IObjectStorage storage, TimeProvider clock,
    ILogger<ManualStepDelivery> logger) : IOutboxConsumer
{
    public const string RequestedEvent = "manual_steps.requested";

    public string Name => "manual-step-delivery";

    public string EventType => RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var order = JsonSerializer.Deserialize<ManualStepsRequested>(message.Payload, JsonSerializerOptions.Web)!;
        if (await FindWaitingAsync(order.SuggestionId, cancellationToken) is not { } row)
        {
            return;
        }

        List<SuggestedStep> steps = [];
        var state = await CheckAsync(row, cancellationToken);
        if (state == AssistanceState.Waiting)
        {
            state = AssistanceState.Failed;
            try
            {
                if (await AskAsync(row, cancellationToken) is { } found)
                {
                    // An answer without a usable step is an answer: the manual says nothing that can be looked up.
                    steps = found;
                    state = AssistanceState.Done;
                }
            }
            catch (Exception error) when (AssistanceGate.IsOutage(error, cancellationToken))
            {
                if (AssistanceGate.ComesAgain(error, message.Attempts))
                {
                    throw;
                }

                // The answer of a server can repeat the manual, so only the kind of the error is written down.
                LogFailure(row.Id, error.GetType().Name);
            }
        }

        // The call takes a while. Somebody can have withdrawn the manual or turned the help off meanwhile.
        context.Entry(row).State = EntityState.Detached;
        await context.LockManualSuggestionAsync(row.Id, cancellationToken);
        if (await FindWaitingAsync(row.Id, cancellationToken) is not { } now)
        {
            return;
        }

        if (state == AssistanceState.Done && await CheckAsync(now, cancellationToken) is var later
            && later != AssistanceState.Waiting)
        {
            state = later;
        }

        now.State = state;
        if (state == AssistanceState.Done)
        {
            now.Steps = steps;
        }

        now.Version++;
    }

    private Task<ManualSuggestion?> FindWaitingAsync(Guid id, CancellationToken cancellationToken) =>
        context.ManualSuggestions.SingleOrDefaultAsync(
            row => row.Id == id && row.State == AssistanceState.Waiting, cancellationToken);

    /// <summary>A manual that is not in force gives no steps, so nothing is sent and nothing is kept.</summary>
    private async Task<AssistanceState> CheckAsync(ManualSuggestion row, CancellationToken cancellationToken)
    {
        var state = await gate.CheckAsync(AssistanceService.ManualSteps, isOpen: true, cancellationToken);
        return state == AssistanceState.Waiting
            && !(await FindManualAsync(row, cancellationToken)).IsInForce(await context.TodayAsync(clock, cancellationToken))
                ? AssistanceState.Failed
                : state;
    }

    private Task<Manual> FindManualAsync(ManualSuggestion row, CancellationToken cancellationToken) =>
        context.Manuals.AsNoTracking().SingleAsync(manual => manual.Id == row.ManualId, cancellationToken);

    /// <returns>Null when the file can never be sent.</returns>
    private async Task<List<SuggestedStep>?> AskAsync(ManualSuggestion row, CancellationToken cancellationToken)
    {
        var manual = await FindManualAsync(row, cancellationToken);
        if (await ReadFileAsync(manual, cancellationToken) is not { } content)
        {
            return null;
        }

        var server = await gate.OpenAsync(AssistanceService.ManualSteps, cancellationToken);
        var answer = await provider.DraftAsync(
            new DraftCall(
                server.Address, server.Key,
                new DraftQuestion(row.Language, manual.Title, null, [], [], [], [])
                {
                    Purpose = DraftQuestion.ManualSteps,
                    Document = new DraftDocument(
                        FileKinds.Pdf, content, manual.Manufacturer, manual.Model, manual.Edition, manual.PageCount),
                }),
            cancellationToken);
        return answer.Steps is null
            ? throw new HttpRequestException("The answer has no steps.")
            : ManualStepReading.Read(answer, manual.PageCount);
    }

    private async Task<string?> ReadFileAsync(Manual manual, CancellationToken cancellationToken)
    {
        var file = await context.Files.AsNoTracking()
            .SingleOrDefaultAsync(found => found.Id == manual.FileId, cancellationToken);
        if (file?.ScanState != FileScanState.Clean
            || await storage.OpenAsync(FileService.KeyOf(file.TenantId, file.Id), cancellationToken) is not { } content)
        {
            return null;
        }

        await using (content)
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, cancellationToken);
            return Convert.ToBase64String(copy.ToArray());
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The steps of manual suggestion {SuggestionId} failed: {Error}.")]
    private partial void LogFailure(Guid suggestionId, string error);
}

/// <summary>The payload of the event. It names the record only, never a word.</summary>
internal sealed record ManualStepsRequested(int Schema, Guid SuggestionId)
{
    public const int CurrentSchema = 1;
}
