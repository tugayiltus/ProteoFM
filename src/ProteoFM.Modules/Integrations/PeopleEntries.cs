using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Integrations;

/// <summary>The entries of the inbox that name a person.</summary>
internal static class PeopleEntries
{
    /// <summary>
    /// Deletes every entry about a person who was matched, whatever became of it. So nothing of the person stays behind,
    /// and the same version counts as new when it comes again. The caller holds the organization, as every entry that
    /// comes in does, and deletes the match afterwards.
    /// </summary>
    internal static async Task DeleteEntriesAsync(
        this ProteoDbContext context, OutsidePerson person, CancellationToken cancellationToken)
    {
        // The database only narrows the search. The number is compared as when the entry came in, without outer spaces.
        var found = await context.InboxEvents.FromSql(
                $"""
                SELECT * FROM org.inbox_events
                WHERE strpos(coalesce(payload -> 'availability' ->> 'person', payload -> 'certificate' ->> 'person'),
                    {person.OutsideId}) > 0
                """)
            .Where(row => row.SourceSystem == person.SourceSystem
                && (row.Kind == InboxKind.Availability || row.Kind == InboxKind.Certificate))
            .Select(row => new { row.Id, row.Payload }).ToListAsync(cancellationToken);
        var ids = found.Where(row => NumberIn(row.Payload) == person.OutsideId).Select(row => row.Id).ToList();
        await context.InboxEvents.Where(row => ids.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    private static string? NumberIn(string payload)
    {
        var content = NewInboxEvent.Read(payload);
        return (content.Availability?.Person ?? content.Certificate?.Person)?.Trim();
    }
}
