using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

public enum InboxDifferenceKind
{
    /// <summary>The outside system has the record, and nothing of it came here.</summary>
    Missing,

    /// <summary>Only an older version came here.</summary>
    Older,

    /// <summary>A newer version is here than the outside system names.</summary>
    Newer,

    /// <summary>The version came here but was not applied.</summary>
    NotApplied,

    /// <summary>The record is here, and the outside system does not name it.</summary>
    Unknown,
}

/// <param name="Key">The key of the record in the outside system.</param>
/// <param name="Kind">What differs.</param>
/// <param name="Theirs">The version of the outside system.</param>
/// <param name="Ours">The newest version that came here.</param>
/// <param name="State">What became of our newest version.</param>
public sealed record InboxDifference(string Key, InboxDifferenceKind Kind, long? Theirs, long? Ours, InboxState? State);

/// <param name="Compared">How many records the outside system named.</param>
/// <param name="Differences">Empty when both sides agree. Sorted by key.</param>
/// <param name="IsCut">There are more records that the outside system does not name.</param>
public sealed record InboxDifferences(int Compared, IReadOnlyList<InboxDifference> Differences, bool IsCut);

/// <summary>Compares the list of an outside system with the entries that came from it at the sites of its connection.</summary>
public sealed class InboxComparer(ProteoDbContext context)
{
    internal const int MostRecords = 500;

    internal async Task<InboxDifferences> CompareAsync(
        Connector connector, InboxComparison input, CancellationToken cancellationToken)
    {
        if (input.Items is null || input.Items.Any(item => item?.Key is null)
            || input.Items.DistinctBy(item => item.Key, StringComparer.Ordinal).Count() != input.Items.Count)
        {
            throw FieldChecks.NotSupported("items");
        }

        var sites = connector.FacilityIds;
        var entries = context.InboxEvents.AsNoTracking().Where(row => row.SourceSystem == connector.SourceSystem
            && row.Kind == input.Kind && sites.Contains(row.FacilityId));
        var theirs = input.Items.ToDictionary(item => item.Key, item => item.Version, StringComparer.Ordinal);
        var keys = theirs.Keys.ToList();
        var ours = (await ReadAsync(NewestOf(entries.Where(row => keys.Contains(row.ExternalKey))), cancellationToken))
            .ToDictionary(row => row.Key, StringComparer.Ordinal);
        var differences = theirs.Select(item => Compare(item.Key, item.Value, ours.GetValueOrDefault(item.Key)))
            .OfType<InboxDifference>().ToList();
        var unknown = input.Since is { } since
            ? await ReadAsync(
                NewestOf(entries.Where(row => row.ReceivedAt >= since && !keys.Contains(row.ExternalKey)))
                    .OrderBy(row => row.ExternalKey).Take(MostRecords + 1), cancellationToken)
            : [];
        differences.AddRange(unknown.Take(MostRecords).Select(row =>
            new InboxDifference(row.Key, InboxDifferenceKind.Unknown, null, row.Version, row.State)));
        return new InboxDifferences(
            theirs.Count, [.. differences.OrderBy(row => row.Key, StringComparer.Ordinal)], unknown.Count > MostRecords);
    }

    private sealed record Newest(string Key, long Version, InboxState State);

    private static IQueryable<InboxEvent> NewestOf(IQueryable<InboxEvent> entries) =>
        entries.Where(row => !entries.Any(other =>
            other.ExternalKey == row.ExternalKey && other.ExternalVersion > row.ExternalVersion));

    private static Task<List<Newest>> ReadAsync(IQueryable<InboxEvent> entries, CancellationToken cancellationToken) =>
        entries.Select(row => new Newest(row.ExternalKey, row.ExternalVersion, row.State)).ToListAsync(cancellationToken);

    private static InboxDifference? Compare(string key, long theirs, Newest? ours) => ours switch
    {
        null => new(key, InboxDifferenceKind.Missing, theirs, null, null),
        _ when ours.Version < theirs => new(key, InboxDifferenceKind.Older, theirs, ours.Version, ours.State),
        _ when ours.Version > theirs => new(key, InboxDifferenceKind.Newer, theirs, ours.Version, ours.State),
        { State: not InboxState.Applied } => new(key, InboxDifferenceKind.NotApplied, theirs, ours.Version, ours.State),
        _ => null,
    };
}
