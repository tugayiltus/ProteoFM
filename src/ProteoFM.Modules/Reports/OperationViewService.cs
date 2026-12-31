using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// Answers the operation views. It decides which sites count and what may be seen there, asks once, and gives the table, the
/// pivot, the works behind each count and the file from that one answer (ADR-0077).
/// </summary>
public sealed class OperationViewService(
    ProteoDbContext context, OrganizationAccess access, OperationWorkViews works, OperationTimeViews times,
    OperationPlanViews plans, OperationInterventionViews interventions, OperationAssetViews assets,
    OperationSupplyViews supply, OperationInspectionViews inspections, OperationPauseViews pauses, OperationActionReader steps,
    WorkOrderReportService reports, ReportExportService exports, TimeProvider clock)
{
    /// <summary>The most days of one question.</summary>
    public const int LongestRange = 366;

    /// <summary>How many days a question without days is about.</summary>
    private const int UsualRange = 30;

    private const int LastHour = 23;

    public Task<IReadOnlyList<OperationViewItem>> ListAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            if (AccessRules.ScopeOf(grants, Permission.ViewReports) is null)
            {
                throw Forbidden();
            }

            var sites = await context.Facilities.Select(row => row.Id).ToListAsync(token);
            return (IReadOnlyList<OperationViewItem>)
            [
                .. OperationCatalogue.All.Select(view =>
                {
                    var open = sites.FindAll(site => view.IsOpenAt(grants, site));
                    return new OperationViewItem(
                        view.Id, view.Reports, view.Columns, view.Pivot, view.Filters,
                        view.HasPersonSplit && open.Count > 0
                            && open.TrueForAll(site => AccessRules.IsAllowed(grants, Permission.ViewMembers, site)),
                        open.Count > 0 ? null : ReportObstacle.NoRight);
                }),
            ];
        }, cancellationToken);
    }

    public Task<OperationView> ReadAsync(
        ActiveSession active, string viewId, OperationFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var (view, question, sheet) = await AskAsync(active, grants, viewId, filter, token);
            var columns = view.ColumnsOf(filter);
            var shown = sheet.Lines.Skip(page.Offset).Take(page.Size).ToList();
            var actions = await steps.ReadAsync(question, [.. shown.Select(line => line.WorkOrderId).OfType<Guid>()], token);
            return new OperationView(
                view.Id, question.Now, question.Period.From!.Value, question.Period.FromTime, question.Period.To!.Value,
                question.Period.ToTime, HidesPersons(question), columns, sheet.Totals.CellsOf(columns), view.Pivot,
                new Page<OperationRow>(
                    [
                        .. shown.Select(line => new OperationRow(
                            line.Key, line.TimeZone, line.WorkOrderId, line.InspectionId, line.CellsOf(columns),
                            line.WorkOrderId is { } id ? actions.GetValueOrDefault(id) : null)),
                    ],
                    sheet.Lines.Count),
                sheet.RepeatDays);
        }, cancellationToken);
    }

    /// <summary>The works behind one count. It asks the same question again, so the list is as long as the count.</summary>
    /// <param name="row">The key of the row, or null for the totals.</param>
    /// <param name="figure">The column of the count.</param>
    public Task<Page<OperationWork>> ListWorksAsync(
        ActiveSession active, string viewId, OperationFilter filter, string? row, OperationColumnId figure, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            if (!Find(viewId).ColumnsOf(filter).Any(column => column.Id == figure && column.OpensWorks))
            {
                throw FieldChecks.NotSupported("figure");
            }

            var (_, question, sheet) = await AskAsync(active, grants, viewId, filter, token);
            var line = row is null
                ? sheet.Totals
                : sheet.Lines.SingleOrDefault(known => string.Equals(known.Key, row, StringComparison.Ordinal))
                    ?? throw NotFound();
            // A count that the reader may not know has a reason in its place and no list.
            var ids = (line.Figures.GetValueOrDefault(figure)?.Works ?? throw NotFound()).ToList();
            var known = context.WorkOrders.Where(work => ids.Contains(work.Id));
            var rows = await reports.ReadRowsAsync(known, null, page.Offset, page.Size, token);
            var actions = await steps.ReadAsync(question, [.. rows.Select(work => work.Id)], token);
            var sites = await known.ToDictionaryAsync(work => work.Id, work => work.FacilityId, token);
            return new Page<OperationWork>(
                [
                    .. rows.Select(work =>
                    {
                        var hides = !question.Sites[sites[work.Id]].ShowsPersons;
                        return new OperationWork(
                            work.Id, work.Number, work.Status, work.Priority, work.WorkType, work.Title, work.FacilityName,
                            work.QueueName, hides ? null : work.AssigneeName, work.TimeZone, work.CreatedAt, work.DueAt,
                            work.SubmittedAt, work.ClosedAt, work.CancelledAt, hides ? null : work.WorkMinutes, hides,
                            actions.GetValueOrDefault(work.Id));
                    }),
                ],
                ids.Count);
        }, cancellationToken);
    }

    /// <summary>Writes all rows of the view into a file, with the filters behind them.</summary>
    public Task<ExportedFile> ExportAsync(
        ActiveSession active, string viewId, OperationFilter filter, ExportFormat format, string? language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        var texts = ExportTexts.Languages[active.LanguageFor(language)];
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var (view, question, sheet) = await AskAsync(active, grants, viewId, filter, token);
            var department = await context.Departments.Where(row => row.Id == filter.DepartmentId).Select(row => row.Name)
                .SingleOrDefaultAsync(token);
            var shift = await context.Shifts.Where(row => row.Id == filter.ShiftId).Select(row => row.Name)
                .SingleOrDefaultAsync(token);
            return await exports.WriteAsync(
                active, new AccessScope(question.SiteIds), question.FilterOf(),
                new OperationFile(texts).Write(view, question, sheet, department, shift, HidesPersons(question)), format, texts, token);
        }, cancellationToken);
    }

    private async Task<(OperationDefinition View, OperationQuestion Question, OperationSheet Sheet)> AskAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, string viewId, OperationFilter filter,
        CancellationToken cancellationToken)
    {
        var view = Find(viewId);
        CheckShape(view, filter);
        var facilities = await context.Facilities.Select(row => new { row.Id, row.Name, row.TimeZone })
            .ToListAsync(cancellationToken);
        var open = facilities.FindAll(site => view.IsOpenAt(grants, site.Id));
        if (open.Count == 0 && !(facilities.Count == 0 && AccessRules.ScopeOf(grants, Permission.ViewReports) is not null))
        {
            throw Forbidden();
        }

        if (filter.FacilityId is { } facilityId)
        {
            open = open.FindAll(site => site.Id == facilityId);
            if (open.Count == 0)
            {
                throw Forbidden();
            }
        }

        bool May(Permission right, Guid site) => AccessRules.IsAllowed(grants, right, site);
        if ((filter.ByPerson || filter.AssigneeId is not null) && !open.TrueForAll(site => May(Permission.ViewMembers, site.Id)))
        {
            throw Forbidden();
        }

        await CheckNamesAsync(active, grants, filter, open.ConvertAll(site => site.Id), cancellationToken);
        var now = clock.GetUtcNow();
        var zones = open.ToDictionary(site => site.Id, site => TimeZoneInfo.FindSystemTimeZoneById(site.TimeZone));
        var today = zones.Count == 0
            ? DateOnly.FromDateTime(now.UtcDateTime)
            : zones.Values.Max(zone => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime));
        var period = PeriodOf(view, filter.Period, today);
        var sites = open.ConvertAll(site =>
        {
            var (start, end) = period.In(site.TimeZone, now);
            return new OperationSite(
                site.Id, site.Name, zones[site.Id], start, end, May(Permission.ViewMembers, site.Id),
                May(Permission.ViewStockCosts, site.Id), May(Permission.ViewVendors, site.Id),
                May(Permission.ViewLocations, site.Id), May(Permission.ManageWorkOrders, site.Id));
        });
        var question = new OperationQuestion(
            active, grants, sites.ToDictionary(site => site.Id), filter, period, now,
            StringComparer.Create(CultureInfo.GetCultureInfo(active.Language), ignoreCase: false));
        var sources = new OperationSources(works, times, plans, interventions, assets, supply, inspections, pauses);
        return (view, question, await view.Build(sources, question, cancellationToken));
    }

    /// <summary>Refuses what the view cannot answer, instead of leaving it out in silence.</summary>
    private static void CheckShape(OperationDefinition view, OperationFilter filter)
    {
        if (filter.Status is { } status
            && status is WorkOrderStatus.PendingApproval or WorkOrderStatus.Rejected)
        {
            throw FieldChecks.NotSupported("status");
        }

        foreach (var (field, name, isSet) in new[]
        {
            (OperationFilterField.WorkType, "workTypeId", filter.WorkTypeId is not null),
            (OperationFilterField.Status, "status", filter.Status is not null),
            (OperationFilterField.Priority, "priority", filter.Priority is not null),
            (OperationFilterField.Department, "departmentId", filter.DepartmentId is not null),
            (OperationFilterField.Team, "teamId", filter.TeamId is not null),
            (OperationFilterField.Assignee, "assigneeId", filter.AssigneeId is not null),
            (OperationFilterField.Shift, "shiftId", filter.ShiftId is not null),
            (OperationFilterField.Hour, "hour", filter.Hour is not null),
        })
        {
            if (isSet && !view.Filters.Contains(field))
            {
                throw FieldChecks.NotSupported(name);
            }
        }

        if (filter.Hour is < 0 or > LastHour)
        {
            throw FieldChecks.NotSupported("hour");
        }

        if (filter.ByPerson && !view.HasPersonSplit)
        {
            throw FieldChecks.NotSupported("byPerson");
        }
    }

    /// <summary>
    /// A name that does not exist and one that this person may not know get the same answer, so nothing is learned from it.
    /// </summary>
    private async Task CheckNamesAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, OperationFilter filter, List<Guid> sites,
        CancellationToken cancellationToken)
    {
        var limits = await context.ReadLimitsAsync(active.UserId, cancellationToken);
        if (filter.WorkTypeId is { } type
            && ((limits is not null && !limits.Contains(type))
                || !await context.WorkTypes.AnyAsync(row => row.Id == type, cancellationToken)))
        {
            throw FieldChecks.NotSupported("workTypeId");
        }

        if (filter.DepartmentId is { } department
            && !await context.Departments.AnyAsync(row => row.Id == department, cancellationToken))
        {
            throw FieldChecks.NotSupported("departmentId");
        }

        if (filter.TeamId is { } team
            && !await context.Teams.AnyAsync(row => row.Id == team && sites.Contains(row.FacilityId), cancellationToken))
        {
            throw FieldChecks.NotSupported("teamId");
        }

        // Somebody who left the site may still have its works.
        if (filter.AssigneeId is { } assignee
            && !await context.RoleAssignments.AnyAsync(
                row => row.MembershipId == assignee && (row.FacilityId == null || sites.Contains(row.FacilityId.Value)),
                cancellationToken)
            && !await context.WorkOrders.AnyAsync(
                row => row.AssigneeId == assignee && sites.Contains(row.FacilityId), cancellationToken))
        {
            throw FieldChecks.NotSupported("assigneeId");
        }

        // Whoever does not plan at a site does not see its shifts either.
        var planned = sites.FindAll(site => AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, site));
        if (filter.ShiftId is { } shift
            && !await context.Shifts.AnyAsync(
                row => row.Id == shift && planned.Contains(row.FacilityId), cancellationToken))
        {
            throw FieldChecks.NotSupported("shiftId");
        }
    }

    private static WorkPeriod PeriodOf(OperationDefinition view, WorkPeriod? asked, DateOnly today)
    {
        const int Rest = UsualRange - 1;
        var (from, to) = (asked?.From, asked?.To) switch
        {
            ({ } first, { } last) => (first, last),
            ({ } first, null) => (first, first.AddDays(Rest)),
            (null, { } last) => (last.AddDays(-Rest), last),
            _ => (today.AddDays(-Rest), view.LooksBothWays ? today.AddDays(Rest) : today),
        };
        return to.DayNumber - from.DayNumber >= LongestRange
            ? throw new RejectedException(RejectionKind.Mismatch, "report.range")
            : new WorkPeriod(from, to, asked?.FromTime, asked?.ToTime);
    }

    private static bool HidesPersons(OperationQuestion question) => question.Sites.Values.Any(site => !site.ShowsPersons);

    private static OperationDefinition Find(string viewId) => OperationCatalogue.Find(viewId) ?? throw NotFound();

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");
}
