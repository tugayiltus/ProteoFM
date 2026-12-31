using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Reliability;

namespace ProteoFM.Modules.Reports;

/// <summary>The views about assets and about what they use (ADR-0078).</summary>
public sealed class OperationAssetViews(AssetReader assets, ReliabilityService reliability)
{
    /// <summary>
    /// What each asset did, one stretch after the other without a hole. Time of which nobody knows anything is a stretch of its
    /// own and never counts as running.
    /// </summary>
    internal async Task<OperationSheet> ConditionsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var found = await ReadInUseAsync(question, cancellationToken);
        var figures = await reliability.ReadFiguresAsync(found, question.Period, question.UserId, cancellationToken);
        var stretches = found.Zip(figures)
            .SelectMany(pair => StretchesOf(pair.First, question.Sites[pair.First.FacilityId], pair.Second.Stretches, question.Now))
            .Take(ReportLimits.MostRows + 1).ToList().Whole();
        return new OperationSheet(
            stretches.ConvertAll(stretch => new OperationLine(
                $"{stretch.Asset.Id}|{stretch.From.UtcTicks}",
                new Dictionary<OperationColumnId, OperationFigure>(LengthsOf([stretch]))
                {
                    [OperationColumnId.Asset] = OperationFigure.Of(stretch.Asset.Name),
                    [OperationColumnId.Site] = OperationFigure.Of(question.Sites[stretch.Asset.FacilityId].Name),
                    [OperationColumnId.Condition] = OperationFigure.Of(stretch.Condition),
                    [OperationColumnId.FromAt] = OperationFigure.Of(stretch.From),
                    [OperationColumnId.UntilAt] = OperationFigure.Of(stretch.Until),
                })
            {
                TimeZone = question.Sites[stretch.Asset.FacilityId].Zone.Id,
            }),
            new OperationLine(string.Empty, LengthsOf(stretches)));
    }

    /// <summary>The assets in use at the sites of the question, without samples.</summary>
    private async Task<List<Asset>> ReadInUseAsync(OperationQuestion question, CancellationToken cancellationToken) =>
        (await assets.Within(new AccessScope(question.SiteIds)).Where(row => row.IsActive && row.SampleSetId == null)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Take(ReportLimits.MostRows + 1)
            .ToListAsync(cancellationToken)).Whole();

    private static IEnumerable<Stretch> StretchesOf(
        Asset asset, OperationSite site, IReadOnlyList<ConditionStretch> known, DateTimeOffset now)
    {
        var (at, end) = (site.Start, OperationWorkViews.Earlier(site.End, now));
        foreach (var stretch in known)
        {
            var from = stretch.From > at ? stretch.From : at;
            var until = OperationWorkViews.Earlier(stretch.To, end);
            if (from >= until)
            {
                continue;
            }

            if (at < from)
            {
                yield return new Stretch(asset, at, from, OperationTerm.AssetUnknown);
            }

            yield return new Stretch(asset, from, until, stretch.Condition switch
            {
                AssetCondition.Running => OperationTerm.AssetRunning,
                AssetCondition.PlannedStop => OperationTerm.AssetPlannedStop,
                AssetCondition.UnplannedStop => OperationTerm.AssetUnplannedStop,
                _ => OperationTerm.AssetUnknown,
            });
            at = until;
        }

        if (at < end)
        {
            yield return new Stretch(asset, at, end, OperationTerm.AssetUnknown);
        }
    }

    private static Dictionary<OperationColumnId, OperationFigure> LengthsOf(List<Stretch> stretches)
    {
        OperationFigure Sum(OperationTerm condition) => OperationFigure.Number(decimal.Round((decimal)stretches
            .Where(stretch => stretch.Condition == condition).Sum(stretch => (stretch.Until - stretch.From).TotalMinutes)));
        return new Dictionary<OperationColumnId, OperationFigure>
        {
            [OperationColumnId.RunningMinutes] = Sum(OperationTerm.AssetRunning),
            [OperationColumnId.PlannedStopMinutes] = Sum(OperationTerm.AssetPlannedStop),
            [OperationColumnId.UnplannedStopMinutes] = Sum(OperationTerm.AssetUnplannedStop),
            [OperationColumnId.UnknownMinutes] = Sum(OperationTerm.AssetUnknown),
        };
    }

    private sealed record Stretch(Asset Asset, DateTimeOffset From, DateTimeOffset Until, OperationTerm Condition);
}
