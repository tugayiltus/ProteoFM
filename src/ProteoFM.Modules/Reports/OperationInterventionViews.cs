using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Reports;

/// <summary>The views from which a manager steps in: where the load is, what comes back and what stands still (ADR-0078).</summary>
public sealed class OperationInterventionViews(
    ProteoDbContext context, OperationWorks works, OperationPlaceReader places, PersonTimeReader times,
    AssignmentRules assignments, PersonDirectory people)
{
    private const int HoursInDay = 24;
    private const int Hundred = 100;
    private const string Reopened = "work_order.reopened";

    private static readonly Dictionary<string, OperationTerm> Groups = new(StringComparer.Ordinal)
    {
        ["preventive"] = OperationTerm.WorkOfMaintenance,
        ["predictive"] = OperationTerm.WorkOfMaintenance,
        ["periodic"] = OperationTerm.WorkOfMaintenance,
        ["calibration"] = OperationTerm.WorkOfMeasurement,
        ["condition_monitoring"] = OperationTerm.WorkOfMeasurement,
        ["inspection"] = OperationTerm.WorkOfInspection,
        ["compliance"] = OperationTerm.WorkOfInspection,
        ["corrective"] = OperationTerm.WorkOnFault,
        ["emergency"] = OperationTerm.WorkOnFault,
        ["downtime"] = OperationTerm.WorkOnFault,
    };

    /// <summary>
    /// What came in each hour of the day, what was worked on in it, and how many people the shifts had. An hour is one of the
    /// clock of the site, so the same moment stands in different rows for two sites in different zones.
    /// </summary>
    internal async Task<OperationSheet> HoursAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var there = await works.ReadAsync(question, null, cancellationToken);
        var opened = there.FindAll(work => OperationWorks.IsEntered(question, work));
        var requests = await works.ReadRequestsAsync(question, cancellationToken);
        var pieces = await ReadPiecesAsync(question, there, cancellationToken);
        var shifts = new Dictionary<Guid, List<ShiftPiece>>();
        foreach (var site in question.Sites.Values.Where(site => site.PlansWork))
        {
            shifts[site.Id] = await ReadShiftsAsync(question, site, cancellationToken);
        }

        int HourOf(WorkOrder work) => OperationHours.Of(work.CreatedAt, question.Sites[work.FacilityId].Zone);
        var openedAt = opened.ToLookup(work => (work.FacilityId, HourOf(work)), work => work.Id);
        var requestedAt = requests.ToLookup(work => (work.FacilityId, HourOf(work)), work => work.Id);
        var workedAt = pieces.ToLookup(piece => (piece.SiteId, piece.Hour));
        OperationGap? Judge(IEnumerable<WorkPiece> part) => OperationPrivacy.Judge(
            part.Where(piece => !question.Sites[piece.SiteId].ShowsPersons).Select(piece => piece.UserId));

        // A total next to all the other rows would tell the one that is left out.
        var hidden = workedAt.Any(hour => Judge(hour) is not null) ? OperationGap.FewPersons : Judge(pieces);
        Dictionary<OperationColumnId, OperationFigure> WorkOf(IReadOnlyCollection<WorkPiece> part, OperationGap? gap) => new()
        {
            [OperationColumnId.Worked] = gap is { } reason
                ? OperationFigure.Missing(reason)
                : OperationFigure.Count(part.Select(piece => piece.WorkId)),
            [OperationColumnId.NetMinutes] = gap is { } known
                ? OperationFigure.Missing(known)
                : OperationFigure.Number(
                    part.Count == 0 ? null : decimal.Round((decimal)part.Sum(piece => piece.Minutes)), OperationGap.NoTime),
        };

        return new OperationSheet(
            [
                .. question.Sites.Values.OrderBy(site => site.Name, question.Names).ThenBy(site => site.Id)
                    .SelectMany(site => Enumerable.Range(0, HoursInDay).Select(hour =>
                    {
                        List<WorkPiece> part = [.. workedAt[(site.Id, hour)]];
                        return new OperationLine(
                            $"{site.Id}|{hour}",
                            new Dictionary<OperationColumnId, OperationFigure>(WorkOf(part, Judge(part)))
                            {
                                [OperationColumnId.Site] = OperationFigure.Of(site.Name),
                                [OperationColumnId.Hour] = OperationFigure.Number(hour),
                                [OperationColumnId.Requests] = OperationFigure.Count(requestedAt[(site.Id, hour)]),
                                [OperationColumnId.Opened] = OperationFigure.Count(openedAt[(site.Id, hour)]),
                                [OperationColumnId.Shift] = shifts.TryGetValue(site.Id, out var known)
                                    ? OperationFigure.Of(NamesOf(known.Where(piece => piece.Hour == hour), question))
                                    : OperationFigure.Missing(OperationGap.NoRight),
                                [OperationColumnId.CapacityMinutes] = shifts.TryGetValue(site.Id, out var free)
                                    ? CapacityOf(free, piece => piece.Hour == hour)
                                    : OperationFigure.Missing(OperationGap.NoRight),
                            })
                        {
                            TimeZone = site.Zone.Id,
                        };
                    })),
            ],
            new OperationLine(
                string.Empty,
                new Dictionary<OperationColumnId, OperationFigure>(WorkOf(pieces, hidden))
                {
                    [OperationColumnId.Requests] = OperationFigure.Count(requests.Select(work => work.Id)),
                    [OperationColumnId.Opened] = OperationFigure.Count(opened.Select(work => work.Id)),
                    [OperationColumnId.CapacityMinutes] = shifts.Count == question.Sites.Count
                        ? CapacityOf([.. shifts.Values.SelectMany(site => site)], _ => true)
                        : OperationFigure.Missing(OperationGap.NoRight),
                }));

        static string? NamesOf(IEnumerable<ShiftPiece> part, OperationQuestion question) =>
            string.Join(", ", part.Select(piece => piece.Shift).Distinct().Order(question.Names)) is { Length: > 0 } names
                ? names
                : null;

        // An hour outside of all shifts has no capacity. A site without any shift has one that nobody entered.
        static OperationFigure CapacityOf(List<ShiftPiece> known, Func<ShiftPiece, bool> belongs) => OperationFigure.Number(
            known.Count == 0 ? null : decimal.Round((decimal)known.Where(belongs).Sum(piece => piece.Minutes)),
            OperationGap.NotKept);
    }

    /// <summary>Which groups of work a place has. A kind that the organization added itself belongs to no group.</summary>
    internal async Task<OperationSheet> GroupsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var lives = await works.ReadLivesAsync(question, cancellationToken);
        List<WorkOrder> found = lives.ConvertAll(life => life.Work);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);
        var located = await places.ReadAsync(question, found, cancellationToken);
        return new OperationSheet(
            [
                .. lives.GroupBy(life => (Place: located.PlaceOf(life.Work), life.Work.FacilityId, life.Work.WorkTypeId))
                    .OrderBy(group => GroupOf(names.Types[group.Key.WorkTypeId]))
                    .ThenBy(group => names.TypeOf(group.Key.WorkTypeId), names.Order).ThenBy(group => group.Key.WorkTypeId)
                    .ThenBy(group => located.PathOf(group.Key.Place), names.Order).ThenBy(group => group.Key.Place)
                    .Select(group => new OperationLine(
                        $"{group.Key.WorkTypeId}|{group.Key.Place}",
                        new Dictionary<OperationColumnId, OperationFigure>(
                        [
                            .. OperationWorkViews.StatesOf([.. group], question),
                            .. located.StepsOf(group.Key.Place, group.Key.FacilityId),
                        ])
                        {
                            [OperationColumnId.WorkGroup] = OperationFigure.Of(GroupOf(names.Types[group.Key.WorkTypeId])),
                            [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[group.Key.WorkTypeId]),
                        })),
            ],
            new OperationLine(string.Empty, OperationWorkViews.StatesOf(lives, question)));
    }

    /// <summary>
    /// Three things that look alike and are counted apart: a new fault of the same kind at the same asset, work that comes
    /// again because a rule says so, and one work that was opened again.
    /// </summary>
    internal async Task<OperationSheet> FaultsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var days = await context.Tenants.Where(row => row.Id == question.Active.TenantId).Select(row => row.RepeatDays)
            .SingleAsync(cancellationToken);
        var there = await works.ReadAsync(question, null, cancellationToken);
        // An earlier fault counts whatever the filter says, or a filter would turn a repeated fault into a first one.
        var around = await works.ReadAsync(
            question with
            {
                Filter = new OperationFilter(FacilityId: question.Filter.FacilityId),
                Period = question.Period with { From = question.Period.From!.Value.AddDays(-days), FromTime = null },
            },
            null, cancellationToken);
        var traits = await ReadTraitsAsync([.. there.Concat(around).DistinctBy(work => work.Id)], cancellationToken);
        var faults = around.FindAll(work => traits[work.Id].IsFault)
            .ToLookup(work => (work.AssetId, traits[work.Id].KindId), work => work.CreatedAt);
        var ids = there.ConvertAll(work => work.Id);
        var reopenings = (await context.AuditEvents
            .Where(row => row.SubjectType == WorkOrder.Subject && row.Action == Reopened && ids.Contains(row.SubjectId))
            .Select(row => new { row.SubjectId, row.OccurredAt }).ToListAsync(cancellationToken))
            .ToLookup(row => row.SubjectId, row => row.OccurredAt);

        var found = there.ConvertAll(work =>
        {
            var (site, trait) = (question.Sites[work.FacilityId], traits[work.Id]);
            var isEntered = OperationWorks.IsEntered(question, work);
            return new FaultWork(
                work, trait, isEntered && trait.IsFault, isEntered && trait.IsPlanned,
                IsRepeated: faults[(work.AssetId, trait.KindId)].Any(
                    at => at < work.CreatedAt && at >= work.CreatedAt.AddDays(-days)),
                reopenings[work.Id].Count(at => at >= site.Start && at < site.End));
        }).FindAll(one => one.IsNew || one.IsPlanned || one.Reopenings > 0);
        var assets = await ReadAssetsAsync(found.Select(one => one.Work.AssetId), cancellationToken);
        return new OperationSheet(
            [
                .. found.GroupBy(one => (one.Work.FacilityId, one.Work.AssetId, one.Trait.KindId, one.Trait.Kind))
                    .OrderBy(group => question.Sites[group.Key.FacilityId].Name, question.Names)
                    .ThenBy(group => group.Key.FacilityId)
                    .ThenBy(group => group.Key.AssetId is { } id ? assets[id] : null, question.Names)
                    .ThenBy(group => group.Key.AssetId).ThenBy(group => group.Key.Kind, question.Names)
                    .ThenBy(group => group.Key.KindId)
                    .Select(group => new OperationLine(
                        $"{group.Key.FacilityId}|{group.Key.AssetId}|{group.Key.KindId}",
                        new Dictionary<OperationColumnId, OperationFigure>(CountsOf([.. group]))
                        {
                            [OperationColumnId.Site] = OperationFigure.Of(question.Sites[group.Key.FacilityId].Name),
                            [OperationColumnId.Asset] = OperationFigure.Of(
                                group.Key.AssetId is { } id ? assets[id] : null),
                            [OperationColumnId.FaultKind] = OperationFigure.Of(group.Key.Kind),
                        })),
            ],
            new OperationLine(string.Empty, CountsOf(found)))
        {
            RepeatDays = days,
        };

        static Dictionary<OperationColumnId, OperationFigure> CountsOf(List<FaultWork> part)
        {
            var known = part.FindAll(one => one.IsNew && one.Work.AssetId is not null && one.Trait.KindId is not null);
            return new Dictionary<OperationColumnId, OperationFigure>
            {
                [OperationColumnId.Faults] = OperationFigure.Count(part.Where(one => one.IsNew).Select(one => one.Work.Id)),
                [OperationColumnId.RepeatedFaults] = known.Count == 0 && part.Exists(one => one.IsNew)
                    ? OperationFigure.Missing(OperationGap.NoFaultKind)
                    : OperationFigure.Count(known.Where(one => one.IsRepeated).Select(one => one.Work.Id)),
                [OperationColumnId.PlannedRepeats] = OperationFigure.Count(
                    part.Where(one => one.IsPlanned).Select(one => one.Work.Id)),
                [OperationColumnId.Reopened] = OperationFigure.Count(
                    part.Where(one => one.Reopenings > 0).Select(one => one.Work.Id)),
                [OperationColumnId.Reopenings] = OperationFigure.Number(part.Sum(one => one.Reopenings)),
            };
        }
    }

    /// <summary>
    /// Open works whose target has passed or that nobody has, with the time that is left. A target that stands still keeps the
    /// time that was left when it stopped.
    /// </summary>
    internal async Task<OperationSheet> AgeingAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var lives = (await works.ReadLivesAsync(question, cancellationToken)).FindAll(
            life => WorkMeasures.IsOpen(life.Work.Status) && (life.IsLateAt(question.Now) || life.Work.AssigneeId is null));
        List<WorkOrder> found = lives.ConvertAll(life => life.Work);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);
        var first = await ReadFirstTargetsAsync(found.ConvertAll(row => row.Id), cancellationToken);
        var persons = await ReadPersonsAsync(question, found, cancellationToken);

        Dictionary<OperationColumnId, OperationFigure> CountsOf(IReadOnlyCollection<OperationLife> part) => new()
        {
            [OperationColumnId.Works] = OperationFigure.Count(part.Select(life => life.Work.Id)),
            [OperationColumnId.Late] = OperationFigure.Count(
                part.Where(life => life.IsLateAt(question.Now)).Select(life => life.Work.Id)),
            [OperationColumnId.Unassigned] = OperationFigure.Count(
                part.Where(life => life.Work.AssigneeId is null).Select(life => life.Work.Id)),
        };

        return new OperationSheet(
            [
                .. lives.OrderBy(life => life.DueAt ?? DateTimeOffset.MaxValue).ThenBy(life => life.Work.CreatedAt)
                    .ThenBy(life => life.Work.Id).Select(life => OperationWorkViews.LineOf(question, life.Work, new(CountsOf([life]))
                    {
                        [OperationColumnId.Number] = OperationFigure.Of(life.Work.Number),
                        [OperationColumnId.Title] = OperationFigure.Of(life.Work.Title),
                        [OperationColumnId.Site] = OperationFigure.Of(question.Sites[life.Work.FacilityId].Name),
                        [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[life.Work.WorkTypeId]),
                        [OperationColumnId.Priority] = OperationFigure.Of(life.Work.Priority),
                        [OperationColumnId.Status] = OperationFigure.Of(life.Work.Status),
                        [OperationColumnId.FirstDueAt] = TargetOf(
                            first.TryGetValue(life.Work.Id, out var at) ? at : life.DueAt),
                        [OperationColumnId.DueAt] = TargetOf(life.DueAt),
                        [OperationColumnId.LeftMinutes] = life.DueAt is { } due
                            ? OperationFigure.Number(MinutesBetween(
                                life.StoppedAt < question.Now ? life.StoppedAt.Value : question.Now, due))
                            : OperationFigure.Missing(OperationGap.NoTarget),
                        [OperationColumnId.Person] = PersonOf(question, life.Work, persons),
                    })),
            ],
            new OperationLine(string.Empty, CountsOf(lives)));
    }

    /// <summary>
    /// How many works missed their target at a building and in a department, beside as many days before. A share says little
    /// without its number of works, so both numbers stand beside the shares.
    /// </summary>
    internal async Task<OperationSheet> TrendAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var before = Before(question);
        var now = await ReadPartAsync(question, cancellationToken);
        var then = await ReadPartAsync(before, cancellationToken);
        List<WorkOrder> found = [.. now.Concat(then).Select(life => life.Work).DistinctBy(work => work.Id)];
        var located = await places.ReadAsync(question, found, cancellationToken);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);

        (Guid SiteId, string? Building, Guid? Department) PlaceOf(OperationLife life) => (
            life.Work.FacilityId, located.BuildingOf(located.PlaceOf(life.Work)), life.Work.DepartmentId);
        var (thereNow, thereThen) = (now.ToLookup(PlaceOf), then.ToLookup(PlaceOf));
        return new OperationSheet(
            [
                .. thereNow.Select(group => group.Key).Union(thereThen.Select(group => group.Key))
                    .OrderBy(place => question.Sites[place.SiteId].Name, question.Names).ThenBy(place => place.SiteId)
                    .ThenBy(place => place.Building, question.Names)
                    .ThenBy(place => names.DepartmentOf(place.Department), question.Names).ThenBy(place => place.Department)
                    .Select(place => new OperationLine(
                        $"{place.SiteId}|{place.Department}|{place.Building}",
                        new Dictionary<OperationColumnId, OperationFigure>(
                            TrendOf([.. thereNow[place]], [.. thereThen[place]], question, before))
                        {
                            [OperationColumnId.Site] = OperationFigure.Of(question.Sites[place.SiteId].Name),
                            [OperationColumnId.Building] = question.Sites[place.SiteId].ShowsLocations
                                ? OperationFigure.Of(place.Building)
                                : OperationFigure.Missing(OperationGap.NoRight),
                            [OperationColumnId.Department] = OperationFigure.Of(names.DepartmentOf(place.Department)),
                        })),
            ],
            new OperationLine(string.Empty, TrendOf(now, then, question, before)));
    }

    private static Dictionary<OperationColumnId, OperationFigure> TrendOf(
        List<OperationLife> now, List<OperationLife> then, OperationQuestion question, OperationQuestion before)
    {
        var (targets, late) = LateIn(now, question);
        var (earlierTargets, earlierLate) = LateIn(then, before);
        var (rate, earlierRate) = (RateOf(late, targets), RateOf(earlierLate, earlierTargets));
        return new Dictionary<OperationColumnId, OperationFigure>
        {
            [OperationColumnId.Works] = OperationFigure.Count(now.Select(life => life.Work.Id)),
            [OperationColumnId.WithTarget] = OperationFigure.Count(targets),
            [OperationColumnId.Late] = OperationFigure.Count(late),
            [OperationColumnId.LateRate] = Share(rate),
            [OperationColumnId.PreviousWorks] = OperationFigure.Count(earlierTargets),
            [OperationColumnId.PreviousLateRate] = Share(earlierRate),
            [OperationColumnId.RateDifference] = Share(rate - earlierRate),
        };

        static OperationFigure Share(decimal? value) => OperationFigure.Number(
            value is { } known ? decimal.Round(known, 1) : null, OperationGap.NoSamples);

        static decimal? RateOf(List<Guid> part, List<Guid> all) =>
            all.Count == 0 ? null : (decimal)Hundred * part.Count / all.Count;

        static (List<Guid> Targets, List<Guid> Late) LateIn(List<OperationLife> lives, OperationQuestion question)
        {
            var known = lives.FindAll(life => life.DueAt is not null);
            var late = known.FindAll(life => life.IsLateAt(
                OperationWorkViews.Earlier(question.Sites[life.Work.FacilityId].End, question.Now)));
            return (known.ConvertAll(life => life.Work.Id), late.ConvertAll(life => life.Work.Id));
        }
    }

    /// <summary>The works that were there between the first and the last moment of the period at their site.</summary>
    private async Task<List<OperationLife>> ReadPartAsync(OperationQuestion question, CancellationToken cancellationToken) =>
        (await works.ReadLivesAsync(question, cancellationToken)).FindAll(life => life.IsThere(
            question.Sites[life.Work.FacilityId].Start, question.Sites[life.Work.FacilityId].End));

    /// <summary>
    /// The same question about as many days directly before. When the period is not over, the other one stops at the same
    /// time of the day, so that both are equally long.
    /// </summary>
    private static OperationQuestion Before(OperationQuestion question)
    {
        var (from, to) = (question.Period.From!.Value, question.Period.To!.Value);
        var days = to.DayNumber - from.DayNumber + 1;
        var period = new WorkPeriod(from.AddDays(-days), to.AddDays(-days), question.Period.FromTime, question.Period.ToTime);
        return question with
        {
            Period = period,
            Sites = question.Sites.Values.ToDictionary(site => site.Id, site =>
            {
                var (start, end) = period.In(site.Zone.Id, question.Now);
                var time = TimeZoneInfo.ConvertTime(question.Now, site.Zone);
                return site with
                {
                    Start = start,
                    End = question.Now < site.End
                        ? WorkingTime.ToUtc(
                            DateOnly.FromDateTime(time.DateTime).AddDays(-days), (int)time.TimeOfDay.TotalMinutes, site.Zone)
                        : end,
                };
            }),
        };
    }

    /// <summary>
    /// The first target that is still known: the one of the maintenance plan, the one before the first postponement or the
    /// first promise. A date that somebody typed over is not kept.
    /// </summary>
    private async Task<Dictionary<Guid, DateTimeOffset>> ReadFirstTargetsAsync(
        List<Guid> ids, CancellationToken cancellationToken)
    {
        var promises = await context.SlaPeriods.Where(row => ids.Contains(row.WorkOrderId) && row.ResolutionDueAt != null)
            .OrderByDescending(row => row.StartedAt)
            .Select(row => new { row.WorkOrderId, DueAt = row.ResolutionDueAt!.Value })
            .ToListAsync(cancellationToken);
        var stops = await context.AuditEvents
            .Where(row => row.SubjectType == WorkOrder.Subject && row.Action == PostponedWork.Action
                && ids.Contains(row.SubjectId))
            .OrderByDescending(row => row.OccurredAt).Select(row => new { row.SubjectId, row.Details })
            .ToListAsync(cancellationToken);
        var planned = await context.MaintenanceOccurrences
            .Where(row => row.WorkOrderId != null && ids.Contains(row.WorkOrderId.Value))
            .Select(row => new { WorkOrderId = row.WorkOrderId!.Value, row.FirstDueAt }).ToListAsync(cancellationToken);
        Dictionary<Guid, DateTimeOffset> first = [];
        foreach (var promise in promises)
        {
            first[promise.WorkOrderId] = promise.DueAt;
        }

        foreach (var stop in stops)
        {
            if (JsonSerializer.Deserialize<PostponedWork>(stop.Details, JsonSerializerOptions.Web)?.DueAt is { } due)
            {
                first[stop.SubjectId] = due;
            }
        }

        foreach (var occurrence in planned)
        {
            first[occurrence.WorkOrderId] = occurrence.FirstDueAt;
        }

        return first;
    }

    private async Task<Dictionary<Guid, string>> ReadPersonsAsync(
        OperationQuestion question, List<WorkOrder> found, CancellationToken cancellationToken)
    {
        List<Guid> shown = [.. found.Where(row => question.Sites[row.FacilityId].ShowsPersons)
            .Select(row => row.AssigneeId).OfType<Guid>().Distinct()];
        return (await people.ReadAsync(shown, cancellationToken)).ToDictionary(person => person.Id, person => person.Name);
    }

    private static OperationFigure PersonOf(OperationQuestion question, WorkOrder row, Dictionary<Guid, string> persons) =>
        question.Sites[row.FacilityId].ShowsPersons
            ? OperationFigure.Of(row.AssigneeId is { } id ? persons.GetValueOrDefault(id) : null)
            : OperationFigure.Missing(OperationGap.NoRight);

    private static OperationFigure TargetOf(DateTimeOffset? at) =>
        at is null ? OperationFigure.Missing(OperationGap.NoTarget) : OperationFigure.Of(at);

    private static decimal MinutesBetween(DateTimeOffset from, DateTimeOffset until) =>
        decimal.Floor((decimal)(until - from).TotalMinutes);

    /// <summary>
    /// Work of a rule is never a fault, whatever its type. The way of failing that somebody recorded with the stop says more
    /// than the category of the request, so it comes first.
    /// </summary>
    private async Task<Dictionary<Guid, FaultTrait>> ReadTraitsAsync(
        List<WorkOrder> rows, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var planned = await context.MaintenanceOccurrences
            .Where(row => row.WorkOrderId != null && ids.Contains(row.WorkOrderId.Value))
            .Select(row => row.WorkOrderId!.Value).ToHashSetAsync(cancellationToken);
        var stops = (await (
            from stop in context.Downtimes
            where !stop.IsPlanned && stop.WorkOrderId != null && ids.Contains(stop.WorkOrderId.Value)
            join mode in context.FailureModes on stop.FailureModeId equals mode.Id into modes
            from mode in modes.DefaultIfEmpty()
            orderby stop.StartedAt descending, stop.Id
            select new { WorkOrderId = stop.WorkOrderId!.Value, stop.FailureModeId, Mode = mode == null ? null : mode.Name })
            .ToListAsync(cancellationToken)).ToLookup(stop => stop.WorkOrderId);
        var typeIds = rows.Select(row => row.WorkTypeId).Distinct().ToList();
        var types = await context.WorkTypes.Where(row => typeIds.Contains(row.Id))
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name)).ToDictionaryAsync(row => row.Id, cancellationToken);
        var categoryIds = rows.Select(row => row.CategoryId).OfType<Guid>().Distinct().ToList();
        var categories = await context.RequestCategories.Where(row => categoryIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        return rows.ToDictionary(row => row.Id, row =>
        {
            var isPlanned = row.RecursFromId is not null || planned.Contains(row.Id);
            var mode = stops[row.Id].FirstOrDefault(stop => stop.FailureModeId is not null);
            return new FaultTrait(
                IsFault: !isPlanned && row.Status is not WorkOrderStatus.Cancelled
                    && (stops[row.Id].Any() || GroupOf(types[row.WorkTypeId]) is OperationTerm.WorkOnFault),
                isPlanned, mode?.FailureModeId ?? row.CategoryId,
                mode?.Mode ?? (row.CategoryId is { } category ? categories.GetValueOrDefault(category) : null));
        });
    }

    private async Task<Dictionary<Guid, string>> ReadAssetsAsync(
        IEnumerable<Guid?> assetIds, CancellationToken cancellationToken)
    {
        var ids = assetIds.OfType<Guid>().Distinct().ToList();
        return await context.Assets.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
    }

    private static OperationTerm GroupOf(WorkTypeReference type) =>
        type.Key is { } key && Groups.TryGetValue(key, out var group) ? group : OperationTerm.OtherWork;

    /// <summary>The net time of the works in the period, cut into the hours of the day.</summary>
    private async Task<List<WorkPiece>> ReadPiecesAsync(
        OperationQuestion question, List<WorkOrder> found, CancellationToken cancellationToken)
    {
        var spans = await works.ReadSpansAsync(found, cancellationToken);
        return
        [
            .. found.SelectMany(work => spans[work.Id].Where(span => span.StartedAt < span.EndedAt).SelectMany(span =>
            {
                var site = question.Sites[work.FacilityId];
                var start = span.StartedAt > site.Start ? span.StartedAt : site.Start;
                var end = OperationWorkViews.Earlier(span.EndedAt, site.End);

                // The entered minutes count, as in the other views. The clock only tells to which hours they belong.
                var share = span.Minutes / (span.EndedAt - span.StartedAt).TotalMinutes;
                return OperationHours.Split(start, end, site.Zone).Select(
                    part => new WorkPiece(site.Id, part.Hour, work.Id, span.UserId, part.Length.TotalMinutes * share));
            })),
        ];
    }

    /// <summary>
    /// The shifts of the people who are asked for, cut into the hours of the day. Somebody in two shifts at once counts once.
    /// Whoever plans at a site sees the same in the schedule, person by person.
    /// </summary>
    private async Task<List<ShiftPiece>> ReadShiftsAsync(
        OperationQuestion question, OperationSite site, CancellationToken cancellationToken)
    {
        var (filter, members) = (question.Filter, assignments.TechniciansOf(site.Id, default));
        if (filter.AssigneeId is { } assignee)
        {
            members = members.Where(member => member.Id == assignee);
        }

        if (filter.TeamId is { } team)
        {
            members = members.Where(member => context.TeamMembers.Any(
                row => row.TeamId == team && row.MembershipId == member.Id));
        }

        if (filter.DepartmentId is { } department)
        {
            members = members.Where(member => context.DepartmentMembers.Any(
                row => row.DepartmentId == department && row.MembershipId == member.Id));
        }

        var end = OperationWorkViews.Earlier(site.End, question.Now);
        if (end <= site.Start)
        {
            return [];
        }

        // A night shift of the day before goes on in the first one.
        var people = await members.Select(member => member.Id).ToListAsync(cancellationToken);
        var known = await times.ReadAsync(
            site.Id, people, site.Zone.DayOf(site.Start).AddDays(-1), site.Zone.DayOf(end), site.Zone, cancellationToken);
        List<ShiftPiece> pieces = [];
        foreach (var person in known.Values)
        {
            List<TimeSlot> taken = [.. person.Absences];
            foreach (var shift in person.Shifts.Where(row => filter.ShiftId is null || row.Shift.Id == filter.ShiftId))
            {
                pieces.AddRange(ShiftTimes.Free(shift.Time, taken).SelectMany(free => OperationHours.Split(
                    free.StartsAt > site.Start ? free.StartsAt : site.Start, OperationWorkViews.Earlier(free.EndsAt, end), site.Zone))
                    .Select(part => new ShiftPiece(part.Hour, shift.Shift.Name, part.Length.TotalMinutes)));
                taken.Add(shift.Time);
            }
        }

        return pieces;
    }

    private sealed record WorkPiece(Guid SiteId, int Hour, Guid WorkId, Guid UserId, double Minutes);

    /// <param name="KindId">The way of failing or the category. Null when nobody said what broke.</param>
    private sealed record FaultTrait(bool IsFault, bool IsPlanned, Guid? KindId, string? Kind);

    private sealed record FaultWork(
        WorkOrder Work, FaultTrait Trait, bool IsNew, bool IsPlanned, bool IsRepeated, int Reopenings);

    private sealed record ShiftPiece(int Hour, string Shift, double Minutes);
}
