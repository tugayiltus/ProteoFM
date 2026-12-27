using ProteoFM.Modules.Notifications;

namespace ProteoFM.UnitTests;

public sealed class NotificationPreferencesTests
{
    private static readonly NotificationPreferences Silent = new(false, false, false, false, false, Stock: false);

    [Fact]
    public void AQuestionForADecisionCannotBeTurnedOff()
    {
        Assert.True(Silent.Allows(NotificationKind.ApprovalRequested));
        Assert.DoesNotContain(
            Enum.GetValues<NotificationKind>(), kind => kind != NotificationKind.ApprovalRequested && Silent.Allows(kind));
    }
}
