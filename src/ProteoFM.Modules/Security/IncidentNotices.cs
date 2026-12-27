using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;

namespace ProteoFM.Modules.Security;

/// <summary>
/// The chain of notices about an incident that waits for its first answer. A notice says that there is one, and never what
/// happened or where.
/// </summary>
public sealed class IncidentNotices(ProteoDbContext context, Notifier notifier)
{
    private static readonly TimeSpan CriticalWait = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan HighWait = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MediumWait = TimeSpan.FromHours(1);

    /// <summary>Tells the next level. Whoever calls it holds the incident and saves.</summary>
    internal async Task TellAsync(
        SecurityIncident incident, IncidentNoticeLevel level, Guid? userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var administrators = await HoldersAsync(incident.FacilityId, [Role.OrgAdmin], cancellationToken);
        var guards = await HoldersAsync(incident.FacilityId, [Role.SecurityGuard], cancellationToken);
        var people = level switch
        {
            IncidentNoticeLevel.Guards => guards,
            IncidentNoticeLevel.Supervisors =>
            [
                .. (await HoldersAsync(
                    incident.FacilityId, AccessRules.RolesWith(Permission.ManageWorkOrders), cancellationToken))
                    .Intersect(guards),
            ],
            IncidentNoticeLevel.Administrators => administrators,
            _ => throw new InvalidOperationException("The level of the notice is unknown."),
        };

        // A level without anybody must not end the chain in silence.
        var told = people.Where(user => user != userId).Distinct().ToList();
        if (told.Count == 0)
        {
            told = [.. administrators.Where(user => user != userId).Distinct()];
        }

        context.Add(new SecurityIncidentNotice
        {
            TenantId = incident.TenantId,
            IncidentId = incident.Id,
            Level = level,
            Recipients = told.Count,
            SentAt = now,
        });
        incident.NextNoticeAt = NextAfter(incident, level);
        var kind = level == IncidentNoticeLevel.Guards
            ? NotificationKind.IncidentReported
            : NotificationKind.IncidentUnanswered;
        notifier.NotifyAboutIncident(
            incident.Id, $"incident_notice:{incident.Id}:{(int)level}", userId,
            told.Select(user => new NotificationTarget(user, kind)));
    }

    private Task<List<Guid>> HoldersAsync(Guid facilityId, List<Role> roles, CancellationToken cancellationToken) =>
        notifier.HoldersOfAsync(facilityId, roles, default, cancellationToken);

    /// <summary>The second level waits once, and the third one twice as long, both from the report on.</summary>
    private static DateTimeOffset? NextAfter(SecurityIncident incident, IncidentNoticeLevel level)
    {
        TimeSpan? wait = incident.Severity switch
        {
            IncidentSeverity.Critical => CriticalWait,
            IncidentSeverity.High => HighWait,
            IncidentSeverity.Medium => MediumWait,
            _ => null,
        };
        return level == IncidentNoticeLevel.Administrators ? null : incident.ReportedAt + (wait * (int)level);
    }
}
