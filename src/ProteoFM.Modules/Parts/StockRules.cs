using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>What a quantity can be, and when an order is due.</summary>
public static class StockRules
{
    /// <summary>The decimal places of a quantity.</summary>
    public const int Places = 3;

    /// <summary>The decimal places of a cost.</summary>
    public const int CostPlaces = 4;

    public const int CurrencyLength = 3;

    /// <summary>After this time without an issue a part counts as slow, unless somebody chooses another one.</summary>
    public const int SlowDays = 180;

    public const int LongestSlowDays = 3650;

    /// <summary>More than any store holds, and still far from the end of the column.</summary>
    public const decimal LargestQuantity = 999_999_999m;

    public static bool AllowsFractions(PartUnit unit) =>
        unit is PartUnit.Meter or PartUnit.SquareMeter or PartUnit.Liter or PartUnit.Kilogram;

    /// <summary>Notes an error when nobody can count this quantity in this unit.</summary>
    internal static void CheckQuantity(
        this Dictionary<string, string[]> errors, string field, decimal? quantity, PartUnit unit, bool mayBeZero = false)
    {
        if (quantity is not { } value)
        {
            return;
        }

        if (value < 0 || (value == 0 && !mayBeZero) || value > LargestQuantity
            || value != decimal.Round(value, AllowsFractions(unit) ? Places : 0))
        {
            errors[field] = ["not_supported"];
        }
    }

    /// <summary>Refuses one quantity that nobody can count in this unit.</summary>
    internal static void RequireQuantity(string field, decimal quantity, PartUnit unit, bool mayBeZero = false)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckQuantity(field, quantity, unit, mayBeZero);
        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>What to order so that the warehouse has the target again, or null while there is enough.</summary>
    /// <param name="available">What is there, without what is reserved, and with what is ordered.</param>
    /// <param name="reorderPoint">Below it an order is due. A part without it is never proposed.</param>
    /// <param name="target">What the order fills up to.</param>
    public static decimal? ProposedQuantity(decimal available, decimal? reorderPoint, decimal? target) =>
        reorderPoint is { } point && target is { } full && available < point && available < full
            ? full - available
            : null;
}
