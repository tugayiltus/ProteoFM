namespace ProteoFM.Modules.Meters;

/// <summary>The counter between two resets.</summary>
/// <param name="Number">The number of resets before it.</param>
/// <param name="Start">Where it began. 0 for the first one.</param>
/// <param name="Last">The highest value.</param>
public sealed record MeterEpoch(int Number, decimal Start, decimal Last);

/// <summary>Adds up the use of a counter over its resets, so that a new counter does not lose what the old one showed.</summary>
public sealed class MeterUse(IReadOnlyCollection<MeterEpoch> epochs)
{
    public decimal TotalOf(int epoch, decimal value) => value + OffsetOf(epoch);

    /// <summary>What the counter shows in an epoch when the total is reached.</summary>
    public decimal ShownAt(int epoch, decimal total) => total - OffsetOf(epoch);

    private decimal OffsetOf(int epoch) =>
        epochs.Where(row => row.Number < epoch).Sum(row => row.Last - row.Start)
        - (epochs.FirstOrDefault(row => row.Number == epoch)?.Start ?? 0);
}
