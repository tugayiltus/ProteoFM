using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// Books one line in the ledger of an outside system. The row is locked until the answer is written down, so two workers never
/// send the same line at once. An answer that got lost leaves the line failed, and it goes out again under the same key.
/// </summary>
public sealed partial class LedgerDelivery(
    ProteoDbContext context, ILedgerAdapter adapter, EventRecorder events, TimeProvider clock,
    ILogger<LedgerDelivery> logger) : IOutboxConsumer
{
    public const string RequestedEvent = "ledger.requested";

    private static readonly TimeSpan MostTime = TimeSpan.FromSeconds(30);

    public string Name => "ledger-delivery";

    public string EventType => RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var id = JsonSerializer.Deserialize<LedgerEvent>(message.Payload, JsonSerializerOptions.Web)!.LineId;

        // The policies of the worker also show what is due in other organizations.
        var rows = await context.LedgerLines.FromSql(
            $"SELECT * FROM org.ledger_lines WHERE tenant_id = {message.TenantId} AND id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (rows is not [{ State: LedgerState.Waiting } line])
        {
            // An earlier attempt of the same event was enough.
            return;
        }

        string? firstNumber = null;
        if (line.CorrectsId is { } firstId)
        {
            // Whoever books the first line at this moment is waited for. When it is accepted, it asks for this one again.
            var first = await context.LedgerLines.FromSql(
                $"SELECT * FROM org.ledger_lines WHERE tenant_id = {message.TenantId} AND id = {firstId} FOR SHARE")
                .AsNoTracking().SingleAsync(cancellationToken);
            if (first.State != LedgerState.Accepted)
            {
                return;
            }

            firstNumber = first.AcceptanceNumber;
        }

        await SendAsync(line, firstNumber, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Asks the worker to send the line in the state that it has now.</summary>
    internal static void Request(EventRecorder events, LedgerLine line) =>
        events.Publish(RequestedEvent, $"ledger:{line.Id}:{line.Version}", new LedgerEvent(line.Id));

    internal static void Repeat(EventRecorder events, LedgerLine line)
    {
        (line.State, line.Problem, line.NextTryAt) = (LedgerState.Waiting, null, null);
        line.Version++;
        Request(events, line);
    }

    private async Task SendAsync(LedgerLine line, string? firstNumber, CancellationToken cancellationToken)
    {
        var connector = await context.Connectors.AsNoTracking().SingleAsync(
            row => row.TenantId == line.TenantId && row.Id == line.ConnectorId, cancellationToken);
        line.Attempts++;
        line.Version++;
        if (!connector.IsOpenAt(clock.GetUtcNow()) || !connector.Has(IntegrationScope.BookCosts)
            || !connector.FacilityIds.Contains(line.FacilityId))
        {
            (line.State, line.Problem) = (LedgerState.Failed, LedgerProblem.ConnectionEnded);
            return;
        }

        var posting = await DescribeAsync(line, connector.SourceSystem, firstNumber, cancellationToken);
        LedgerAnswer answer;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(MostTime);
            answer = await adapter.BookAsync(posting, limit.Token);
            if (answer.Refusal is null && answer.Number is not { Length: > 0 and <= Lengths.Key })
            {
                throw new InvalidOperationException("The ledger took a line and gave it no number that can be kept.");
            }
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            // Rethrown, the error would take the history of the line away with the transaction.
            LogFailure(logger, line.Id, error.GetBaseException().GetType().Name, error.StackTrace);
            (line.State, line.Problem) = (LedgerState.Failed, LedgerProblem.NoAnswer);
            line.NextTryAt = WebhookDelivery.NextTry(line.Attempts, clock.GetUtcNow());
            return;
        }

        line.AnsweredAt = clock.GetUtcNow();
        if (answer.Refusal is { } reason)
        {
            (line.State, line.Problem) = (LedgerState.Refused, reason);
            return;
        }

        (line.State, line.AcceptanceNumber) = (LedgerState.Accepted, answer.Number);
        var corrections = await context.LedgerLines.AsNoTracking()
            .Where(row => row.TenantId == line.TenantId && row.CorrectsId == line.Id && row.State == LedgerState.Waiting)
            .ToListAsync(cancellationToken);
        foreach (var correction in corrections)
        {
            // The first event of the correction found that its line was not accepted yet.
            events.Publish(
                RequestedEvent, $"ledger:{correction.Id}:after:{line.Id}", new LedgerEvent(correction.Id));
        }
    }

    private async Task<LedgerPosting> DescribeAsync(
        LedgerLine line, string sourceSystem, string? firstNumber, CancellationToken cancellationToken)
    {
        var cost = await context.CostEntries.AsNoTracking().SingleAsync(
            row => row.TenantId == line.TenantId && row.Id == line.CostEntryId, cancellationToken);
        var work = await context.WorkOrders.AsNoTracking().SingleAsync(
            row => row.TenantId == line.TenantId && row.Id == cost.WorkOrderId, cancellationToken);
        return new LedgerPosting(
            line.Id, sourceSystem, work.Number, KindOf(cost), cost.CostOn, line.Quantity, line.Unit, cost.Amount,
            cost.Currency, line.CostCentre, firstNumber);
    }

    internal static LedgerLineKind KindOf(CostEntry cost) => cost switch
    {
        { ReversesId: not null } => LedgerLineKind.Correction,
        { Kind: CostKind.Labour } => LedgerLineKind.Labour,
        { Kind: CostKind.Part, Amount: < 0 } => LedgerLineKind.Return,
        { Kind: CostKind.Part } => LedgerLineKind.Issue,
        { Kind: CostKind.OutsideService } => LedgerLineKind.OutsideService,
        _ => throw new InvalidOperationException($"The line of cost {cost.Id} does not go into a ledger."),
    };

    [LoggerMessage(LogLevel.Warning, "Line {Id} could not be booked in an outside ledger: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
