using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <param name="FacilityId">The site whose clock and calendar count.</param>
/// <param name="Filter">Without days: each run has its own period.</param>
/// <param name="Day">From 1 for Monday to 7 for a weekly one, from 1 to 28 for a monthly one, or null for a daily one.</param>
/// <param name="Minute">The minute of the day at the site.</param>
/// <param name="RecipientIds">Memberships. The list of possible recipients names them.</param>
/// <param name="ValidUntil">The last day on which it runs.</param>
/// <param name="Language">The language of the message and the file, or null for the one of each recipient.</param>
public sealed record ReportSchedulePlan(
    string Name, string ReportId, Guid FacilityId, ReportFilter Filter, ReportFormat Format, ReportFrequency Frequency,
    int? Day, [property: JsonRequired] int Minute, IReadOnlyList<Guid> RecipientIds,
    [property: JsonRequired] DateOnly ValidUntil, string? Language = null);

/// <param name="Version">The version that the person saw.</param>
public sealed record ReportScheduleChange([property: JsonRequired] int Version, ReportSchedulePlan Plan);

public sealed record RecordVersion([property: JsonRequired] int Version);

/// <param name="Id">The membership.</param>
public sealed record ReportRecipientOption(Guid Id, string Name);

/// <param name="Id">The membership.</param>
/// <param name="Name">Null for somebody who left.</param>
/// <param name="IsEntitled">Whether the report opens for this person at the moment. Otherwise nothing is sent.</param>
public sealed record ReportRecipientItem(Guid Id, string? Name, bool IsEntitled);

/// <param name="NextRunAt">Null when it does not run any more.</param>
/// <param name="Language">The language of the message and the file, or null for the one of each recipient.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record ReportScheduleItem(
    Guid Id, string Name, string ReportId, string ReportName, Guid FacilityId, ReportFilter Filter, ReportFormat Format,
    ReportFrequency Frequency, int? Day, int Minute, IReadOnlyList<ReportRecipientItem> Recipients, DateOnly ValidUntil,
    ReportScheduleState State, DateTimeOffset? NextRunAt, string? Language, int Version);

/// <summary>
/// Keeps the planned reports of a person. Recipients come from the sites that the owner sees, and each of them has to be able
/// to open the report on the day it is planned, at the sending and at the download (ADR-0073).
/// </summary>
public sealed class ReportScheduleService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, TimeProvider clock)
{
    private const int MostSchedules = 20;
    private const int MostRecipients = 20;
    private const int MostOptions = 500;

    /// <summary>A plan that nobody looks after ends within a year.</summary>
    private const int LongestLife = 366;

