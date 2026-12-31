using ProteoFM.Modules.Notifications;

namespace ProteoFM.UnitTests;

public sealed class NotificationPreferencesTests
{
    private static readonly NotificationPreferences Silent = new(false, false, false, false, false, Stock: false);

    /// <summary>
    /// A question for a decision and an incident wait for somebody, and the end of a permit makes work dangerous. Nobody can turn
    /// those off.
    /// </summary>
    private static readonly NotificationKind[] Always =
    [
        NotificationKind.ApprovalRequested, NotificationKind.IncidentReported, NotificationKind.IncidentUnanswered,
        NotificationKind.IncidentReturned, NotificationKind.WorkPermitSubmitted, NotificationKind.WorkPermitEnded,
    ];

    /// <summary>Messages stay as well: they follow a choice of their own, which the conversations check.</summary>
    [Fact]
    public void OnlyWhatWaitsForSomebodyAndMessagesStayWhenEverythingIsOff() => Assert.Equal(
        Always.Append(NotificationKind.MessageReceived).Append(NotificationKind.MessageMentioned).Order(),
        Enum.GetValues<NotificationKind>().Where(Silent.Allows).Order());

    /// <summary>A part that runs low has no choice of its own for mail. It is turned off together with its notification.</summary>
    [Fact]
    public void MailAboutMessagesFollowsItsOwnChoice()
    {
        var silent = new MailPreferences(false, false, false, false, Messages: false);
        Assert.Equal(
            Always.Append(NotificationKind.StockLow).Order(), Enum.GetValues<NotificationKind>().Where(silent.Allows).Order());
        Assert.True((silent with { Messages = true }).Allows(NotificationKind.MessageReceived));
    }
}
