using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;

namespace ProteoFM.Modules.Telemetry;

/// <summary>A counter that started again, with the value that it had then.</summary>
internal sealed record CounterReset(Guid MeterId, int Epoch, DateTimeOffset ObservedAt, decimal Value);

internal static class CounterResets
{
    /// <summary>The resets of the meters, each meter from the first one to the last.</summary>
    public static Task<List<CounterReset>> ReadResetsAsync(
        this ProteoDbContext context, IReadOnlyCollection<Guid> meterIds, CancellationToken cancellationToken) =>
        context.MeterReadings.Where(row => row.Kind == MeterReadingKind.Reset && meterIds.Contains(row.MeterId)
                && !context.MeterReadings.Any(other => other.CorrectsId == row.Id))
            .OrderBy(row => row.MeterId).ThenBy(row => row.Epoch)
            .Select(row => new CounterReset(row.MeterId, row.Epoch, row.ObservedAt, row.Value))
            .ToListAsync(cancellationToken);

    /// <param name="resets">The resets of one meter.</param>
    /// <param name="number">The period that needs them.</param>
    /// <param name="end">The end of the values that are read.</param>
    /// <param name="conversion">From the unit of the meter to the one of the channel.</param>
    public static IEnumerable<SumEpoch> ToEpochs(
        this IEnumerable<CounterReset> resets, int number, DateTimeOffset end, Conversion conversion)
    {
        var rows = resets.ToList();
        return rows.Select((row, index) => new SumEpoch(
            number, row.Epoch, row.ObservedAt, index + 1 < rows.Count ? rows[index + 1].ObservedAt : end,
            decimal.Round(conversion.Apply(row.Value), SampleValues.Decimals)));
    }
}
