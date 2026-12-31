namespace ProteoFM.Modules.Reports;

/// <param name="Unit">The currency or the unit of the part, or null when the unit of the report says it all.</param>
/// <param name="Value">Null when there is no data. That is never the same as zero.</param>
/// <param name="Numerator">What was counted, for a share or an average.</param>
/// <param name="Denominator">What it is held against.</param>
/// <param name="Rows">How many rows are behind it.</param>
/// <param name="HasGaps">Some of the rows have no value and are not in it.</param>
public sealed record ReportFigure(
    string? Unit, decimal? Value, decimal Numerator, decimal Denominator, int Rows, bool HasGaps);

/// <summary>Makes the values of a report from its facts.</summary>
internal static class ReportFigures
{
    private const int Places = 4;
    private const decimal Percent = 100;

    /// <summary>The value of one row. A share of one row says whether it counts.</summary>
    public static decimal? ValueOf(ReportFact fact, ReportFold fold) => Fold([fact], fold).Value;

    /// <summary>
    /// One figure for each unit, because amounts in different units or currencies cannot be added. A count without rows is
    /// zero; everything else without rows is no data.
    /// </summary>
    public static IReadOnlyList<ReportFigure> Total(
        IReadOnlyCollection<ReportFact> facts, ReportFold fold, ReportUnit unit)
    {
        if (facts.Count == 0)
        {
            return unit is ReportUnit.Quantity or ReportUnit.Money
                ? []
                : [new ReportFigure(null, fold is ReportFold.Sum ? 0 : null, 0, 0, 0, HasGaps: false)];
        }

        return
        [
            .. facts.GroupBy(fact => fact.Unit).OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => Fold([.. group], fold) with { Unit = group.Key }),
        ];
    }

    private static ReportFigure Fold(IReadOnlyCollection<ReportFact> facts, ReportFold fold)
    {
        var known = facts.Where(fact => fact.Numerator is not null).ToList();
        var numerator = known.Sum(fact => fact.Numerator!.Value);
        var denominator = known.Sum(fact => fact.Denominator);
        decimal? value = known.Count == 0 || (denominator == 0 && fold is (ReportFold.Share or ReportFold.Mean))
            ? null
            : fold switch
            {
                ReportFold.Sum => numerator,
                ReportFold.Share => numerator * Percent / denominator,
                ReportFold.Mean => numerator / denominator,
                ReportFold.Lowest => known.Min(fact => fact.Numerator),
                ReportFold.Highest => known.Max(fact => fact.Numerator),
                _ => throw new ArgumentOutOfRangeException(nameof(fold)),
            };
        return new ReportFigure(
            null, value is { } exact ? decimal.Round(exact, Places) : null, numerator, denominator, facts.Count,
            known.Count < facts.Count);
    }
}
