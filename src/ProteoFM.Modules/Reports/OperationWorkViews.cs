using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>The views that count works or show them one by one.</summary>
public sealed class OperationWorkViews(
    ProteoDbContext context, OperationWorks works, LocationReader locations, CostReader costs)
{
    private const int DaysInWeek = 7;

    /// <summary>
    /// Work that began in the period with a call, with a visit or with a vendor. Who called and with which number is personal
    /// and is not part of it.
    /// </summary>
    internal async Task<OperationSheet> ServiceAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var vendorSites = question.Sites.Values.Where(site => site.ShowsVendors).Select(site => site.Id).ToArray();
        var query = (await works.QueryAsync(question, null, cancellationToken)).Where(row =>
            context.ServiceCalls.Any(call => call.WorkOrderId == row.Id)
            || context.Bookings.Any(booking => booking.WorkOrderId == row.Id
                && context.Visits.Any(visit => visit.BookingId == booking.Id))
            || (vendorSites.Contains(row.FacilityId) && context.VendorJobs.Any(job => job.WorkOrderId == row.Id)));
        var found = (await OperationWorks.ReadAsync(query, cancellationToken))
            .FindAll(row => row.CreatedAt >= question.Sites[row.FacilityId].Start);
        var ids = found.ConvertAll(row => row.Id);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);
        var spans = await works.ReadSpansAsync(found, cancellationToken);
        var calls = (await context.ServiceCalls.Where(row => ids.Contains(row.WorkOrderId))
            .Select(row => new { row.WorkOrderId, row.CreatedAt }).ToListAsync(cancellationToken))
            .ToLookup(row => row.WorkOrderId, row => row.CreatedAt);
        var bookings = (await context.Bookings.Where(row => ids.Contains(row.WorkOrderId) && row.ReleasedAt == null)
            .Select(row => new { row.WorkOrderId, row.StartsAt }).ToListAsync(cancellationToken))
            .ToLookup(row => row.WorkOrderId, row => row.StartsAt);
        var arrivals = (await (
            from booking in context.Bookings
            join visit in context.Visits on booking.Id equals visit.BookingId
            where ids.Contains(booking.WorkOrderId) && visit.ArrivedAt != null
            select new { booking.WorkOrderId, ArrivedAt = visit.ArrivedAt!.Value }).ToListAsync(cancellationToken))
            .ToLookup(row => row.WorkOrderId, row => row.ArrivedAt);
        var jobs = (await (
            from job in context.VendorJobs
            join vendor in context.Vendors on job.VendorId equals vendor.Id
            where ids.Contains(job.WorkOrderId)
            orderby job.DispatchedAt, job.Id
            select new { job.WorkOrderId, job.Id, vendor.Name, job.PlannedArrivalAt }).ToListAsync(cancellationToken))
            .ToLookup(row => row.WorkOrderId);
        var files = (await context.Files
            .Where(row => row.WorkOrderId != null && ids.Contains(row.WorkOrderId.Value) && row.Purpose == FilePurpose.Work
                && row.ScanState == FileScanState.Clean)
            .Select(row => new { WorkOrderId = row.WorkOrderId!.Value, IsOfVendor = context.VendorFiles.Any(file => file.FileId == row.Id) })
            .ToListAsync(cancellationToken)).ToLookup(row => row.WorkOrderId, row => row.IsOfVendor);

        return new OperationSheet(
            found.ConvertAll(row =>
            {
                var seesVendors = question.Sites[row.FacilityId].ShowsVendors;
                var sent = seesVendors ? jobs[row.Id].ToList() : [];
                var planned = sent.Select(job => job.PlannedArrivalAt).OfType<DateTimeOffset>()
                    .Concat(bookings[row.Id]).Order().ToList();

                // The arrival and the first entry are times of one person at this work.
                OperationFigure FirstTimeOf(IEnumerable<DateTimeOffset> times) => question.Sites[row.FacilityId].ShowsPersons
                    ? OperationFigure.Of(FirstOf(times))
                    : OperationFigure.Missing(OperationGap.NoRight);

                return LineOf(question, row, new()
                {
                    [OperationColumnId.Number] = OperationFigure.Of(row.Number),
                    [OperationColumnId.Title] = OperationFigure.Of(row.Title),
                    [OperationColumnId.Site] = OperationFigure.Of(question.Sites[row.FacilityId].Name),
                    [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[row.WorkTypeId]),
                    [OperationColumnId.Status] = OperationFigure.Of(row.Status),
                    [OperationColumnId.CalledAt] = OperationFigure.Of(FirstOf(calls[row.Id])),
                    [OperationColumnId.PlannedArrivalAt] = OperationFigure.Of(FirstOf(planned)),
                    [OperationColumnId.ArrivedAt] = FirstTimeOf(arrivals[row.Id]),
                    [OperationColumnId.StartedAt] = FirstTimeOf(spans[row.Id].Select(span => span.StartedAt)),
                    [OperationColumnId.DeliveredAt] = OperationFigure.Of(row.SubmittedAt),
                    [OperationColumnId.ClosedAt] = OperationFigure.Of(row.ClosedAt),
                    [OperationColumnId.Vendor] = !seesVendors
                        ? OperationFigure.Missing(OperationGap.NoRight)
                        : OperationFigure.Of(sent.Count == 0 ? null : string.Join(", ", sent.Select(job => job.Name).Distinct())),
                    [OperationColumnId.Evidence] = OperationFigure.Number(files[row.Id].Count(isOfVendor => seesVendors || !isOfVendor)),
                });
            }),
            TotalOf(ids));
    }

    /// <summary>
    /// What came and what went on each day of the site. A work that was closed and opened again counts as open since it was
    /// entered, because only its last closing is kept.
    /// </summary>
    internal async Task<OperationSheet> TrendAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var lives = await works.ReadLivesAsync(question, cancellationToken);
        var days = question.Sites.Values.ToDictionary(
            site => site.Id, site => PartsOf(site, question, 1).ToDictionary(part => part.On));
        return new OperationSheet(
            [
                .. days.Values.SelectMany(parts => parts.Keys).Distinct().Order().Select(day => new OperationLine(
                    KeyOf(day),
                    new Dictionary<OperationColumnId, OperationFigure>(Moves(
                        lives, question, site => days[site.Id].TryGetValue(day, out var part) ? (part.Start, part.End) : null))
                    {
                        [OperationColumnId.Day] = OperationFigure.Of(day),
                    })),
            ],
            new OperationLine(string.Empty, Moves(lives, question, site => (site.Start, site.End))));
    }

    /// <summary>The load of each department in each week that began, with what it finished and what was late.</summary>
    internal async Task<OperationSheet> DepartmentsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var lives = (await works.ReadLivesAsync(question, cancellationToken)).FindAll(life => life.Work.DepartmentId is not null);
        var names = await works.ReadNamesAsync(question, lives.ConvertAll(life => life.Work), cancellationToken);
        var weeks = question.Sites.Values.ToDictionary(site => site.Id, site => PartsOf(site, question, DaysInWeek));
        var cells = lives
            .SelectMany(life => weeks[life.Work.FacilityId].Where(week => life.IsThere(week.Start, week.End))
                .Select(week => (Life: life, Week: week)))
            .GroupBy(cell => (Department: cell.Life.Work.DepartmentId!.Value, cell.Week.On))
            .OrderBy(group => names.DepartmentOf(group.Key.Department), names.Order).ThenBy(group => group.Key.Department)
            .ThenBy(group => group.Key.On);

        Dictionary<OperationColumnId, OperationFigure> LoadOf(
            IReadOnlyCollection<(OperationLife Life, Part Week)> rows) => new()
            {
                [OperationColumnId.Works] = OperationFigure.Count(rows.Select(row => row.Life.Work.Id)),
                [OperationColumnId.Completed] = OperationFigure.Count(rows
                    .Where(row => row.Life.IsClosed && row.Life.Ended(row.Week.Start, row.Week.End)).Select(row => row.Life.Work.Id)),
                [OperationColumnId.Late] = OperationFigure.Count(rows
                    .Where(row => row.Life.IsLateAt(Earlier(row.Week.End, question.Now))).Select(row => row.Life.Work.Id)),
            };

        return new OperationSheet(
            [
                .. cells.Select(group => new OperationLine(
                    $"{group.Key.Department}|{KeyOf(group.Key.On)}",
                    new Dictionary<OperationColumnId, OperationFigure>(LoadOf([.. group]))
                    {
                        [OperationColumnId.Department] = OperationFigure.Of(names.DepartmentOf(group.Key.Department)),
                        [OperationColumnId.Week] = OperationFigure.Of(group.Key.On),
                    })),
            ],
            new OperationLine(string.Empty, LoadOf(
                [.. lives.Select(life => (life, new Part(question.Period.From!.Value, question.Sites[life.Work.FacilityId].Start, question.Sites[life.Work.FacilityId].End)))])));
    }

    internal async Task<OperationSheet> LocationsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var lives = await works.ReadLivesAsync(question, cancellationToken);

        // Without the right to see locations a work stands at its site, as if nobody had said where exactly.
        Guid PlaceOf(WorkOrder row) => question.Sites[row.FacilityId].ShowsLocations ? row.LocationId ?? row.FacilityId : row.FacilityId;
        var places = lives.Select(life => PlaceOf(life.Work)).Distinct().ToList();
        var paths = await locations.PathAsync(places, cancellationToken);
        var steps = paths.Values.SelectMany(path => path).Select(step => step.Id).Distinct().ToList();
        var kinds = await context.LocationNodes.Where(row => steps.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Kind, cancellationToken);
        return new OperationSheet(
            [
                .. lives.GroupBy(life => (Place: PlaceOf(life.Work), life.Work.FacilityId))
                    .Select(group => (group.Key, Lives: group.ToList(), Names: paths[group.Key.Place]
                        .Select(step => (Kind: kinds[step.Id], step.Name)).ToLookup(step => step.Kind, step => step.Name)))
                    .OrderBy(group => string.Join('\n', paths[group.Key.Place].Select(step => step.Name)), question.Names)
                    .ThenBy(group => group.Key.Place)
                    .Select(group =>
                    {
                        OperationFigure StepOf(LocationKind kind) => question.Sites[group.Key.FacilityId].ShowsLocations
                            ? OperationFigure.Of(string.Join(" / ", group.Names[kind]) is { Length: > 0 } name ? name : null)
                            : OperationFigure.Missing(OperationGap.NoRight);
                        return new OperationLine(
                            group.Key.Place.ToString(),
                            new Dictionary<OperationColumnId, OperationFigure>(StatesOf(group.Lives, question))
                            {
                                [OperationColumnId.Site] = OperationFigure.Of(question.Sites[group.Key.FacilityId].Name),
                                [OperationColumnId.Building] = StepOf(LocationKind.Building),
                                [OperationColumnId.Floor] = StepOf(LocationKind.Floor),
                                [OperationColumnId.Area] = StepOf(LocationKind.Area),
                            });
                    }),
            ],
            new OperationLine(string.Empty, StatesOf(lives, question)));
    }

    internal async Task<OperationSheet> KindsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var found = await works.ReadAsync(question, null, cancellationToken);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);
        return new OperationSheet(
            [
                .. found.GroupBy(row => (row.WorkTypeId, row.Priority, row.Status))
                    .OrderBy(group => names.TypeOf(group.Key.WorkTypeId), names.Order).ThenBy(group => group.Key.WorkTypeId)
                    .ThenBy(group => group.Key.Priority).ThenBy(group => group.Key.Status)
                    .Select(group => new OperationLine(
                        $"{group.Key.WorkTypeId}|{group.Key.Priority}|{group.Key.Status}",
                        new Dictionary<OperationColumnId, OperationFigure>
                        {
                            [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[group.Key.WorkTypeId]),
                            [OperationColumnId.Priority] = OperationFigure.Of(group.Key.Priority),
                            [OperationColumnId.Status] = OperationFigure.Of(group.Key.Status),
                            [OperationColumnId.Works] = OperationFigure.Count(group.Select(row => row.Id)),
                        })),
            ],
            TotalOf(found.Select(row => row.Id)));
    }

    /// <summary>The queue of each unit. The row without a department and a team is the work that nobody has taken over.</summary>
    internal async Task<OperationSheet> QueuesAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var lives = await works.ReadLivesAsync(question, cancellationToken);
        var names = await works.ReadNamesAsync(question, lives.ConvertAll(life => life.Work), cancellationToken);
        return new OperationSheet(
            [
                .. lives.GroupBy(life => (life.Work.FacilityId, life.Work.DepartmentId, life.Work.TeamId))
                    .OrderBy(group => question.Sites[group.Key.FacilityId].Name, names.Order)
                    .ThenBy(group => names.DepartmentOf(group.Key.DepartmentId), names.Order)
                    .ThenBy(group => names.TeamOf(group.Key.TeamId), names.Order).ThenBy(group => group.Key.FacilityId)
                    .Select(group => new OperationLine(
                        $"{group.Key.FacilityId}|{group.Key.DepartmentId}|{group.Key.TeamId}",
                        new Dictionary<OperationColumnId, OperationFigure>(StatesOf([.. group], question))
                        {
                            [OperationColumnId.Site] = OperationFigure.Of(question.Sites[group.Key.FacilityId].Name),
                            [OperationColumnId.Department] = OperationFigure.Of(names.DepartmentOf(group.Key.DepartmentId)),
                            [OperationColumnId.Team] = OperationFigure.Of(names.TeamOf(group.Key.TeamId)),
                        })),
            ],
            new OperationLine(string.Empty, StatesOf(lives, question)));
    }

    /// <summary>Every single work with what became of it.</summary>
    internal async Task<OperationSheet> TasksAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var found = await works.ReadAsync(question, null, cancellationToken);
        var ids = found.ConvertAll(row => row.Id);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);
        var spans = await works.ReadSpansAsync(found, cancellationToken);
        var creators = found.Select(row => row.CreatedBy).Distinct().ToList();
        var people = await context.MemberProfiles.Where(row => creators.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
        var (amounts, partial) = await ReadCostsAsync(question, ids, cancellationToken);

        OperationFigure OpenedBy(WorkOrder row) => !question.Sites[row.FacilityId].ShowsPersons
                ? OperationFigure.Missing(OperationGap.NoRight)
                : people.TryGetValue(row.CreatedBy, out var name)
                    ? OperationFigure.Of(name)
                    : OperationFigure.Missing(OperationGap.NotKept);

        OperationFigure TimeOf(WorkOrder row) => !question.Sites[row.FacilityId].ShowsPersons
            ? OperationFigure.Missing(OperationGap.NoRight)
            : OperationFigure.Number(OperationTime.Of([.. spans[row.Id]])?.Labour, OperationGap.NoTime);

        OperationFigure CostOf(WorkOrder row) => !question.Sites[row.FacilityId].ShowsCosts
            ? OperationFigure.Missing(OperationGap.NoRight)
            : amounts[row.Id].ToList() is { Count: > 0 } known
                ? new OperationFigure(new OperationCell(
                    Amounts: known, Gap: partial.Contains(row.Id) ? OperationGap.WithoutLabour : null))
                : OperationFigure.Missing(partial.Contains(row.Id) ? OperationGap.WithoutLabour : OperationGap.NoCost);

        return new OperationSheet(
            found.ConvertAll(row => LineOf(question, row, new()
            {
                [OperationColumnId.Number] = OperationFigure.Of(row.Number),
                [OperationColumnId.Title] = OperationFigure.Of(row.Title),
                [OperationColumnId.Site] = OperationFigure.Of(question.Sites[row.FacilityId].Name),
                [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[row.WorkTypeId]),
                [OperationColumnId.Priority] = OperationFigure.Of(row.Priority),
                [OperationColumnId.Status] = OperationFigure.Of(row.Status),
                [OperationColumnId.Department] = OperationFigure.Of(names.DepartmentOf(row.DepartmentId)),
                [OperationColumnId.Team] = OperationFigure.Of(names.TeamOf(row.TeamId)),
                [OperationColumnId.OpenedBy] = OpenedBy(row),
                [OperationColumnId.CreatedAt] = OperationFigure.Of(row.CreatedAt),
                [OperationColumnId.ClosedAt] = OperationFigure.Of(row.ClosedAt),
                [OperationColumnId.NetMinutes] = TimeOf(row),
                [OperationColumnId.Cost] = CostOf(row),
            })),
            TotalOf(ids));
    }

    /// <summary>The amounts by work and currency, and the works with labour that this person may not see.</summary>
    private async Task<(ILookup<Guid, OperationAmount> Amounts, HashSet<Guid> Partial)> ReadCostsAsync(
        OperationQuestion question, List<Guid> ids, CancellationToken cancellationToken)
    {
        if (!question.Sites.Values.Any(site => site.ShowsCosts))
        {
            return (Array.Empty<OperationAmount>().ToLookup(_ => Guid.Empty), []);
        }

        var lines = costs.Visible(question.Grants, question.UserId);
        var amounts = await lines.Shown.Where(row => row.WorkOrderId != null && ids.Contains(row.WorkOrderId.Value))
            .GroupBy(row => new { row.WorkOrderId, row.Currency })
            .Select(group => new { group.Key.WorkOrderId, group.Key.Currency, Amount = group.Sum(row => row.Amount) })
            .OrderBy(row => row.Currency).ToListAsync(cancellationToken);
        var partial = await lines.LeftOut.Where(row => row.WorkOrderId != null && ids.Contains(row.WorkOrderId.Value))
            .Select(row => row.WorkOrderId!.Value).Distinct().ToListAsync(cancellationToken);
        return (amounts.ToLookup(row => row.WorkOrderId!.Value, row => new OperationAmount(row.Currency, row.Amount)), [.. partial]);
    }

    private static OperationLine LineOf(
        OperationQuestion question, WorkOrder row, Dictionary<OperationColumnId, OperationFigure> figures)
    {
        figures[OperationColumnId.Works] = OperationFigure.Count([row.Id]);
        return new OperationLine(row.Id.ToString(), figures)
        {
            TimeZone = question.Sites[row.FacilityId].Zone.Id,
            WorkOrderId = row.Id,
        };
    }

    private static OperationLine TotalOf(IEnumerable<Guid> ids) => new(
        string.Empty,
        new Dictionary<OperationColumnId, OperationFigure> { [OperationColumnId.Works] = OperationFigure.Count(ids) });

    /// <summary>How the works stand now, and which of them were finished in the period.</summary>
    private static Dictionary<OperationColumnId, OperationFigure> StatesOf(
        List<OperationLife> lives, OperationQuestion question)
    {
        var open = lives.FindAll(life => WorkMeasures.IsOpen(life.Work.Status));
        return new Dictionary<OperationColumnId, OperationFigure>
        {
            [OperationColumnId.Works] = OperationFigure.Count(lives.Select(life => life.Work.Id)),
            [OperationColumnId.Open] = OperationFigure.Count(open.Select(life => life.Work.Id)),
            [OperationColumnId.Unassigned] = OperationFigure.Count(
                open.Where(life => life.Work.AssigneeId is null).Select(life => life.Work.Id)),
            [OperationColumnId.Late] = OperationFigure.Count(
                open.Where(life => life.IsLateAt(question.Now)).Select(life => life.Work.Id)),
            [OperationColumnId.Completed] = OperationFigure.Count(lives
                .Where(life => life.IsClosed
                    && life.Ended(question.Sites[life.Work.FacilityId].Start, question.Sites[life.Work.FacilityId].End))
                .Select(life => life.Work.Id)),
        };
    }

    /// <param name="partOf">The time that counts at a site, or null when it has none.</param>
    private static Dictionary<OperationColumnId, OperationFigure> Moves(
        List<OperationLife> lives, OperationQuestion question,
        Func<OperationSite, (DateTimeOffset Start, DateTimeOffset End)?> partOf)
    {
        var parts = question.Sites.Values.ToDictionary(site => site.Id, partOf);
        OperationFigure Count(Func<OperationLife, DateTimeOffset, DateTimeOffset, bool> counts) => OperationFigure.Count(
            lives.Where(life => parts[life.Work.FacilityId] is var (start, end) && counts(life, start, end))
                .Select(life => life.Work.Id));
        return new Dictionary<OperationColumnId, OperationFigure>
        {
            [OperationColumnId.Opened] = Count((life, start, end) => life.Work.CreatedAt >= start && life.Work.CreatedAt < end),
            [OperationColumnId.Completed] = Count((life, start, end) => life.IsClosed && life.Ended(start, end)),
            [OperationColumnId.Cancelled] = Count((life, start, end) => life.IsCancelled && life.Ended(start, end)),
            [OperationColumnId.OpenAtEnd] = Count((life, _, end) => life.IsOpenAt(end)),
        };
    }

    /// <summary>
    /// The days or the weeks of the period that began at a site. The first and the last one hold only what belongs to the
    /// period. A day with a change of the clock has 23 or 25 hours.
    /// </summary>
    private static List<Part> PartsOf(OperationSite site, OperationQuestion question, int days)
    {
        var first = question.Period.From!.Value;
        var on = days == DaysInWeek ? first.AddDays(-(((int)first.DayOfWeek + DaysInWeek - 1) % DaysInWeek)) : first;
        var last = Earlier(question.Period.To!.Value, site.Zone.DayOf(question.Now));
        List<Part> parts = [];
        for (; on <= last; on = on.AddDays(days))
        {
            var start = WorkingTime.ToUtc(on, 0, site.Zone);
            var end = WorkingTime.ToUtc(on.AddDays(days), 0, site.Zone);
            start = start < site.Start ? site.Start : start;
            end = Earlier(end, site.End);
            if (start < end && start <= question.Now)
            {
                parts.Add(new Part(on, start, end));
            }
        }

        return parts;
    }

    private static DateTimeOffset? FirstOf(IEnumerable<DateTimeOffset> times) =>
        times.Select(time => (DateTimeOffset?)time).Min();

    private static DateTimeOffset Earlier(DateTimeOffset one, DateTimeOffset other) => one < other ? one : other;

    private static DateOnly Earlier(DateOnly one, DateOnly other) => one < other ? one : other;

    private static string KeyOf(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed record Part(DateOnly On, DateTimeOffset Start, DateTimeOffset End);
}
