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

    [Fact]
    public void AnUnknownLanguageGetsEnglish() =>
        Assert.Same(NotificationMailTexts.All["en"], NotificationMailTexts.In("xx"));
}
