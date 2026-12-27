using ProteoFM.Modules.Parts;

namespace ProteoFM.Modules.Purchasing;

/// <summary>What a vendor asks for one pack, and what comes on top of it.</summary>
/// <param name="PackSize">How much of the part is in a pack, in the unit of the part.</param>
/// <param name="PackPrice">The price of a pack without tax and before the discount.</param>
/// <param name="Carriage">What bringing the goods costs without tax, once for the line. The discount does not lower it.</param>
/// <param name="DeliveryDays">How long the delivery takes. Null when the vendor does not say.</param>
public sealed record PurchasePrice(
    decimal PackSize, decimal PackPrice, decimal DiscountPercent, decimal TaxPercent, decimal Carriage,
    int? DeliveryDays = null, string? VendorCode = null);

/// <summary>What a line costs.</summary>
public readonly record struct PurchaseAmount(decimal Net, decimal Tax)
{
    public decimal Gross => Net + Tax;
}

/// <summary>
/// The only place that rounds money of orders (ADR-0067). A line is rounded to the cent, half away from zero: first the
/// amount without tax, then the tax on the rounded amount. Totals add up rounded lines and are never rounded again.
/// </summary>
public static class PurchaseMoney
{
    public const int Places = 2;
    private const decimal Hundred = 100;
    private const int LongestDelivery = 3650;

    /// <summary>What a line can cost. Two hundred of them still fit into the totals.</summary>
    private const decimal LargestLine = 99_999_999_999m;

    /// <summary>Goods come in whole packs, so a part of a pack needs another pack.</summary>
    public static decimal PacksFor(decimal quantity, decimal packSize) => decimal.Ceiling(quantity / packSize);

    /// <summary>Null when the amount is too large to be stored.</summary>
    public static PurchaseAmount? Of(PurchasePrice price, decimal packs)
    {
        ArgumentNullException.ThrowIfNull(price);
        if (price.PackPrice > 0 && packs > LargestLine / price.PackPrice)
        {
            return null;
        }

        var net = Round((packs * price.PackPrice * (1 - (price.DiscountPercent / Hundred))) + price.Carriage);
        return net > LargestLine ? null : new PurchaseAmount(net, Round(net * price.TaxPercent / Hundred));
    }

    /// <summary>The price of one unit with everything but the tax, for comparing packs of different sizes.</summary>
    public static decimal UnitPrice(decimal net, decimal quantity) =>
        decimal.Round(net / quantity, StockRules.CostPlaces, MidpointRounding.AwayFromZero);

    /// <summary>The part of a line that this quantity is worth. All of it together is exactly the line.</summary>
    public static decimal Share(decimal net, decimal quantity, decimal ordered) => Round(net * quantity / ordered);

    internal static decimal Round(decimal amount) => decimal.Round(amount, Places, MidpointRounding.AwayFromZero);

    /// <param name="errors">Collects what is wrong.</param>
    /// <param name="prefix">What stands before the names of the fields, such as <c>lines[0].</c>.</param>
    /// <param name="price">The price.</param>
    /// <param name="unit">The unit of the part, because half a piece does not exist.</param>
    internal static void CheckPrice(
        this Dictionary<string, string[]> errors, string prefix, PurchasePrice price, PartUnit unit)
    {
        errors.CheckQuantity($"{prefix}packSize", price.PackSize, unit);
        Check($"{prefix}packPrice", price.PackPrice, StockRules.CostPlaces, StockRules.LargestQuantity);
        Check($"{prefix}discountPercent", price.DiscountPercent, Places, Hundred);
        Check($"{prefix}taxPercent", price.TaxPercent, Places, Hundred);
        Check($"{prefix}carriage", price.Carriage, Places, StockRules.LargestQuantity);
        if (price.DeliveryDays is < 0 or > LongestDelivery)
        {
            errors[$"{prefix}deliveryDays"] = ["not_supported"];
        }

        void Check(string field, decimal value, int places, decimal largest)
        {
            if (value < 0 || value > largest || decimal.Round(value, places) != value)
            {
                errors[field] = ["not_supported"];
            }
        }
    }

    internal static void CheckCurrency(this Dictionary<string, string[]> errors, string field, string? currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            errors[field] = ["required"];
        }
        else if (currency.Length != StockRules.CurrencyLength || !currency.All(char.IsAsciiLetterUpper))
        {
            errors[field] = ["not_supported"];
        }
    }
}
