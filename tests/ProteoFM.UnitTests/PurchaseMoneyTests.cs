using System.Globalization;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.UnitTests;

/// <summary>The rounding rule of ADR-0067: each line to the cent, half a cent away from zero, totals from rounded lines.</summary>
public sealed class PurchaseMoneyTests
{
    /// <summary>E12-T: pack price, discount, tax, carriage and packs give net, tax and gross.</summary>
    [Theory]
    [InlineData("900", "0", "20", "0", "1", "900.00", "180.00", "1080.00")]
    [InlineData("900", "10", "20", "5.55", "3", "2435.55", "487.11", "2922.66")]
    [InlineData("0.125", "0", "50", "0", "1", "0.13", "0.07", "0.20")]
    [InlineData("19.99", "33.33", "8", "0", "7", "93.29", "7.46", "100.75")]
    [InlineData("10", "100", "20", "4", "1", "4.00", "0.80", "4.80")]
    [InlineData("0", "0", "20", "0", "5", "0", "0", "0")]
    public void TotalsWithAndWithoutTaxAgreeToTheCent(
        string packPrice, string discount, string tax, string carriage, string packs, string net, string taxAmount,
        string gross)
    {
        var amount = PurchaseMoney.Of(
            new PurchasePrice(10, Number(packPrice), Number(discount), Number(tax), Number(carriage)), Number(packs));

        Assert.NotNull(amount);
        Assert.Equal(
            (Number(net), Number(taxAmount), Number(gross)), (amount.Value.Net, amount.Value.Tax, amount.Value.Gross));
        Assert.Equal(amount.Value.Gross, amount.Value.Net + amount.Value.Tax);
    }

    [Fact]
    public void ALineThatIsTooLargeHasNoAmount()
    {
        Assert.Null(PurchaseMoney.Of(new PurchasePrice(1, 99_999_999, 0, 0, 0), 10_000));
        Assert.Null(PurchaseMoney.Of(new PurchasePrice(1, 99_999_999, 0, 0, 0), decimal.MaxValue));
    }

    /// <summary>S3-E: a pack of ten for 900 costs 90 for one, a single one costs 95.</summary>
    [Fact]
    public void ThePriceOfOneComesFromTheWholeDelivery()
    {
        Assert.Equal(90m, PurchaseMoney.UnitPrice(900, 10));
        Assert.Equal(95m, PurchaseMoney.UnitPrice(950, 10));
        Assert.Equal(0.3333m, PurchaseMoney.UnitPrice(1, 3));
    }

    [Theory]
    [InlineData("1", "10", "1")]
    [InlineData("10", "10", "1")]
    [InlineData("11", "10", "2")]
    [InlineData("2.5", "0.5", "5")]
    public void OnlyWholePacksAreBought(string quantity, string packSize, string packs) =>
        Assert.Equal(Number(packs), PurchaseMoney.PacksFor(Number(quantity), Number(packSize)));

    [Fact]
    public void AllGoodsOfALineAreWorthTheWholeLine()
    {
        Assert.Equal(33.33m, PurchaseMoney.Share(100, 1, 3));
        Assert.Equal(66.67m, PurchaseMoney.Share(100, 2, 3));
        Assert.Equal(100m, PurchaseMoney.Share(100, 3, 3));
        Assert.Equal(0m, PurchaseMoney.Share(100, 0, 3));
    }

    private static decimal Number(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);
}
