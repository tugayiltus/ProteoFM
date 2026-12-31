using ProteoFM.Modules.Meters;

namespace ProteoFM.Modules.Telemetry;

/// <summary>What is measured. Values are converted only between units of the same quantity.</summary>
public enum Quantity
{
    Energy,
    Power,
    Volume,
    Flow,
    Temperature,
    Humidity,
    Pressure,
    Acidity,
    Concentration,
    Duration,
    Distance,
    Mass,
    Pieces,
    Voltage,
    Current,
    Vibration,
    Sound,
    Illuminance,
}

/// <param name="Quantity">What is measured.</param>
/// <param name="Units">The signs that a channel or its meter can have.</param>
public sealed record QuantityUnits(Quantity Quantity, IReadOnlyList<string> Units);

/// <summary>Turns a value of one unit into another one: <c>value * Factor + Shift</c>.</summary>
/// <param name="Factor">What one unit is in the other one.</param>
/// <param name="Shift">What the zero of one is in the other one. Differences and use have none.</param>
public readonly record struct Conversion(decimal Factor, decimal Shift)
{
    public static Conversion None => new(1, 0);

    public decimal Apply(decimal value) => (value * Factor) + Shift;

    /// <summary>The value with as many decimals as a meter keeps.</summary>
    public decimal ForMeter(decimal value) => decimal.Round(Apply(value), MeterValues.Decimals);
}

/// <summary>The units that can be converted, each with its factor and its zero in the base unit of its quantity.</summary>
public static class SampleUnits
{
    public const string KilowattHour = "kWh";
    public const int LongestSign = 20;

    private static readonly Dictionary<Quantity, Dictionary<string, Conversion>> Known = new()
    {
        [Quantity.Energy] = Scaled(
            ("Wh", 0.001m), (KilowattHour, 1), ("MWh", 1000), ("GWh", 1_000_000), ("MJ", 1 / 3.6m), ("GJ", 1000 / 3.6m)),
        [Quantity.Power] = Scaled(("W", 0.001m), ("kW", 1), ("MW", 1000)),
        [Quantity.Volume] = Scaled(("l", 0.001m), ("L", 0.001m), ("m³", 1), ("m3", 1), ("gal", 0.003785411784m)),
        [Quantity.Flow] = Scaled(("m³/h", 1), ("m3/h", 1), ("l/min", 0.06m), ("l/s", 3.6m)),
        [Quantity.Temperature] = new(StringComparer.Ordinal)
        {
            ["°C"] = Conversion.None,
            ["K"] = new(1, -273.15m),
            ["°F"] = new(5 / 9m, -160 / 9m),
        },
        [Quantity.Humidity] = Scaled(("%", 1)),
        [Quantity.Pressure] = Scaled(
            ("Pa", 0.00001m), ("hPa", 0.001m), ("mbar", 0.001m), ("kPa", 0.01m), ("bar", 1), ("MPa", 10),
            ("psi", 0.0689475729m)),
        [Quantity.Acidity] = Scaled(("pH", 1)),
        [Quantity.Concentration] = Scaled(("ppb", 0.001m), ("ppm", 1)),
        [Quantity.Duration] = Scaled(("s", 1 / 3600m), ("min", 1 / 60m), ("h", 1)),
        [Quantity.Distance] = Scaled(("m", 0.001m), ("km", 1), ("mi", 1.609344m)),
        [Quantity.Mass] = Scaled(("g", 0.001m), ("kg", 1), ("t", 1000)),
        [Quantity.Pieces] = Scaled(("pcs", 1)),
        [Quantity.Voltage] = Scaled(("mV", 0.001m), ("V", 1), ("kV", 1000)),
        [Quantity.Current] = Scaled(("mA", 0.001m), ("A", 1)),
        [Quantity.Vibration] = Scaled(("mm/s", 1)),
        [Quantity.Sound] = Scaled(("dB", 1), ("dB(A)", 1)),
        [Quantity.Illuminance] = Scaled(("lx", 1)),
    };

    public static IReadOnlyList<QuantityUnits> All { get; } =
        [.. Known.Select(row => new QuantityUnits(row.Key, [.. row.Value.Keys]))];

    /// <returns>Null when one of the units does not belong to the quantity.</returns>
    public static Conversion? Find(Quantity quantity, string from, string to) =>
        Known.TryGetValue(quantity, out var units) && units.TryGetValue(from, out var source)
        && units.TryGetValue(to, out var target)
            ? new Conversion(source.Factor / target.Factor, (source.Shift - target.Shift) / target.Factor)
            : null;

    /// <summary>The unit of a channel was checked against its meter when it was made, and neither changes.</summary>
    public static Conversion Of(Channel channel, string to) =>
        Find(channel.Quantity, channel.Unit, to)
            ?? throw new InvalidOperationException($"{channel.Unit} cannot be converted to {to}.");

    private static Dictionary<string, Conversion> Scaled(params (string Sign, decimal Factor)[] units) =>
        units.ToDictionary(unit => unit.Sign, unit => new Conversion(unit.Factor, 0), StringComparer.Ordinal);
}
