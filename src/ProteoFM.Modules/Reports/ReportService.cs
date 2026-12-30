using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Reports;

/// <summary>The one set of filters of all reports, of their files, of a card and of a schedule.</summary>
public sealed record ReportFilter(
    DateOnly? From = null, DateOnly? To = null, Guid? FacilityId = null, Guid? TeamId = null, Guid? AssetId = null);

/// <summary>Why a report cannot be opened.</summary>
public enum ReportObstacle
{
    /// <summary>A right is missing at every site.</summary>
    NoRight,

    /// <summary>The records that it needs are not kept yet.</summary>
    NotKept,
}

/// <param name="Source">The records behind the rows.</param>
/// <param name="TimeField">The time that puts a row on a day.</param>
/// <param name="Subject">What a row opens, by its id.</param>
/// <param name="LongestRange">The most days of one question. It means nothing for a report that takes no days.</param>
/// <param name="Obstacle">Null when this person can open the report.</param>
public sealed record ReportItem(
    string Id, ReportGroup Group, string Name, string Description, ReportFold Fold, ReportUnit Unit, string Source,
    string? TimeField, ReportTime Time, ReportSubject Subject, bool HasTeam, bool HasAsset,
    IReadOnlyList<ReportDimension> Dimensions, bool LooksAhead, int LongestRange, ReportObstacle? Obstacle);

/// <param name="Id">The record that the row opens.</param>
/// <param name="On">The day at the site.</param>
/// <param name="Value">Null when there is nothing to judge.</param>
/// <param name="Unit">The currency or the unit, or null when the unit of the report says it all.</param>
/// <param name="IsPartial">Labour is left out, because this person may not see it.</param>
public sealed record ReportRow(
    Guid Id, string Name, Guid FacilityId, string FacilityName, DateOnly? On, Guid? TeamId, string? TeamName, Guid? AssetId,
    string? AssetName, string? Kind, decimal? Value, decimal? Numerator, decimal Denominator, string? Unit, bool IsPartial);

/// <param name="Key">Stays the same in every language.</param>
/// <param name="On">The day, or the first day of the month.</param>
public sealed record ReportSlice(string Key, string Name, DateOnly? On, IReadOnlyList<ReportFigure> Figures);

/// <param name="From">The first day that counts, also when the question named none. Null for a report without days.</param>
/// <param name="Totals">One for each unit. Empty when there is no amount at all.</param>
/// <param name="Slices">By the dimension of the question, at most <see cref="ReportService.MostSlices"/>.</param>
/// <param name="IsPartial">Labour is left out of at least one row.</param>
/// <param name="Rows">The rows behind the totals, one page of them.</param>
public sealed record ReportResult(
    string Id, DateOnly? From, DateOnly? To, DateTimeOffset ReadAt, IReadOnlyList<ReportFigure> Totals,
    IReadOnlyList<ReportSlice> Slices, int SliceCount, bool IsPartial, Page<ReportRow> Rows);

/// <summary>
/// What was found for one question, before anybody shows it. The names are those of the rows, and that of the team in the
/// filter when it belongs to a site of the answer. An id in the filter never makes a name known that its reader may not see.
/// </summary>
internal sealed record ReportAnswer(
    ReportDefinition Report, ReportQuestion Question, ReportFilter Filter, List<ReportFact> Facts,
    Dictionary<Guid, string> Sites, Dictionary<Guid, string> Teams, Dictionary<Guid, string> Assets, ReportTexts Texts,
    ExportTexts Words)
{
    public bool IsPartial => Facts.Exists(fact => fact.IsPartial);

    public IReadOnlyList<ReportFigure> Totals => ReportFigures.Total(Facts, Report.Fold, Report.Unit);

    public ReportRow RowOf(ReportFact fact) => new(
        fact.Id, fact.Name, fact.FacilityId, Sites[fact.FacilityId], fact.On, fact.TeamId, TeamOf(fact), fact.AssetId,
        AssetOf(fact), fact.Kind is { } kind ? Texts.NameOf(kind, Words) : null,
        ReportFigures.ValueOf(fact, Report.Fold), fact.Numerator, fact.Denominator, fact.Unit, fact.IsPartial);

    public string? TeamOf(ReportFact fact) => fact.TeamId is { } id ? Teams.GetValueOrDefault(id) : null;

    public string? AssetOf(ReportFact fact) => fact.AssetId is { } id ? Assets.GetValueOrDefault(id) : null;
}

