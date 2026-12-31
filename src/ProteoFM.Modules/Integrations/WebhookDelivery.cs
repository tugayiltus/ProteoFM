using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// Sends one message to an outside system. What fails is repeated after growing waits and then stays in the queue of errors,
/// where a person can repeat it.
/// </summary>
public sealed partial class WebhookDelivery(
    ProteoDbContext context, WebhookClient client, WebhookSecrets secrets, TimeProvider clock,
    ILogger<WebhookDelivery> logger) : IOutboxConsumer
{
    public const string RequestedEvent = "delivery.requested";

    /// <summary>Said in place of the kind of an error when the connection has no address any more.</summary>
    public const string NoAddress = "NoAddress";

    /// <summary>Said in place of the kind of an error when the connection was closed or its time is over.</summary>
    public const string ConnectorEnded = "ConnectorEnded";

    internal const int MostAttempts = 6;
    private const int GrowingWait = 4;
    private const int MostExtraPercent = 20;
    private static readonly TimeSpan FirstWait = TimeSpan.FromMinutes(1);

    public string Name => "webhook-delivery";

    public string EventType => RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var id = JsonSerializer.Deserialize<DeliveryEvent>(message.Payload, JsonSerializerOptions.Web)!.DeliveryId;

        // The policies of the worker also show what is due in other organizations.
        var rows = await context.Deliveries.FromSql(
            $"SELECT * FROM org.deliveries WHERE tenant_id = {message.TenantId} AND id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (rows is not [{ State: DeliveryState.Waiting } delivery])
        {
            // An earlier attempt of the same event was enough.
            return;
        }

        await DeliverAsync(delivery, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task DeliverAsync(Delivery delivery, CancellationToken cancellationToken)
    {
        var connector = await context.Connectors.AsNoTracking().SingleAsync(
            row => row.TenantId == delivery.TenantId && row.Id == delivery.ConnectorId, cancellationToken);
        delivery.Attempts++;
        delivery.Version++;
        (delivery.AnswerStatus, delivery.Answer) = (null, null);
        if (!connector.IsOpenAt(clock.GetUtcNow()))
        {
            (delivery.State, delivery.LastError) = (DeliveryState.Failed, ConnectorEnded);
            return;
        }

        if (connector is not { WebhookAddress: { } address, WebhookSecret: { } kept })
        {
            (delivery.State, delivery.LastError) = (DeliveryState.Failed, NoAddress);
            return;
        }

        try
        {
            var signature = WebhookSecrets.Sign(
                secrets.Unprotect(connector.TenantId, connector.Id, address, kept), clock.GetUtcNow(), delivery.Payload);
            var answer = await client.SendAsync(new Uri(address), delivery, signature, cancellationToken);
            (delivery.AnswerStatus, delivery.Answer) = (answer.Status, answer.Text);
            if (answer.IsGood)
            {
                (delivery.State, delivery.LastError, delivery.SentAt) = (DeliveryState.Sent, null, clock.GetUtcNow());
                return;
            }

            Fail(delivery, string.Create(CultureInfo.InvariantCulture, $"Http{answer.Status}"));
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            // Rethrown, the error would take the history of the message away with the transaction.
            var cause = error.GetBaseException().GetType().Name;
            LogFailure(logger, delivery.Id, cause, error.StackTrace);
            Fail(delivery, cause);
        }
    }

    private void Fail(Delivery delivery, string cause)
    {
        delivery.State = DeliveryState.Failed;
        delivery.LastError = cause;
        delivery.NextTryAt = NextTry(delivery.Attempts, clock.GetUtcNow());
    }

    /// <summary>Empty after the last attempt. From then on a person decides.</summary>
    internal static DateTimeOffset? NextTry(int attempts, DateTimeOffset now) => attempts < MostAttempts
        ? now + (WaitAfter(attempts) * (1 + (RandomNumberGenerator.GetInt32(MostExtraPercent) / 100d)))
        : null;

    /// <summary>A little is added by chance, so that not every message comes back in the same second.</summary>
    internal static TimeSpan WaitAfter(int attempts) => FirstWait * Math.Pow(GrowingWait, attempts - 1);

    [LoggerMessage(LogLevel.Warning, "Message {Id} to an outside system could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
