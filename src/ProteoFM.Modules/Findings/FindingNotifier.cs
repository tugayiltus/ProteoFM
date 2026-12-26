using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Findings;

/// <summary>Chooses whom a finding concerns, for the API and the worker.</summary>
public sealed class FindingNotifier(ProteoDbContext context, Notifier notifier)
{
    /// <summary>
    /// Tells the responsible person about a step that somebody took. Call it before the change raises the version: each
    /// version has at most one change.
    /// </summary>
    internal async Task TellResponsibleAsync(
        Finding row, NotificationKind kind, Guid actorUserId, CancellationToken cancellationToken) =>
        notifier.NotifyAboutFinding(
            row.Id, $"{kind}:{row.Id}:{row.Version}", actorUserId,
            Targets(await ResponsibleOfAsync(row, cancellationToken), kind));

    /// <summary>
    /// Sends the next notice of the schedule. Its key has the place in the schedule, so the same notice cannot go twice.
    /// </summary>
    internal async Task SendNextAsync(Finding row, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var notice = FindingSchedule.NoticesOf(row)[row.NoticesSent];

        // A reminder that waited until the due time was over says nothing new.
        if (notice.Kind != NotificationKind.FindingDue || row.DueAt > now)
        {
            notifier.NotifyAboutFinding(
                row.Id, $"finding:{row.Id}:{row.DueSetAt!.Value.UtcTicks}:{row.NoticesSent}", actorUserId: null,
                Targets(await PeopleOfAsync(row, notice, cancellationToken), notice.Kind));
        }

        row.NoticesSent++;
        FindingSchedule.Follow(row);
    }

    private static IEnumerable<NotificationTarget> Targets(IEnumerable<Guid> users, NotificationKind kind) =>
        users.Select(user => new NotificationTarget(user, kind));

    private async Task<IEnumerable<Guid>> PeopleOfAsync(
        Finding row, FindingNotice notice, CancellationToken cancellationToken)
    {
        // Whoever is overdue hears of it together with somebody who can act.
        IReadOnlyList<EscalationRecipient> recipients = notice.Level?.Recipients
            ?? (notice.Kind == NotificationKind.FindingOverdue
                ? [EscalationRecipient.Assignee, EscalationRecipient.Planner]
                : [EscalationRecipient.Assignee]);
        List<Guid> users = [];
        foreach (var recipient in recipients)
        {
            users.AddRange(await (recipient switch
            {
                EscalationRecipient.Assignee => ResponsibleOfAsync(row, cancellationToken),
                EscalationRecipient.Planner => PlannersOfAsync(row, cancellationToken),
                EscalationRecipient.FacilityAdmin =>
                    notifier.HoldersOfAsync(row.FacilityId, [Role.FacilityAdmin], cancellationToken),
                EscalationRecipient.OrgAdmin =>
                    notifier.HoldersOfAsync(row.FacilityId, [Role.OrgAdmin], cancellationToken),
                _ => throw new InvalidOperationException("The recipient of the escalation is unknown."),
            }));
        }

        return users;
    }

    /// <summary>A finding is hidden together with the work that it comes from, so the type of that work decides.</summary>
    private async Task<List<Guid>> PlannersOfAsync(Finding row, CancellationToken cancellationToken) =>
        await notifier.PlannersOfAsync(
            row.FacilityId,
            await context.WorkOrders.Where(work => work.Id == row.WorkOrderId).Select(work => (Guid?)work.WorkTypeId)
                .SingleOrDefaultAsync(cancellationToken),
            cancellationToken);

    private Task<List<Guid>> ResponsibleOfAsync(Finding row, CancellationToken cancellationToken) =>
        context.Memberships.Where(member => member.Id == row.ResponsibleId)
            .Select(member => member.UserId).ToListAsync(cancellationToken);
}
