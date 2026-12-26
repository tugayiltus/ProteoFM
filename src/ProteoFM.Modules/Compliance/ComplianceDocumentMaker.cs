using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Compliance;

/// <summary>
/// Makes the file of a record and puts it into the store. The place in the store comes from the record, and the file only
/// from what was written down with the approval, so a repeated event gives the same one file.
/// </summary>
internal sealed class ComplianceDocumentMaker(ProteoDbContext context, IObjectStorage storage, TimeProvider clock)
    : IOutboxConsumer
{
    public string Name => "compliance-document";

    public string EventType => ComplianceRecorder.RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var payload = JsonDocument.Parse(message.Payload);
        var id = payload.RootElement.GetProperty("documentId").GetGuid();
        await context.LockComplianceDocumentAsync(id, cancellationToken);
        var row = await context.ComplianceDocuments.SingleAsync(row => row.Id == id, cancellationToken);
        if (row.StoredAt is not null)
        {
            return;
        }

        var content = CompliancePdf.Draw(ComplianceSnapshot.Read(row.Snapshot));
        await storage.PutAsync(row.StorageKey, content, CompliancePdf.ContentType, cancellationToken);
        row.Size = content.Length;
        row.StoredAt = clock.GetUtcNow();
        await context.SaveChangesAsync(cancellationToken);
    }
}
