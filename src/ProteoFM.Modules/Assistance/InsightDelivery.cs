using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <summary>
/// Sends the facts of a run to the server of the organization and keeps its possible explanations (ADR-0085). It sends what
/// the person saw in the preview and reads nothing else from the source.
/// </summary>
public sealed partial class InsightDelivery(
    ProteoDbContext context, AssistanceGate gate, InsightOrigins origins, IDraftProvider provider,
    ILogger<InsightDelivery> logger) : IOutboxConsumer
{
    public const string RequestedEvent = "insight.requested";

    public string Name => "insight-explanation";

    public string EventType => RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var order = JsonSerializer.Deserialize<InsightRequested>(message.Payload, JsonSerializerOptions.Web)!;
        if (await FindWaitingAsync(order.RunId, cancellationToken) is not { } row)
        {
            return;
        }

        var state = await CheckAsync(row, cancellationToken);
        List<string> explanations = [];
        string? model = null;
        if (state == AnalysisState.Waiting)
        {
            state = AnalysisState.Failed;
            try
            {
                var server = await gate.OpenAsync(AssistanceService.Explanation, cancellationToken);
                var answer = await provider.DraftAsync(
                    new DraftCall(
                        server.Address, server.Key,
                        new DraftQuestion(row.Language, InsightTexts.Prompt(row.Language, row.Facts), null, [], [], [], [])
                        {
                            Purpose = DraftQuestion.Explanation,
                        }),
                    cancellationToken);
                explanations = [.. InsightReading.Read(answer)];
                model = string.IsNullOrWhiteSpace(answer.Model) ? null : FieldChecks.Cut(answer.Model.Trim(), Lengths.Name);
                state = explanations.Count == 0
                    ? AnalysisState.Failed
                    : explanations.TrueForAll(text => InsightReading.HasOnlyKnownNumbers(text, row.Facts))
                        ? AnalysisState.Done
                        : AnalysisState.Refused;
            }
            catch (Exception error) when (AssistanceGate.IsOutage(error, cancellationToken))
            {
                if (error is not DestinationNotApprovedException && message.Attempts < AssistanceGate.MostCalls)
                {
                    throw;
                }

                // The answer of a server can repeat the data, so only the kind of the error is written down.
                LogFailure(row.Id, error.GetType().Name);
            }
        }

        // The call takes a while. What the person decided meanwhile counts more than the answer.
        context.Entry(row).State = EntityState.Detached;
        await context.LockAnalysisAsync(row.Id, cancellationToken);
        if (await FindWaitingAsync(row.Id, cancellationToken) is not { } now)
        {
            return;
        }

        if (state is AnalysisState.Done or AnalysisState.Refused
            && await CheckAsync(now, cancellationToken) is var later && later != AnalysisState.Waiting)
        {
            state = later;
        }

        now.State = state;
        now.Model = state is AnalysisState.Done or AnalysisState.Refused ? model : null;
        now.Refusal = state == AnalysisState.Refused ? InsightRefusal.UnknownNumber : null;
        if (state == AnalysisState.Done)
        {
            now.Explanations = explanations;
            now.Text = string.Join('\n', explanations);
        }

        now.Version++;
    }

    private Task<AnalysisRun?> FindWaitingAsync(Guid id, CancellationToken cancellationToken) =>
        context.AnalysisRuns.SingleOrDefaultAsync(
            row => row.Id == id && row.State == AnalysisState.Waiting && row.Decision == InsightDecision.Open,
            cancellationToken);

    private async Task<AnalysisState> CheckAsync(AnalysisRun row, CancellationToken cancellationToken) =>
        await gate.CheckAsync(
            AssistanceService.Explanation,
            await origins.IsOpenAsync(
                new InsightOrigin(row.WorkIds, row.ProcedureIds, row.IsOriginKnown), cancellationToken),
            cancellationToken) switch
        {
            AssistanceState.Waiting => AnalysisState.Waiting,
            AssistanceState.Withheld => AnalysisState.Withheld,
            _ => AnalysisState.Off,
        };

    [LoggerMessage(LogLevel.Warning, "The explanation {RunId} got no answer: {Error}.")]
    private partial void LogFailure(Guid runId, string error);
}
