using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Reports;

internal sealed record ReportRunEvent(Guid RunId);

/// <summary>
/// Sends one recipient the link to a planned report, if the report still opens for them. The message names the report and the
/// period, and nothing out of the report or its filter.
/// </summary>
public sealed partial class ReportDelivery(
    ProteoDbContext context, SmtpMailSender sender, IOptions<MailOptions> options, TimeProvider clock,
    ILogger<ReportDelivery> logger) : IOutboxConsumer
{
    public const string RequestedEvent = "report_run.requested";

    /// <summary>Said in place of the kind of an error when there is no address to write to.</summary>
    public const string NoAddress = "NoAddress";

    private const int MostAttempts = 5;
    private const int GrowingWait = 3;
    private const string DayFormat = "yyyy-MM-dd";
    private static readonly TimeSpan LinkLife = TimeSpan.FromDays(7);
    private static readonly TimeSpan FirstWait = TimeSpan.FromMinutes(5);

    public string Name => "report-delivery";

    public string EventType => RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var id = JsonSerializer.Deserialize<ReportRunEvent>(message.Payload, JsonSerializerOptions.Web)!.RunId;

        // The policies of the worker also show what is due in other organizations.
        var rows = await context.ReportRuns.FromSql(
            $"SELECT * FROM org.report_runs WHERE tenant_id = {message.TenantId} AND id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (rows is not [{ State: ReportRunState.Waiting } run])
        {
            // The owner cancelled it, or an earlier attempt of the same event was enough.
            return;
        }

        await DeliverAsync(run, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    internal static void Request(EventRecorder events, ReportRun run) =>
        events.Publish(RequestedEvent, $"report_run:{run.Id}:{run.Version}", new ReportRunEvent(run.Id));

    internal static void Repeat(EventRecorder events, ReportRun run)
    {
        run.State = ReportRunState.Waiting;
        run.NextTryAt = null;
        run.Version++;
        Request(events, run);
    }

    private async Task DeliverAsync(ReportRun run, CancellationToken cancellationToken)
    {
        var report = ReportCatalogue.Find(run.ReportId)!;
        var grants = await context.ReadGrantsAsync(run.RecipientId, cancellationToken);
        var sites = await context.ReadReportSitesAsync(run.Filter, cancellationToken);
        if (!sites.Exists(site => report.IsOpenAt(grants, site)))
        {
            run.State = ReportRunState.Refused;
            return;
        }

        run.Attempts++;
        var address = await context.MemberProfiles.Where(profile => profile.UserId == run.RecipientId)
            .Select(profile => profile.Email).SingleOrDefaultAsync(cancellationToken);
        if (address is null)
        {
            (run.State, run.LastError) = (ReportRunState.Failed, NoAddress);
            return;
        }

        var locale = run.Language ?? await context.ReadLanguageAsync(run.RecipientId, cancellationToken);
        var expiresAt = clock.GetUtcNow() + LinkLife;
        try
        {
            // The same number for each attempt, so that a mail server can tell a message that came twice.
            await sender.SendAsync(run.Id, address, Write(run, locale, expiresAt), cancellationToken);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            // Rethrown, the error would take the history of the run away with the transaction.
            LogFailure(logger, run.Id, error.GetType().Name, error.StackTrace);
            run.State = ReportRunState.Failed;
            run.LastError = error.GetType().Name;
            run.NextTryAt = run.Attempts < MostAttempts
                ? clock.GetUtcNow() + (FirstWait * Math.Pow(GrowingWait, run.Attempts - 1))
                : null;
            return;
        }

        (run.State, run.LastError) = (ReportRunState.Sent, null);
        (run.SentAt, run.ExpiresAt) = (clock.GetUtcNow(), expiresAt);
    }

    private MailText Write(ReportRun run, string locale, DateTimeOffset expiresAt)
    {
        var texts = ReportTexts.Languages[locale];
        var name = texts.Reports[run.ReportId].Name;
        var text = string.Format(
            CultureInfo.InvariantCulture, texts.MailText, Day(run.PeriodFrom), Day(run.PeriodTo),
            Day(DateOnly.FromDateTime(expiresAt.UtcDateTime)));
        return new MailText(
            string.Format(CultureInfo.InvariantCulture, texts.MailSubject, name),
            $"{text}\n\n{options.Value.CreateReportRunLink(run.Id)}\n");
    }

    private static string Day(DateOnly day) => day.ToString(DayFormat, CultureInfo.InvariantCulture);

    [LoggerMessage(LogLevel.Warning, "Planned report {Id} could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
