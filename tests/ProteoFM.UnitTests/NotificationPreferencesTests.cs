using ProteoFM.Modules.Notifications;

namespace ProteoFM.UnitTests;

public sealed class NotificationPreferencesTests
{
    private static readonly NotificationPreferences Silent = new(false, false, false, false, false, Stock: false);

    /// <summary>
    /// A question for a decision waits for somebody, so nobody can turn it off. Messages follow a choice of their own,
    /// which the conversations check.
    /// </summary>
    [Fact]
    public void OnlyDecisionsAndMessagesStayWhenEverythingIsOff() => Assert.Equal(
        new[]
        {
            NotificationKind.ApprovalRequested, NotificationKind.MessageReceived, NotificationKind.MessageMentioned,
        }.Order(),
        Enum.GetValues<NotificationKind>().Where(Silent.Allows).Order());

    /// <summary>A part that runs low has no choice of its own for mail. It is turned off together with its notification.</summary>
    [Fact]
    public void MailAboutMessagesFollowsItsOwnChoice()
    {
        var silent = new MailPreferences(false, false, false, false, Messages: false);
        Assert.Equal(
            new[] { NotificationKind.ApprovalRequested, NotificationKind.StockLow }.Order(),
            Enum.GetValues<NotificationKind>().Where(silent.Allows).Order());
        Assert.True((silent with { Messages = true }).Allows(NotificationKind.MessageReceived));
    }
}