    public Task<Page<ReportScheduleItem>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            ReportBoardService.RequireReports(grants);
            var rows = context.ReportSchedules.AsNoTracking().Where(row => row.UserId == active.UserId);
            var found = await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size)
                .ToListAsync(token);
            return new Page<ReportScheduleItem>(
                await DescribeAsync(active, grants, found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ReportScheduleItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            ReportBoardService.RequireReports(grants);
            return (await DescribeAsync(active, grants, [await FindOwnAsync(active, id, null, token)], token))[0];
        }, cancellationToken);
    }

    /// <summary>Everybody who can get this report from this person.</summary>
    public Task<IReadOnlyList<ReportRecipientOption>> ListRecipientsAsync(
        ActiveSession active, string reportId, Guid? facilityId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var report = ReportService.Find(reportId);
            var sites = await OwnSitesAsync(report, grants, new ReportFilter(FacilityId: facilityId), token);
            var holders = context.HoldersOf(Permission.ViewReports);
            var candidates = await context.Memberships
                .Where(row => row.IsActive && holders.Any(holder => holder.MembershipId == row.Id))
                .OrderBy(row => row.Id).Take(MostOptions).Select(row => row.Id).ToListAsync(token);
            var members = await context.ReadReportMembersAsync(candidates, token);
            return (IReadOnlyList<ReportRecipientOption>)
            [
                .. members.Where(member => member.CanOpen(report, sites))
                    .OrderBy(member => member.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(member => member.MembershipId)
                    .Select(member => new ReportRecipientOption(member.MembershipId, member.Name)),
            ];
        }, cancellationToken);
    }

    public Task<ReportScheduleItem> CreateAsync(
        ActiveSession active, ReportSchedulePlan request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var report = Validate(request);
        return WriteAsync(active, key, collection, async (grants, token) =>
        {
            var nextRunAt = await PlanAsync(report, request, grants, token);
            await CheckLimitAsync(active, token);
            var row = new ReportSchedule
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                UserId = active.UserId,
                FacilityId = request.FacilityId,
                Name = request.Name.Trim(),
                ReportId = report.Id,
                Filter = request.Filter,
                Format = request.Format,
                Language = request.Language,
                Frequency = request.Frequency,
                Day = request.Day,
                Minute = request.Minute,
                RecipientIds = [.. request.RecipientIds],
                ValidUntil = request.ValidUntil,
                NextRunAt = nextRunAt,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            return row;
        }, cancellationToken);
    }

    /// <summary>Also starts one again that was stopped or has ended.</summary>
    public Task<ReportScheduleItem> UpdateAsync(
        ActiveSession active, Guid id, ReportScheduleChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        if (change.Plan is not { } plan)
        {
            throw FieldChecks.NotSupported("plan");
        }

        var report = Validate(plan);
        return WriteAsync(active, key, collection, async (grants, token) =>
        {
            var row = await FindOwnAsync(active, id, change.Version, token);
            var nextRunAt = await PlanAsync(report, plan, grants, token);
            if (row.State is not ReportScheduleState.Active)
            {
                await CheckLimitAsync(active, token);
            }

            (row.FacilityId, row.Name, row.ReportId) = (plan.FacilityId, plan.Name.Trim(), report.Id);
            (row.Filter, row.Format, row.Language) = (plan.Filter, plan.Format, plan.Language);
            (row.Frequency, row.Day, row.Minute) = (plan.Frequency, plan.Day, plan.Minute);
            row.RecipientIds = [.. plan.RecipientIds];
            row.ValidUntil = plan.ValidUntil;
            (row.State, row.NextRunAt) = (ReportScheduleState.Active, nextRunAt);
            row.Version++;
            return row;
        }, cancellationToken);
    }

    /// <summary>Ends the schedule and what is still on its way. Links that were sent have their own end.</summary>
    public Task<ReportScheduleItem> StopAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async (_, token) =>
        {
            var row = await FindOwnAsync(active, id, version, token);
            (row.State, row.NextRunAt) = (ReportScheduleState.Stopped, null);
            row.Version++;
            var open = await context.ReportRuns
                .Where(run => run.ScheduleId == id
                    && (run.State == ReportRunState.Waiting || run.State == ReportRunState.Failed))
                .ToListAsync(token);
            foreach (var run in open)
            {
                ReportRunService.Cancel(run);
            }

            return row;
        }, cancellationToken);
    }

    private static ReportDefinition Validate(ReportSchedulePlan plan)
    {
        var report = ReportCatalogue.Find(plan.ReportId ?? string.Empty);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", plan.Name, Lengths.Name);
        Refuse("reportId", report?.Read is null);
        Refuse(
            "filter",
            plan.Filter is null or { From: not null } or { To: not null }
                || (plan.Filter.TeamId is not null && report?.HasTeam != true)
                || (plan.Filter.AssetId is not null && report?.HasAsset != true));
        Refuse("format", !Enum.IsDefined(plan.Format));
        errors.CheckOptionalLanguage("language", plan.Language);
        Refuse("frequency", !Enum.IsDefined(plan.Frequency));
        Refuse(
            "day",
            plan.Frequency switch
            {
                ReportFrequency.Weekly => plan.Day is not (>= 1 and <= ReportCalendar.DaysOfWeek),
                ReportFrequency.Monthly => plan.Day is not (>= 1 and <= ReportCalendar.LastDayOfMonth),
                _ => plan.Day is not null,
            });
        Refuse("minute", plan.Minute is < 0 or >= ReportCalendar.MinutesOfDay);
        Refuse(
            "recipientIds",
            plan.RecipientIds is null or { Count: 0 or > MostRecipients }
                || plan.RecipientIds.Distinct().Count() < plan.RecipientIds.Count);
        RejectedException.ThrowIfAny(errors);
        return report!;

        void Refuse(string field, bool isRefused)
        {
            if (isRefused)
            {
                errors[field] = ["not_supported"];
            }
        }
    }

    /// <summary>The sites of the report that are open for the owner.</summary>
    private async Task<List<Guid>> OwnSitesAsync(
        ReportDefinition report, IReadOnlyCollection<AccessGrant> grants, ReportFilter filter,
        CancellationToken cancellationToken)
    {
        var sites = (await context.ReadReportSitesAsync(filter, cancellationToken))
            .FindAll(site => report.IsOpenAt(grants, site));
        return sites.Count > 0 ? sites : throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
    }

    /// <summary>Checks the people and the days of a plan against the present state.</summary>
    /// <returns>The first run.</returns>
    private async Task<DateTimeOffset> PlanAsync(
        ReportDefinition report, ReportSchedulePlan plan, IReadOnlyCollection<AccessGrant> grants,
        CancellationToken cancellationToken)
    {
        var sites = await OwnSitesAsync(report, grants, plan.Filter, cancellationToken);
        if (!report.IsOpenAt(grants, plan.FacilityId)
            || !await context.Facilities.AnyAsync(row => row.Id == plan.FacilityId, cancellationToken))
        {
            throw FieldChecks.NotSupported("facilityId");
        }

        // An unknown person, one of another site and one without the right look the same from here.
        var members = await context.ReadReportMembersAsync([.. plan.RecipientIds], cancellationToken);
        if (members.Count(member => member.CanOpen(report, sites)) < plan.RecipientIds.Count)
        {
            throw new RejectedException(RejectionKind.Mismatch, "report_schedule.recipient_without_right");
        }

        var zone = await context.FindZoneAsync(plan.FacilityId, cancellationToken);
        var now = clock.GetUtcNow();
        var today = zone.DayOf(now);
        var day = ReportCalendar.NextDay(today.AddDays(-1), plan.Frequency, plan.Day);
        if (ReportCalendar.MomentOf(day, plan.Minute, zone) <= now)
        {
            day = ReportCalendar.NextDay(day, plan.Frequency, plan.Day);
        }

        return day <= plan.ValidUntil && plan.ValidUntil <= today.AddDays(LongestLife)
            ? ReportCalendar.MomentOf(day, plan.Minute, zone)
            : throw FieldChecks.NotSupported("validUntil");
    }

    private async Task CheckLimitAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        if (await context.ReportSchedules.CountAsync(
                row => row.UserId == active.UserId && row.State == ReportScheduleState.Active, cancellationToken)
            >= MostSchedules)
        {
            throw new RejectedException(RejectionKind.Conflict, "report_schedule.limit_reached");
        }
    }

    private async Task<ReportSchedule> FindOwnAsync(
        ActiveSession active, Guid id, int? version, CancellationToken cancellationToken)
    {
        var row = await context.ReportSchedules
                .SingleOrDefaultAsync(row => row.Id == id && row.UserId == active.UserId, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return version is null || row.Version == version
            ? row
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }

    private Task<ReportScheduleItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection,
        Func<IReadOnlyCollection<AccessGrant>, CancellationToken, Task<ReportSchedule>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            ReportBoardService.RequireReports(grants);
            await idempotency.EnterAsync(key, token);
            var row = await change(grants, token);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync(active, grants, [row], token))[0];
        }, cancellationToken);

    /// <summary>
    /// A recipient is named while the owner and the recipient still share a site of the report. After a move of the owner an old
    /// id says no more than an unknown one.
    /// </summary>
    private async Task<IReadOnlyList<ReportScheduleItem>> DescribeAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, IReadOnlyList<ReportSchedule> rows,
        CancellationToken cancellationToken)
    {
        var texts = ReportTexts.Languages[active.LanguageFor(null)];
        var members = (await context.ReadReportMembersAsync(
            [.. rows.SelectMany(row => row.RecipientIds).Distinct()], cancellationToken))
            .ToDictionary(member => member.MembershipId);
        var all = await context.ReadReportSitesAsync(new ReportFilter(), cancellationToken);
        return
        [
            .. rows.Select(row =>
            {
                var report = ReportCatalogue.Find(row.ReportId)!;
                var sites = all.FindAll(site => row.Filter.FacilityId is not { } only || site == only);
                var shared = all.FindAll(site => AccessRules.IsAllowed(grants, Permission.ViewReports, site));
                return new ReportScheduleItem(
                    row.Id, row.Name, row.ReportId, texts.Reports[row.ReportId].Name, row.FacilityId, row.Filter, row.Format,
                    row.Frequency, row.Day, row.Minute,
                    [
                        .. row.RecipientIds.Select(id => members.GetValueOrDefault(id) is { } member
                            ? new ReportRecipientItem(
                                id, member.Grants.Exists(grant => grant.FacilityId is not { } site || shared.Contains(site))
                                    ? member.Name : null,
                                member.CanOpen(report, sites))
                            : new ReportRecipientItem(id, null, false)),
                    ],
                    row.ValidUntil, row.State, row.NextRunAt, row.Language, row.Version);
            }),
        ];
    }
}
