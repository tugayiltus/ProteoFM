using ProteoFM.Modules.Notifications;

namespace ProteoFM.UnitTests;

public sealed class NotificationPreferencesTests
{
    private static readonly NotificationPreferences Silent = new(false, false, false, false, false, Stock: false);

    /// <summary>A question for a decision and an incident wait for somebody, and the end of a permit makes work dangerous.</summary>
    [Fact]
    public void OnlyDecisionsAndIncidentsCannotBeTurnedOff() => Assert.Equal(
        new[]
        {
            NotificationKind.ApprovalRequested, NotificationKind.IncidentReported, NotificationKind.IncidentUnanswered,
            NotificationKind.IncidentReturned, NotificationKind.WorkPermitSubmitted, NotificationKind.WorkPermitEnded,
        }.Order(),
        Enum.GetValues<NotificationKind>().Where(Silent.Allows).Order());
}
