using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>What people and the worker do in the same way with the obligations.</summary>
internal static class EnvironmentLooks
{
    /// <summary>How long before the last day of a document people are told.</summary>
    public const int ReminderDays = 30;

    /// <summary>Holds the obligation until the transaction ends. Everything that judges or counts in it does this first.</summary>
    public static Task LockEnvironmentObligationAsync(
        this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.environment_obligations WHERE id = {id} FOR UPDATE", cancellationToken);

    /// <summary>The moment at which people are told that a document ends: in the morning at the site.</summary>
    public static DateTimeOffset ReminderAt(DateOnly validUntil, TimeZoneInfo zone) =>
        zone.NoticeOn(validUntil.AddDays(-ReminderDays));

    /// <summary>The moment at which a document has ended.</summary>
    public static DateTimeOffset EndOf(DateOnly validUntil, TimeZoneInfo zone) =>
        WorkingTime.ToUtc(validUntil.AddDays(1), minute: 0, zone);

    /// <summary>
    /// Sets the earliest moment at which something of the obligation becomes due: a record, a reminder or the end of a
    /// document. It reads the stored rows, so the changes of the caller are saved before. The caller holds the obligation.
    /// </summary>
    public static async Task ScheduleLookAsync(
        this ProteoDbContext context, EnvironmentObligation obligation, CancellationToken cancellationToken)
    {
        var zone = await context.FindZoneAsync(obligation.FacilityId, cancellationToken);
        var settled = (await context.EnvironmentPeriods.Where(row => row.ObligationId == obligation.Id
                && (row.RecordedAt != null || context.EnvironmentBreaches.Any(
                    breach => breach.PeriodId == row.Id && breach.Kind == EnvironmentBreachKind.Late)))
            .Select(row => row.FirstDay).ToListAsync(cancellationToken)).ToHashSet();
        var moments = new List<DateTimeOffset>();
        if (obligation.Spans(zone).FirstOrDefault(span => !settled.Contains(span.FirstDay)) is { } next)
        {
            moments.Add(next.DueAt);
        }

        foreach (var document in await context.FindOpenDocumentsAsync(obligation, cancellationToken))
        {
            moments.Add(document.RemindedAt is null
                ? ReminderAt(document.ValidUntil!.Value, zone)
                : EndOf(document.ValidUntil!.Value, zone));
        }

        obligation.NextLookAt = moments.Count > 0 ? moments.Min() : null;
    }

    /// <summary>Stores a period. It has no result until its record is handed in.</summary>
    public static EnvironmentPeriod AddPeriod(
        this ProteoDbContext context, EnvironmentObligation obligation, EnvironmentSpan span)
    {
        var period = new EnvironmentPeriod
        {
            Id = Guid.CreateVersion7(),
            TenantId = obligation.TenantId,
            FacilityId = obligation.FacilityId,
            ObligationId = obligation.Id,
            FirstDay = span.FirstDay,
            LastDay = span.LastDay,
            DueAt = span.DueAt,
        };
        context.Add(period);
        return period;
    }

    /// <summary>The documents that still need a renewal and have no case yet.</summary>
    public static async Task<List<EnvironmentDocument>> FindOpenDocumentsAsync(
        this ProteoDbContext context, EnvironmentObligation obligation, CancellationToken cancellationToken) =>
        (await context.EnvironmentDocuments.Where(row => row.ObligationId == obligation.Id && row.ValidUntil != null
                && !context.EnvironmentDocuments.Any(later => later.RenewsId == row.Id)
                && !context.EnvironmentBreaches.Any(breach => breach.DocumentId == row.Id))
            .OrderBy(row => row.Id).ToListAsync(cancellationToken))
        .FindAll(obligation.NeedsRenewal);
}
