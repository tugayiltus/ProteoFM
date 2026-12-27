using System.Globalization;

namespace ProteoFM.Modules.FieldRules;

/// <summary>Which unit belongs to which quantity. Values are never converted.</summary>
public static class MeasuredUnits
{
    public static bool Fits(MeasuredQuantity quantity, MeasuredUnit unit) => quantity switch
    {
        MeasuredQuantity.Pressure => unit is MeasuredUnit.Bar or MeasuredUnit.Kilopascal or MeasuredUnit.Megapascal
            or MeasuredUnit.PoundPerSquareInch,
        MeasuredQuantity.Temperature => unit is MeasuredUnit.Celsius or MeasuredUnit.Fahrenheit or MeasuredUnit.Kelvin,
        MeasuredQuantity.Acidity => unit is MeasuredUnit.Ph,
        _ => false,
    };

    /// <summary>A value at the limit is still within it.</summary>
    public static bool IsExceeded(FieldCondition condition, decimal value) =>
        value < condition.Least || value > condition.Most;

    /// <summary>The value with the sign of its unit, the same in every language.</summary>
    public static string Write(decimal value, MeasuredUnit unit) =>
        string.Create(CultureInfo.InvariantCulture, $"{value:0.######} {SignOf(unit)}");

    private static string SignOf(MeasuredUnit unit) => unit switch
    {
        MeasuredUnit.Bar => "bar",
        MeasuredUnit.Kilopascal => "kPa",
        MeasuredUnit.Megapascal => "MPa",
        MeasuredUnit.PoundPerSquareInch => "psi",
        MeasuredUnit.Celsius => "°C",
        MeasuredUnit.Fahrenheit => "°F",
        MeasuredUnit.Kelvin => "K",
        MeasuredUnit.Ph => "pH",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "The unit is unknown."),
    };
}
