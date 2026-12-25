using System.Text.Json;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>Deletes the content of a file whose record is gone.</summary>
internal sealed class FileContentRemoval(IObjectStorage storage) : IOutboxConsumer
{
    public string Name => "file-content-removal";

    public string EventType => FileService.DeletedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var payload = JsonDocument.Parse(message.Payload);
        var fileId = payload.RootElement.GetProperty("fileId").GetGuid();
        await storage.DeleteAsync(FileService.KeyOf(message.TenantId, fileId), cancellationToken);
        await storage.DeleteAsync(FileService.ThumbnailKeyOf(message.TenantId, fileId), cancellationToken);
    }
}
