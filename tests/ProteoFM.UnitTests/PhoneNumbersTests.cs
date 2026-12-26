using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Sms;

namespace ProteoFM.UnitTests;

public sealed class PhoneNumbersTests
{
    [Theory]
    [InlineData("+905321234567")]
    [InlineData("+90 532 123 45 67")]
    [InlineData("  00 90 532 123 45 67 ")]
    [InlineData("+90 (0532) 123-45-67")]
    [InlineData("+90 (0) 532.123.45.67")]
    [InlineData("(+90) 532/1234567")]
    [InlineData("+90\u00A0532\u2011123\u201145\u201167")]
    [InlineData("\u202A+90 532 123 45 67\u202C")]
    public void DifferentSpellingsAreOneNumber(string text) =>
        Assert.Equal("+905321234567", PhoneNumbers.Normalize(text));

    [Theory]
    [InlineData("+44 (0)20 7946 0123", "+442079460123")]
    [InlineData("+1 (202) 555-0123", "+12025550123")]
    [InlineData("+39 06 1234 5678", "+390612345678")]
    [InlineData("+353 (0)1 234 5678", "+35312345678")]
    public void TheZeroOfACountryIsDroppedOnlyWhereItIsNoPartOfTheNumber(string text, string number) =>
        Assert.Equal(number, PhoneNumbers.Normalize(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("+")]
    [InlineData("00")]
    [InlineData("0532 123 45 67")]
    [InlineData("532 123 45 67")]
    [InlineData("+0532 123 45 67")]
    [InlineData("+90 532")]
    [InlineData("+90 532 123 45 67 89 01 23")]
    [InlineData("+90 532 123 45 67 ext 8")]
    [InlineData("+90+5321234567")]
    [InlineData("+90 532 123 45 \u0666\u0667")]
    [InlineData("person@example.com")]
    public void ATextWithoutACountryOrWithOtherSignsIsNoNumber(string? text) =>
        Assert.Null(PhoneNumbers.Normalize(text));

    [Fact]
    public void AStoredNumberStaysAsItIs() =>
        Assert.All(
            ["+905321234567", "+390612345678", "+12025550123", "+35312345678"],
            number => Assert.Equal(number, PhoneNumbers.Normalize(number)));

    [Fact]
    public void EveryLanguageHasBothTextMessages()
    {
        Assert.Equal(["de", "en", "es", "fr", "tr"], SmsTexts.All.Keys.Order());
        Assert.All(SmsTexts.All.Values, texts =>
        {
            var code = texts.FillCode("Harbour {code}", "123456");
            var invitation = texts.FillInvitation("Harbour", "https://fm.example.com/#code=1");

            Assert.Contains("Harbour {code}", code, StringComparison.Ordinal);
            Assert.Contains("123456", code, StringComparison.Ordinal);
            Assert.Contains("Harbour", invitation, StringComparison.Ordinal);
            Assert.EndsWith("https://fm.example.com/#code=1", invitation, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void TextMessagesAreOffByDefault() => Assert.Equal(SmsAdapter.None, new SmsOptions().Adapter);
}
