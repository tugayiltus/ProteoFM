using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>The views about the time of completed work: how much was finished in an hour, and how the plan compares.</summary>
public sealed class OperationTimeViews(ProteoDbContext context, OperationWorks works)
{
    private const char KeySeparator = '|';

    internal async Task<OperationSheet> ProductivityAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var found = await works.ReadAsync(question, WorkMeasure.Completed, cancellationToken);
        var spans = await works.ReadSpansAsync(found, cancellationToken);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);
        var groups = found.GroupBy(row => (row.FacilityId, row.WorkTypeId, row.DepartmentId, row.TeamId))
            .Select(group => (group.Key, Works: group.ToList(), Gap: OperationPrivacy.Judge(question, group, spans)))
            .OrderBy(group => question.Sites[group.Key.FacilityId].Name, names.Order)
            .ThenBy(group => names.TypeOf(group.Key.WorkTypeId), names.Order)
            .ThenBy(group => names.DepartmentOf(group.Key.DepartmentId), names.Order)
            .ThenBy(group => names.TeamOf(group.Key.TeamId), names.Order).ToList();

        // A total next to all the other rows would tell the one that is left out.
        var hidden = groups.Exists(group => group.Gap is not null)
            ? OperationGap.FewPersons
            : OperationPrivacy.Judge(question, found, spans);
        return new OperationSheet(
            groups.ConvertAll(group => new OperationLine(
                Key(group.Key.FacilityId, group.Key.WorkTypeId, group.Key.DepartmentId, group.Key.TeamId),
                new Dictionary<OperationColumnId, OperationFigure>(FiguresOf(group.Works, spans, group.Gap))
                {
                    [OperationColumnId.Site] = OperationFigure.Of(question.Sites[group.Key.FacilityId].Name),
                    [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[group.Key.WorkTypeId]),
                    [OperationColumnId.Department] = OperationFigure.Of(names.DepartmentOf(group.Key.DepartmentId)),
                    [OperationColumnId.Team] = OperationFigure.Of(names.TeamOf(group.Key.TeamId)),
                })),
            new OperationLine(string.Empty, FiguresOf(found, spans, hidden)));
    }

    /// <summary>
    /// Compares only like with like: the same kind of work, the same template, the same version of its procedure and the same
    /// group of assets. So there is no median for all rows.
    /// </summary>
    internal async Task<OperationSheet> PerformanceAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var found = await works.ReadAsync(question, WorkMeasure.Completed, cancellationToken);
        var ids = found.ConvertAll(row => row.Id);
        var spans = await works.ReadSpansAsync(found, cancellationToken);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);
        var labels = await ReadLabelsAsync(found, cancellationToken);
        var targets = (await context.SlaPeriods
            .Where(row => ids.Contains(row.WorkOrderId) && !row.IsReopened && row.ResolutionDueAt != null)
            .Select(row => new { row.WorkOrderId, row.StartedAt, DueAt = row.ResolutionDueAt!.Value })
            .ToListAsync(cancellationToken))
            .ToLookup(row => row.WorkOrderId, row => Round((row.DueAt - row.StartedAt).TotalMinutes));
        var people = question.Filter.ByPerson ? await ReadPeopleAsync(spans, cancellationToken) : [];

        OperationGap? Judge(IEnumerable<WorkOrder> part) => OperationPrivacy.Judge(question, part, spans);

        List<OperationLine> lines = [];
        foreach (var group in found
            .GroupBy(row => new Likeness(
                row.WorkTypeId, row.TemplateId, row.ProcedureVersionId,
                row.AssetId is { } asset ? labels.GroupOfAsset.GetValueOrDefault(asset) : null))
            .OrderBy(group => names.TypeOf(group.Key.WorkTypeId), names.Order)
            .ThenBy(group => labels.TemplateOf(group.Key), names.Order).ThenBy(group => labels.VersionOf(group.Key))
            .ThenBy(group => labels.GroupOf(group.Key), names.Order).ThenBy(group => group.Key.TemplateId)
            .ThenBy(group => group.Key.ProcedureVersionId).ThenBy(group => group.Key.AssetGroupId))
        {
            var like = new Dictionary<OperationColumnId, OperationFigure>
            {
                [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[group.Key.WorkTypeId]),
                [OperationColumnId.Template] = OperationFigure.Of(labels.TemplateOf(group.Key)),
                [OperationColumnId.ProcedureVersion] = OperationFigure.Of(labels.VersionOf(group.Key)),
                [OperationColumnId.AssetGroup] = OperationFigure.Of(labels.GroupOf(group.Key)),
            };
            var key = Key(group.Key.WorkTypeId, group.Key.TemplateId, group.Key.ProcedureVersionId, group.Key.AssetGroupId);
            if (question.Filter.ByPerson)
            {
                lines.AddRange(Split(key, like, [.. group], spans, targets, people, names.Order));
            }
            else
            {
                lines.Add(new OperationLine(
                    key, Joined(like, TimesOf([.. group], id => [.. spans[id]], targets, Judge))));
            }
        }

        var totals = TimesOf(found, id => [.. spans[id]], targets, Judge)
            .ToDictionary(
                row => row.Key,
                row => row.Value.Works is null ? OperationFigure.Missing(OperationGap.NotComparable) : row.Value);
        return new OperationSheet(lines, new OperationLine(string.Empty, totals));
    }

    /// <summary>One row for each person, in the order of the names. It is no ranking, and nothing is decided from it.</summary>
    private static IEnumerable<OperationLine> Split(
        string key, Dictionary<OperationColumnId, OperationFigure> like, List<WorkOrder> group,
        ILookup<Guid, OperationSpan> spans, ILookup<Guid, decimal> targets, Dictionary<Guid, string> people,
        StringComparer order)
    {
        var users = group.SelectMany(row => spans[row.Id]).Select(span => span.UserId).Distinct();
        return users.OrderBy(user => people.GetValueOrDefault(user), order).ThenBy(user => user).Select(user =>
        {
            List<OperationSpan> OwnOf(Guid id) => [.. spans[id].Where(span => span.UserId == user)];
            var figures = Joined(like, TimesOf(group.FindAll(row => OwnOf(row.Id).Count > 0), OwnOf, targets, _ => null));
            figures[OperationColumnId.Person] = people.TryGetValue(user, out var name)
                ? OperationFigure.Of(name)
                : OperationFigure.Missing(OperationGap.NotKept);

            // The plan is for the whole work. Next to the time of one of its people it would tell something wrong.
            figures[OperationColumnId.DeviationMinutes] = OperationFigure.Missing(OperationGap.NotComparable);
            return new OperationLine($"{key}{KeySeparator}{user}", figures);
        });
    }

    private static Dictionary<OperationColumnId, OperationFigure> TimesOf(
        List<WorkOrder> group, Func<Guid, List<OperationSpan>> spansOf, ILookup<Guid, decimal> targets,
        Func<IEnumerable<WorkOrder>, OperationGap?> judge)
    {
        var timed = group.Select(row => (Work: row, Time: OperationTime.Of(spansOf(row.Id))))
            .Where(row => row.Time is not null).Select(row => (row.Work, Time: row.Time!)).ToList();
        var planned = group.FindAll(row => row.EstimateMinutes is not null);
        var both = timed.FindAll(row => row.Work.EstimateMinutes is not null);
        var promised = group.FindAll(row => targets[row.Id].Any());

        OperationFigure Actual(
            List<(WorkOrder Work, OperationTime Time)> rows, Func<(WorkOrder Work, OperationTime Time), int> value,
            OperationGap gap) => judge(rows.Select(row => row.Work)) is { } reason
                ? OperationFigure.Missing(reason)
                : OperationFigure.Number(OperationTime.Median([.. rows.Select(row => (decimal)value(row))]), gap);

        return new Dictionary<OperationColumnId, OperationFigure>
        {
            [OperationColumnId.Completed] = OperationFigure.Count(group.Select(row => row.Id)),
            [OperationColumnId.Samples] = OperationFigure.Count(timed.Select(row => row.Work.Id)),
            [OperationColumnId.NetMinutes] = Actual(timed, row => row.Time.Labour, OperationGap.NoTime),
            [OperationColumnId.ElapsedMinutes] = Actual(timed, row => row.Time.Elapsed, OperationGap.NoTime),
            [OperationColumnId.WaitingMinutes] = Actual(timed, row => row.Time.Waiting, OperationGap.NoTime),
            [OperationColumnId.EstimateSamples] = OperationFigure.Count(planned.Select(row => row.Id)),
            [OperationColumnId.EstimateMinutes] = OperationFigure.Number(
                OperationTime.Median([.. planned.Select(row => (decimal)row.EstimateMinutes!.Value)]), OperationGap.NoEstimate),
            [OperationColumnId.DeviationSamples] = OperationFigure.Count(both.Select(row => row.Work.Id)),
            [OperationColumnId.DeviationMinutes] = Actual(
                both, row => row.Time.Labour - row.Work.EstimateMinutes!.Value,
                timed.Count == 0 ? OperationGap.NoTime : OperationGap.NoEstimate),
            [OperationColumnId.TargetSamples] = OperationFigure.Count(promised.Select(row => row.Id)),
            [OperationColumnId.TargetMinutes] = OperationFigure.Number(
                OperationTime.Median([.. promised.Select(row => targets[row.Id].First())]), OperationGap.NoTarget),
        };
    }

    private static Dictionary<OperationColumnId, OperationFigure> FiguresOf(
        List<WorkOrder> group, ILookup<Guid, OperationSpan> spans, OperationGap? hidden)
    {
        var minutes = group.Sum(row => spans[row.Id].Sum(span => span.Minutes));
        var gap = hidden ?? OperationGap.NoTime;
        return new Dictionary<OperationColumnId, OperationFigure>
        {
            [OperationColumnId.Completed] = OperationFigure.Count(group.Select(row => row.Id)),
            [OperationColumnId.NetMinutes] = OperationFigure.Number(hidden is null && minutes > 0 ? minutes : null, gap),
            [OperationColumnId.WorksPerHour] = OperationFigure.Number(
                hidden is null ? OperationTime.Rate(group.Count, minutes) : null, gap),
            [OperationColumnId.WithoutTime] = OperationFigure.Count(
                group.Where(row => !spans[row.Id].Any()).Select(row => row.Id)),
        };
    }

    private async Task<Dictionary<Guid, string>> ReadPeopleAsync(
        ILookup<Guid, OperationSpan> spans, CancellationToken cancellationToken)
    {
        var users = spans.SelectMany(rows => rows).Select(span => span.UserId).Distinct().ToList();
        return await context.MemberProfiles.Where(row => users.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
    }

    private async Task<Labels> ReadLabelsAsync(List<WorkOrder> found, CancellationToken cancellationToken)
    {
        var templates = found.Select(row => row.TemplateId).Distinct().ToList();
        var versions = found.Select(row => row.ProcedureVersionId).Distinct().ToList();
        var assets = found.Select(row => row.AssetId).Distinct().ToList();
        var groups = await context.Assets.Where(row => assets.Contains(row.Id))
            .Select(row => new { row.Id, row.CategoryId }).ToListAsync(cancellationToken);
        var groupIds = groups.Select(row => row.CategoryId).Distinct().ToList();
        return new Labels(
            await context.WorkOrderTemplates.Where(row => templates.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken),
            await context.PublishedProcedures.Where(row => versions.Contains(row.Id))
                .Select(row => new { row.Id, row.Title, row.Number })
                .ToDictionaryAsync(row => row.Id, row => $"{row.Title} ({row.Number})", cancellationToken),
            groups.ToDictionary(row => row.Id, row => (Guid?)row.CategoryId),
            await context.AssetCategories.Where(row => groupIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken));
    }

    private static Dictionary<OperationColumnId, OperationFigure> Joined(
        Dictionary<OperationColumnId, OperationFigure> first, Dictionary<OperationColumnId, OperationFigure> second) =>
        first.Concat(second).ToDictionary();

    private static string Key(params Guid?[] ids) => string.Join(KeySeparator, ids);

    private static decimal Round(double minutes) => Math.Round((decimal)minutes, MidpointRounding.AwayFromZero);

    /// <summary>What makes two works alike enough to compare their times.</summary>
    private sealed record Likeness(Guid WorkTypeId, Guid? TemplateId, Guid? ProcedureVersionId, Guid? AssetGroupId);

    private sealed record Labels(
        Dictionary<Guid, string> Templates, Dictionary<Guid, string> Versions, Dictionary<Guid, Guid?> GroupOfAsset,
        Dictionary<Guid, string> AssetGroups)
    {
        public string? TemplateOf(Likeness like) => NameOf(Templates, like.TemplateId);

        public string? VersionOf(Likeness like) => NameOf(Versions, like.ProcedureVersionId);

        public string? GroupOf(Likeness like) => NameOf(AssetGroups, like.AssetGroupId);

        private static string? NameOf(Dictionary<Guid, string> names, Guid? id) =>
            id is { } known ? names.GetValueOrDefault(known) : null;
    }
}
