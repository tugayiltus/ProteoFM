using ProteoFM.Modules.Mail;

namespace ProteoFM.UnitTests;

public sealed class AccountMailTextsTests
{
    [Fact]
    public void EveryLanguageHasEveryTextAndLink()
    {
        Assert.Equal(["de", "en", "es", "fr", "tr"], AccountMailTexts.All.Keys.Order());
        Assert.All(AccountMailTexts.All.Values, texts =>
        {
            Assert.Contains(AccountMailTexts.LinkPlaceholder, texts.PasswordReset.Body, StringComparison.Ordinal);
            Assert.Contains(AccountMailTexts.LinkPlaceholder, texts.EmailConfirmation.Body, StringComparison.Ordinal);
            Assert.Contains(AccountMailTexts.LinkPlaceholder, texts.Registration.Body, StringComparison.Ordinal);
            Assert.Contains(AccountMailTexts.LinkPlaceholder, texts.AdministrationReceived.Body, StringComparison.Ordinal);
            Assert.All(
                [
                    texts.PasswordReset, texts.EmailConfirmation, texts.SecurityChanged, texts.IdentityLinked,
                    texts.PersonalDataDecided, texts.Registration, texts.AdministrationReceived,
                ],
                text => Assert.False(string.IsNullOrWhiteSpace(text.Subject) || string.IsNullOrWhiteSpace(text.Body)));
        });
    }
}
