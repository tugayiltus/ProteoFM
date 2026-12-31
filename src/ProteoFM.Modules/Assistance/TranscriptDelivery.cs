using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <summary>Sends one recording to the server that writes it out. This is the only place from which a sound leaves.</summary>
public sealed partial class TranscriptDelivery(
    ProteoDbContext context, AssistanceGate gate, ITranscriptionProvider provider, IObjectStorage storage,
    ILogger<TranscriptDelivery> logger) : IOutboxConsumer
{
    public const string RequestedEvent = "transcript.requested";

    public string Name => "transcript-delivery";

    public string EventType => RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var order = JsonSerializer.Deserialize<TranscriptRequested>(message.Payload, JsonSerializerOptions.Web)!;
        if (await FindWaitingAsync(order.TranscriptId, cancellationToken) is not { } row)
        {
            return;
        }

        var state = await CheckAsync(order, cancellationToken);
        string? words = null;
        if (state == AssistanceState.Waiting)
        {
            state = AssistanceState.Failed;
            try
            {
                words = await TranscribeAsync(row, cancellationToken);
                state = words is null ? AssistanceState.Failed : AssistanceState.Done;
            }
            catch (Exception error) when (AssistanceGate.IsOutage(error, cancellationToken))
            {
                if (error is not DestinationNotApprovedException && message.Attempts < AssistanceGate.MostCalls)
                {
                    throw;
                }

                // The answer of a server can repeat the words, so only the kind of the error is written down.
                LogFailure(row.Id, error.GetType().Name);
            }
        }

        // The call takes a while. What was sent, deleted or forbidden meanwhile makes the answer worthless.
        context.Entry(row).State = EntityState.Detached;
        if (!await context.LockTranscriptAsync(row.Id, cancellationToken)
            || await FindWaitingAsync(row.Id, cancellationToken) is not { } now)
        {
            return;
        }

        if (state == AssistanceState.Done && await CheckAsync(order, cancellationToken) is var later
            && later != AssistanceState.Waiting)
        {
            (state, words) = (later, null);
        }

        now.State = state;
        now.MachineText = words;
        if (words is not null && now.Text is null)
        {
            // The words of the person come first, and somebody who writes them at this moment is not disturbed.
            now.Text = words;
            now.Version++;
        }
    }

    private Task<Transcript?> FindWaitingAsync(Guid id, CancellationToken cancellationToken) =>
        context.Transcripts.SingleOrDefaultAsync(
            row => row.Id == id && row.State == AssistanceState.Waiting && row.WorkOrderId == null, cancellationToken);

    private async Task<AssistanceState> CheckAsync(TranscriptRequested order, CancellationToken cancellationToken) =>
        await gate.CheckAsync(
            AssistanceService.Transcription, await gate.IsOpenAsync(order.CategoryId, cancellationToken), cancellationToken);

    /// <returns>Null when the recording can never be sent.</returns>
    private async Task<string?> TranscribeAsync(Transcript row, CancellationToken cancellationToken)
    {
        var file = await context.Files.AsNoTracking().SingleOrDefaultAsync(found => found.Id == row.FileId, cancellationToken);
        if (file?.ScanState is null or FileScanState.Refused or FileScanState.Uncheckable)
        {
            return null;
        }

        if (file.ScanState != FileScanState.Clean)
        {
            throw new HttpRequestException("The recording is not checked yet.");
        }

        var server = await gate.OpenAsync(AssistanceService.Transcription, cancellationToken);
        if (await storage.OpenAsync(FileService.KeyOf(file.TenantId, file.Id), cancellationToken) is not { } content)
        {
            return null;
        }

        await using (content)
        {
            using var sound = new MemoryStream();
            await content.CopyToAsync(sound, cancellationToken);
            return await provider.TranscribeAsync(
                new TranscriptionCall(server.Address, server.Key, row.Language, file.ContentType, sound.ToArray()),
                cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Transcript {TranscriptId} failed: {Error}.")]
    private partial void LogFailure(Guid transcriptId, string error);
}

/// <summary>The payload of the event. It names the records only, never a word.</summary>
/// <param name="CategoryId">What the person said the recording is about. It decides only whether it may be sent.</param>
internal sealed record TranscriptRequested(int Schema, Guid TranscriptId, Guid? CategoryId)
{
    public const int CurrentSchema = 1;
}
