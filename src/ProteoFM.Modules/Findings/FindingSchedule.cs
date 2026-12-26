using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Findings;

/// <param name="Level">Whom an escalation tells. Null for the reminders.</param>
internal sealed record FindingNotice(NotificationKind Kind, DateTimeOffset At, EscalationLevel? Level = null);

/// <summary>
/// When people hear about a correction that is owed. The notices follow from the due time, so a counter is enough to know
/// which of them are done.
/// </summary>
internal static class FindingSchedule
{
    private const double WholePercent = 100;

    private static readonly TimeSpan Ahead = TimeSpan.FromDays(1);

    /// <summary>All notices for the present due time, in the order of their times.</summary>
    public static IReadOnlyList<FindingNotice> NoticesOf(Finding row)
    {
        if (row.DueAt is not { } dueAt || row.DueSetAt is not { } setAt)
        {
            return [];
        }

        List<FindingNotice> notices = [new(NotificationKind.FindingOverdue, dueAt)];

        // A due time within a day needs no reminder: the person has just heard of it.
        if (dueAt - Ahead > setAt)
        {
            notices.Add(new(NotificationKind.FindingDue, dueAt - Ahead));
        }

        notices.AddRange(row.EscalationLevels.Select(level => new FindingNotice(
            NotificationKind.FindingEscalated, setAt + ((dueAt - setAt) * (level.Percent / WholePercent)), level)));
        return [.. notices.OrderBy(notice => notice.At).ThenBy(notice => notice.Kind)];
    }

    /// <summary>Starts again, for a new due time.</summary>
    public static void Restart(Finding row, DateTimeOffset now, List<EscalationLevel> levels)
    {
        row.DueSetAt = now;
        row.EscalationLevels = levels;
        row.NoticesSent = 0;
    }

    /// <summary>Sets the time of the next notice. Every change of the state, the due time or the counter ends with this.</summary>
    public static void Follow(Finding row) =>
        row.NextNoticeAt = FindingRules.Owed.Contains(row.State)
            ? NoticesOf(row).Skip(row.NoticesSent).FirstOrDefault()?.At
            : null;
}
