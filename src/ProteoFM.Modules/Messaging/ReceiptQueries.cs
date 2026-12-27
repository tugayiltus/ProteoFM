using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Messaging;

internal static class ReceiptQueries
{
    /// <summary>Moves the mark forward. Two windows of one person can do it at once, so the highest number counts.</summary>
    public static Task MarkReadAsync(
        this ProteoDbContext context, ActiveSession active, Guid conversationId, long sequence,
        CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO org.conversation_receipts (tenant_id, conversation_id, user_id, read_sequence, is_muted)
            VALUES ({active.TenantId}, {conversationId}, {active.UserId}, {sequence}, false)
            ON CONFLICT (tenant_id, conversation_id, user_id) DO UPDATE
                SET read_sequence = greatest(org.conversation_receipts.read_sequence, excluded.read_sequence)
            """, cancellationToken);
}
