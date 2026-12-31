using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Reports;

/// <summary>The views from which a manager steps in: where the load is, what comes back and what stands still (ADR-0078).</summary>
public sealed class OperationInterventionViews(
    ProteoDbContext context, OperationWorks works, OperationPlaceReader places, PersonTimeReader times,
    AssignmentRules assignments)
{
    private const int HoursInDay = 24;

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

    private sealed record ShiftPiece(int Hour, string Shift, double Minutes);
}