/// <summary>
/// Answers every report. It decides which sites count, asks the source of the report, and applies the filters once more to
/// what came back, so the total, the slices, the rows and the files are always about the same facts (ADR-0073).
/// </summary>
public sealed class ReportService(
    ProteoDbContext context, OrganizationAccess access, ReportSources sources, TimeProvider clock)
{
    public const int MostSlices = 100;

    /// <summary>How many days a question without days is about.</summary>
    private const int UsualRange = 30;

    public Task<IReadOnlyList<ReportItem>> ListAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            if (AccessRules.ScopeOf(grants, Permission.ViewReports) is null)
            {
                throw Forbidden();
            }

            var sites = await context.Facilities.Select(row => row.Id).ToListAsync(token);
            var texts = ReportTexts.Languages[active.LanguageFor(null)];
            return (IReadOnlyList<ReportItem>)
            [
                .. ReportCatalogue.All.Select(report => new ReportItem(
                    report.Id, report.Group, texts.Reports[report.Id].Name, texts.Reports[report.Id].Description, report.Fold,
                    report.Unit, report.Source, report.TimeField, report.Time, report.Subject, report.HasTeam,
                    report.HasAsset, report.Dimensions, report.LooksAhead, report.LongestRange,
                    ObstacleOf(report, grants, sites))),
            ];
        }, cancellationToken);
    }

    public Task<ReportResult> ReadAsync(
        ActiveSession active, string reportId, ReportFilter filter, ReportDimension? dimension, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) => Show(await AskAsync(active, grants, reportId, filter, null, token), dimension, page),
            cancellationToken);
    }

    /// <summary>The part of an answer that a screen shows.</summary>
    internal static ReportResult Show(ReportAnswer answer, ReportDimension? dimension, PageRequest page)
    {
        if (dimension is { } by && !answer.Report.Dimensions.Contains(by))
        {
            throw FieldChecks.NotSupported("dimension");
        }

        var slices = dimension is { } split ? SlicesOf(answer, split) : [];
        var hasDays = answer.Report.Time is not ReportTime.Now;
        return new ReportResult(
            answer.Report.Id, hasDays ? answer.Question.From : null, hasDays ? answer.Question.To : null,
            answer.Question.Now, answer.Totals, [.. slices.Take(MostSlices)], slices.Count, answer.IsPartial,
            new Page<ReportRow>(
                [.. answer.Facts.Skip(page.Offset).Take(page.Size).Select(answer.RowOf)], answer.Facts.Count));
    }

    /// <summary>Runs inside the work of somebody else, with the grants that were read there.</summary>
    /// <param name="days">How many days the question is about when its filter names none.</param>
    internal async Task<ReportAnswer> AskAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, string reportId, ReportFilter filter, string? language,
        CancellationToken cancellationToken, int days = UsualRange)
    {
        var report = Find(reportId);
        CheckFilter(report, filter);
        var facilities = await context.Facilities.Select(row => new { row.Id, row.Name, row.TimeZone })
            .ToListAsync(cancellationToken);
        var open = facilities.FindAll(site => report.IsOpenAt(grants, site.Id));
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

        var now = clock.GetUtcNow();
        var zones = open.ToDictionary(site => site.Id, site => TimeZoneInfo.FindSystemTimeZoneById(site.TimeZone));
        var question = new ReportQuestion(active, grants, zones, DateOnly.MinValue, DateOnly.MaxValue, now)
        {
            TeamId = filter.TeamId,
            AssetId = filter.AssetId,
        };
        question = report.Time is ReportTime.Now
            ? question
            : WithDays(
                report, question, filter, days,
                zones.Count > 0 ? question.DayOfLatestSite() : DateOnly.FromDateTime(now.UtcDateTime));

        var texts = ReportTexts.Languages[active.LanguageFor(language)];
        var words = ExportTexts.Languages[active.LanguageFor(language)];
        var facts = zones.Count == 0 ? [] : await report.Read!(sources, question, cancellationToken);
        // A source may read a little too much, because a day begins at another moment at each site.
        facts =
        [
            .. facts.Whole().Where(fact => zones.ContainsKey(fact.FacilityId)
                    && (filter.TeamId is null || fact.TeamId == filter.TeamId)
                    && (filter.AssetId is null || fact.AssetId == filter.AssetId)
                    && (fact.On is not { } on || question.Holds(on)))
                .Select(fact => fact.PartUnit is { } unit ? fact with { Unit = words.Stock.Units[unit] } : fact)
                .OrderBy(fact => fact.On).ThenBy(fact => fact.Name, StringComparer.Ordinal).ThenBy(fact => fact.Id)
                .ThenBy(fact => fact.Unit, StringComparer.Ordinal).ThenBy(fact => fact.Kind?.Key, StringComparer.Ordinal),
        ];
        var teams = facts.Select(fact => fact.TeamId).OfType<Guid>().Distinct().ToList();
        var assets = facts.Select(fact => fact.AssetId).OfType<Guid>().Distinct().ToList();
        var sites = open.ConvertAll(site => site.Id);
        return new ReportAnswer(
            report, question, filter, facts, open.ToDictionary(site => site.Id, site => site.Name),
            await context.Teams
                .Where(row => teams.Contains(row.Id) || (row.Id == filter.TeamId && sites.Contains(row.FacilityId)))
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken),
            await context.Assets.Where(row => assets.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken),
            texts, words);
    }

    internal static ReportDefinition Find(string reportId)
    {
        var report = ReportCatalogue.Find(reportId) ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return report.Read is null ? throw new RejectedException(RejectionKind.Conflict, "report.unavailable") : report;
    }

    /// <summary>Refuses what the report cannot answer, instead of leaving it out in silence.</summary>
    internal static void CheckFilter(ReportDefinition report, ReportFilter filter)
    {
        var errors = new Dictionary<string, string[]>();
        Refuse("from", filter.From is not null && report.Time is ReportTime.Now);
        Refuse("to", filter.To is not null && report.Time is ReportTime.Now);
        Refuse("teamId", filter.TeamId is not null && !report.HasTeam);
        Refuse("assetId", filter.AssetId is not null && !report.HasAsset);
        RejectedException.ThrowIfAny(errors);

        void Refuse(string field, bool isRefused)
        {
            if (isRefused)
            {
                errors[field] = ["not_supported"];
            }
        }
    }

    private static ReportQuestion WithDays(
        ReportDefinition report, ReportQuestion question, ReportFilter filter, int days, DateOnly today)
    {
        var asked = WorkOrders.WorkPeriod.Read(false, filter.From, filter.To);
        var rest = days - 1;
        var (from, to) = (asked?.From, asked?.To) switch
        {
            ({ } first, { } last) => (first, last),
            ({ } first, null) => (first, first.AddDays(rest)),
            (null, { } last) => (last.AddDays(-rest), last),
            _ => report.LooksAhead ? (today, today.AddDays(rest)) : (today.AddDays(-rest), today),
        };
        return to.DayNumber - from.DayNumber >= report.LongestRange
            ? throw new RejectedException(RejectionKind.Mismatch, "report.range")
            : question with { From = from, To = to };
    }

    internal static ReportObstacle? ObstacleOf(
        ReportDefinition report, IReadOnlyCollection<AccessGrant> grants, List<Guid> sites) =>
        report.Read is null ? ReportObstacle.NotKept
        : sites.Exists(site => report.IsOpenAt(grants, site)) ? null
        : ReportObstacle.NoRight;

    private static List<ReportSlice> SlicesOf(ReportAnswer answer, ReportDimension dimension)
    {
        var slices = answer.Facts.GroupBy(fact => KeyOf(fact, dimension)).Select(group =>
        {
            var first = group.First();
            var on = dimension switch
            {
                ReportDimension.Day => first.On,
                ReportDimension.Month => MonthOf(first.On!.Value),
                _ => null,
            };
            var name = dimension switch
            {
                ReportDimension.Site => answer.Sites[first.FacilityId],
                ReportDimension.Team => answer.TeamOf(first),
                ReportDimension.Asset => answer.AssetOf(first),
                ReportDimension.Kind => first.Kind is { } kind ? answer.Texts.NameOf(kind, answer.Words) : null,
                _ => group.Key,
            };
            return new ReportSlice(
                group.Key, name ?? string.Empty, on,
                ReportFigures.Total([.. group], answer.Report.Fold, answer.Report.Unit));
        });
        return dimension is ReportDimension.Day or ReportDimension.Month
            ? [.. slices.OrderBy(slice => slice.On)]
            : [.. slices.OrderByDescending(slice => slice.Figures.Sum(figure => figure.Rows))
                .ThenBy(slice => slice.Name, StringComparer.Ordinal)];
    }

    /// <summary>An empty key stands for rows without a team, an asset or a kind.</summary>
    private static string KeyOf(ReportFact fact, ReportDimension dimension) => dimension switch
    {
        ReportDimension.Site => fact.FacilityId.ToString(),
        ReportDimension.Team => fact.TeamId?.ToString() ?? string.Empty,
        ReportDimension.Asset => fact.AssetId?.ToString() ?? string.Empty,
        ReportDimension.Kind => fact.Kind is not { } kind ? string.Empty
            : kind.Name is null ? kind.Key
            : $"{kind.Key}:{kind.Name}",
        ReportDimension.Day => Day(fact.On!.Value),
        ReportDimension.Month => Day(MonthOf(fact.On!.Value)),
        _ => throw new ArgumentOutOfRangeException(nameof(dimension)),
    };

    private static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");
}
