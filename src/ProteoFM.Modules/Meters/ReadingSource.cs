using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Meters;

/// <summary>The name that another system gave to a reading. It exists once in the organization, for every kind of meter.</summary>
/// <param name="Origin">The system.</param>
/// <param name="ExternalId">Its identifier for the reading.</param>
internal sealed record ReadingSource(string Origin, string ExternalId)
{
    /// <summary>A system has to say when it measured, because a repeated message comes at another time.</summary>
    /// <returns>Null for a reading that a person typed in.</returns>
    public static ReadingSource? Of(
        string? origin, string? externalId, DateTimeOffset? observedAt, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(origin) && string.IsNullOrWhiteSpace(externalId))
        {
            return null;
        }

        errors.CheckText("origin", origin, Lengths.Code);
        errors.CheckText("externalId", externalId, Lengths.Key);
        if (observedAt is null)
        {
            errors["observedAt"] = ["required"];
        }

        return new ReadingSource(origin?.Trim() ?? "", externalId?.Trim() ?? "");
    }
}

internal static class ReadingSourceQueries
{
    /// <summary>
    /// Finds the reading that this message already made, so nothing is done twice. The same name for another reading is
    /// refused, whichever meter or measurement has the first one.
    /// </summary>
    /// <returns>Null for a new reading.</returns>
    public static async Task<MeterReading?> FindSentAsync(
        this ProteoDbContext context, ReadingSource? source, Guid meterId, decimal value, DateTimeOffset observedAt,
        CancellationToken cancellationToken)
    {
        if (source is null || await context.MeterReadings.AsNoTracking().SingleOrDefaultAsync(
            row => row.Origin == source.Origin && row.ExternalId == source.ExternalId, cancellationToken) is not { } sent)
        {
            return null;
        }

        // The database keeps microseconds.
        var isSame = sent.MeterId == meterId && sent.Value == value
            && (sent.ObservedAt - observedAt).Duration() < TimeSpan.FromMicroseconds(1);
        return isSame ? sent : throw new RejectedException(RejectionKind.Conflict, "measurement.reading_differs");
    }
}
