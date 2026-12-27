using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>Reminds of certificates that end soon. Several workers can run it at once.</summary>
public sealed partial class CertificateSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<CertificateSweep> logger)
{
    /// <returns>The number of reminders that this run has handled.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, TellAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.Certificates.IgnoreQueryFilters()
            .Where(row => row.NextNoticeAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.NextNoticeAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> TellAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var notifier = services.GetRequiredService<Notifier>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.Certificates.FromSql(
                    $"SELECT * FROM org.certificates WHERE id = {due.Id} AND next_notice_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                // The version stays, so a renewal that somebody has open can still be saved.
                row.NextNoticeAt = await TellAsync(context, notifier, row, now, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>Whoever plans at the present site of the asset hears once that the newest version ends soon.</summary>
    /// <returns>When to look again, or null when this version needs no more reminder.</returns>
    private static async Task<DateTimeOffset?> TellAsync(
        ProteoDbContext context, Notifier notifier, Certificate certificate, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var asset = await context.Assets.Where(asset => asset.Id == certificate.AssetId)
            .Select(asset => new { asset.FacilityId, asset.IsActive }).SingleAsync(cancellationToken);
        var zone = await context.FindZoneAsync(asset.FacilityId, cancellationToken);

        // A renewal always ends later, so the last day of all versions is the one of the newest.
        var validUntil = await context.CertificateVersions.Where(version => version.CertificateId == certificate.Id)
            .MaxAsync(version => version.ValidUntil, cancellationToken);
        if (validUntil < zone.DayOf(now))
        {
            return null;
        }

        if (!asset.IsActive)
        {
            return now + ControlSweep.PauseWhileOutOfUse;
        }

        var users = await notifier.PlannersOfAsync(asset.FacilityId, default, cancellationToken);
        notifier.NotifyAboutCertificate(
            certificate.Id, $"certificate_ending:{certificate.Id}:{certificate.Version}",
            users.Select(user => new NotificationTarget(user, NotificationKind.CertificateEnding)));
        return null;
    }

    [LoggerMessage(LogLevel.Error, "Reminder of certificate {Id} could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
