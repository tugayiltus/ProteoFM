using ProteoFM.Modules.Notifications;

namespace ProteoFM.UnitTests;

public sealed class NotificationPreferencesTests
{
    private static readonly NotificationPreferences Silent = new(false, false, false, false, false, Stock: false);

    /// <summary>A question for a decision and an incident wait for somebody. Nobody can turn those off.</summary>
    [Fact]
    public void OnlyDecisionsAndIncidentsCannotBeTurnedOff() => Assert.Equal(
        new[]
        {
            NotificationKind.ApprovalRequested, NotificationKind.IncidentReported, NotificationKind.IncidentUnanswered,
            NotificationKind.IncidentReturned,
        }.Order(),
        Enum.GetValues<NotificationKind>().Where(Silent.Allows).Order());
}
