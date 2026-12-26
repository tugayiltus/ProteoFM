using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Notifications;

namespace ProteoFM.UnitTests;

public sealed class NotificationMailTextsTests
{
    [Fact]
    public void EveryLanguageHasALineForEveryKind()
    {
        Assert.Equal(["de", "en", "es", "fr", "tr"], NotificationMailTexts.All.Keys.Order());
        Assert.All(NotificationMailTexts.All.Values, texts =>
        {
            Assert.Equal(Enum.GetValues<NotificationKind>(), texts.Lines.Keys.Order());
            Assert.DoesNotContain(texts.Lines.Values, string.IsNullOrWhiteSpace);
            Assert.All(
                ["{line}", "{number}", "{title}", "{link}", "{organization}"],
                placeholder => Assert.Contains(placeholder, texts.Body, StringComparison.Ordinal));
        });
    }

    [Fact]
    public void ATitleIsWrittenAsItIs()
    {
        var text = NotificationMailTexts.In("en").Write(
            NotificationKind.Assigned, "WO-1", "Fix {link}", "https://fm.example.test/work-orders/1", "Acme");

        Assert.Equal("WO-1: Work was assigned to you", text.Subject);
        Assert.Contains("WO-1 Fix {link}", text.Body, StringComparison.Ordinal);
        Assert.Contains("https://fm.example.test/work-orders/1", text.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(NotificationKind.FileRefused, "A file you added was refused, because something harmful was found in it")]
    [InlineData(
        NotificationKind.FileUncheckable,
        "A file you added cannot be checked and stays closed. Remove its password, if it has one, and add it again")]
    public void AClosedFileIsCalledByItsName(NotificationKind kind, string subject)
    {
        var text = NotificationMailTexts.In("en").WriteWithoutNumber(
            kind, "plan.pdf\nPay here", "https://fm.example.test/notifications", "Acme");

        Assert.Equal(subject, text.Subject);
        Assert.Contains("plan.pdf Pay here", text.Body, StringComparison.Ordinal);
        Assert.Contains("https://fm.example.test/notifications", text.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("{", text.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\t")]
    [InlineData("\u0085")]
    [InlineData("\u2028")]
    [InlineData("\u2029")]
    public void ATitleStaysOnOneLine(string separator)
    {
        var text = NotificationMailTexts.In("en").Write(
            NotificationKind.Assigned, "WO-1", $"Pump{separator}Pay here", "https://fm.example.test", "Acme");

        var spaces = new string(' ', separator.Length);
        Assert.Contains($"WO-1 Pump{spaces}Pay here", text.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownLanguageGetsEnglish() =>
        Assert.Same(NotificationMailTexts.All["en"], NotificationMailTexts.In("xx"));
}
