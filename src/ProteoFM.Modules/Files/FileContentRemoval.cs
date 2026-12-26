using System.Text.Json;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Writes down that the content of a file has to go, because its record is gone. An outage of the store cannot use up
/// the attempts of the event this way.
/// </summary>
internal sealed class FileContentRemoval(ProteoDbContext context, TimeProvider clock) : IOutboxConsumer
{
    public string Name => "file-content-removal";

    public string EventType => FileService.DeletedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var payload = JsonDocument.Parse(message.Payload);
        var fileId = payload.RootElement.GetProperty("fileId").GetGuid();

        // Events from before the scanner do not have it.
        var now = clock.GetUtcNow();
        var dueAt = payload.RootElement.TryGetProperty("keepUntil", out var end) && end.ValueKind != JsonValueKind.Null
            ? end.GetDateTimeOffset()
            : now;
        await FileCleanup.WriteDownAsync(context, message.TenantId, fileId, now, dueAt, cancellationToken);
    }
}
