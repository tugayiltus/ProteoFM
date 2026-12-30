using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <param name="SharedWith">Whoever has this right finds it too. Null for a private one.</param>
public sealed record NewDashboard(string Name, Permission? SharedWith, IReadOnlyList<DashboardCard> Cards);

/// <param name="Version">The version that the person saw.</param>
public sealed record DashboardChange(
    [property: JsonRequired] int Version, string Name, Permission? SharedWith, IReadOnlyList<DashboardCard> Cards);

/// <param name="IsOwn">Only the owner can change it.</param>
public sealed record DashboardSummary(Guid Id, string Name, Permission? SharedWith, bool IsOwn, int CardCount, int Version);

/// <param name="ReportName">In the language of the reader.</param>
/// <param name="Obstacle">Why this reader gets no answer, or null.</param>
public sealed record DashboardCardItem(DashboardCard Card, string ReportName, ReportObstacle? Obstacle);

/// <param name="Version">Has to come back with the next change.</param>
public sealed record DashboardItem(
    Guid Id, string Name, Permission? SharedWith, bool IsOwn, IReadOnlyList<DashboardCardItem> Cards, int Version);

/// <param name="Filter">What was asked in the end. The detail opens the report with the same filter.</param>
/// <param name="Before">The totals of the same number of days before, or null when the card does not compare.</param>
public sealed record DashboardCardResult(
    Guid CardId, ReportFilter Filter, ReportResult Result, IReadOnlyList<ReportFigure>? Before);

/// <summary>
/// Keeps dashboards and answers their cards. A shared dashboard gives its cards away and never its answers: each reader asks
/// with the own rights, and nothing is kept between two questions (ADR-0073).
/// </summary>
public sealed class ReportBoardService(
    ProteoDbContext context, OrganizationAccess access, ReportService reports, IdempotencyGuard idempotency, TimeProvider clock)
{
    private const int MostBoards = 20;
    private const int MostCards = 24;

    /// <summary>A day.</summary>
    private const int LongestRefresh = 1440;

    public Task<Page<DashboardSummary>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            RequireReports(grants);
            var rows = VisibleTo(active, grants).AsNoTracking();
            // The own ones stand first.
            var found = await rows.OrderByDescending(row => row.UserId == active.UserId).ThenBy(row => row.Name)
                .ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<DashboardSummary>(
                [
                    .. found.Select(row => new DashboardSummary(
                        row.Id, row.Name, row.SharedWith, row.UserId == active.UserId, row.Cards.Count, row.Version)),
                ],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<DashboardItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            RequireReports(grants);
            return await DescribeAsync(active, grants, await FindVisibleAsync(active, grants, id, token), token);
        }, cancellationToken);
    }

    /// <param name="asked">What the reader chose for the whole dashboard. It replaces the same part of the card.</param>
    public Task<DashboardCardResult> ReadCardAsync(
        ActiveSession active, Guid id, Guid cardId, ReportFilter asked, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            RequireReports(grants);
            var board = await FindVisibleAsync(active, grants, id, token);
            var card = board.Cards.Find(card => card.Id == cardId) ?? throw NotFound();
            var isOtherTime = asked.From is not null || asked.To is not null;
            var filter = new ReportFilter(
                isOtherTime ? asked.From : card.Filter.From, isOtherTime ? asked.To : card.Filter.To,
                asked.FacilityId ?? card.Filter.FacilityId, asked.TeamId ?? card.Filter.TeamId,
                asked.AssetId ?? card.Filter.AssetId);
            var answer = card.Days is { } days
                ? await reports.AskAsync(active, grants, card.ReportId, filter, null, token, days)
                : await reports.AskAsync(active, grants, card.ReportId, filter, null, token);
            var result = ReportService.Show(answer, card.Dimension, page);
            // Without days in the answer the report takes none, so there is nothing before it.
            var used = filter with { From = result.From, To = result.To };
            return new DashboardCardResult(
                card.Id, used, result,
                card.ComparesBefore && used is { From: { } first, To: { } last }
                    ? (await reports.AskAsync(active, grants, card.ReportId, Before(used, first, last), null, token)).Totals
                    : null);
        }, cancellationToken);
    }

    public Task<DashboardItem> CreateAsync(
        ActiveSession active, NewDashboard request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name, request.Cards);
        return WriteAsync(active, key, collection, async (grants, token) =>
        {
            CheckShare(grants, request.SharedWith);
            if (await context.ReportBoards.CountAsync(row => row.UserId == active.UserId, token) >= MostBoards)
            {
                throw new RejectedException(RejectionKind.Conflict, "dashboard.limit_reached");
            }

            var row = new ReportBoard
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                UserId = active.UserId,
                Name = request.Name.Trim(),
                SharedWith = request.SharedWith,
                Cards = [.. request.Cards.Select(Clean)],
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            return row;
        }, cancellationToken);
    }

    public Task<DashboardItem> UpdateAsync(
        ActiveSession active, Guid id, DashboardChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name, change.Cards);
        return WriteAsync(active, key, collection, async (grants, token) =>
        {
            var row = await FindOwnAsync(active, id, change.Version, token);
            if (change.SharedWith != row.SharedWith)
            {
                CheckShare(grants, change.SharedWith);
            }

            row.Name = change.Name.Trim();
            row.SharedWith = change.SharedWith;
            row.Cards = [.. change.Cards.Select(Clean)];
            row.Version++;
            return row;
        }, cancellationToken);
    }

    public Task DeleteAsync(ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            RequireReports(grants);
            context.Remove(await FindOwnAsync(active, id, version, token));
            await context.SaveOrRejectAsync("version.conflict", token);
            return true;
        }, cancellationToken);
    }

    private static ReportFilter Before(ReportFilter filter, DateOnly first, DateOnly last) => filter with
    {
        From = first.AddDays(first.DayNumber - last.DayNumber - 1),
        To = first.AddDays(-1),
    };

    internal static void RequireReports(IReadOnlyCollection<AccessGrant> grants)
    {
        if (AccessRules.ScopeOf(grants, Permission.ViewReports) is null)
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    /// <summary>Nobody can offer a dashboard to a circle that they do not belong to.</summary>
    private static void CheckShare(IReadOnlyCollection<AccessGrant> grants, Permission? right)
    {
        if (right is { } wanted && (!Enum.IsDefined(wanted) || AccessRules.ScopeOf(grants, wanted) is null))
        {
            throw FieldChecks.NotSupported("sharedWith");
        }
    }

    private static DashboardCard Clean(DashboardCard card) =>
        card with { Title = string.IsNullOrWhiteSpace(card.Title) ? null : card.Title.Trim() };

    private static void Validate(string? name, IReadOnlyList<DashboardCard>? cards)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        if (cards is null)
        {
            errors["cards"] = ["required"];
        }
        else if (cards.Count > MostCards || cards.Any(card => card is null)
            || cards.Select(card => card.Id).Distinct().Count() < cards.Count)
        {
            errors["cards"] = ["not_supported"];
        }
        else
        {
            for (var index = 0; index < cards.Count; index++)
            {
                Check(errors, $"cards[{index}]", cards[index]);
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static void Check(Dictionary<string, string[]> errors, string field, DashboardCard card)
    {
        errors.CheckOptionalText($"{field}.title", card.Title, Lengths.Name);
        if (ReportCatalogue.Find(card.ReportId ?? string.Empty) is not { Read: not null } report)
        {
            errors[$"{field}.reportId"] = ["not_supported"];
            return;
        }

        if (card.Filter is null)
        {
            errors[$"{field}.filter"] = ["required"];
            return;
        }

        var isTime = card.Dimension is ReportDimension.Day or ReportDimension.Month;
        var isShapeRight = card.Shape switch
        {
            CardShape.Number => card.Dimension is null,
            CardShape.Table => true,
            // Only the parts of a sum make a whole.
            CardShape.Ring => card.Dimension is not null && report.Fold is ReportFold.Sum,
            CardShape.Column => card.Dimension is not null,
            CardShape.Line => isTime,
            _ => false,
        };
        Refuse("id", card.Id == Guid.Empty);
        Refuse("shape", !isShapeRight);
        Refuse("dimension", card.Dimension is { } dimension && !report.Dimensions.Contains(dimension));
        Refuse("measure", !Enum.IsDefined(card.Measure));
        Refuse("size", !Enum.IsDefined(card.Size));
        Refuse("color", !Enum.IsDefined(card.Color));
        Refuse("refreshMinutes", card.RefreshMinutes is < 1 or > LongestRefresh);
        var hasFixedDays = card.Filter.From is not null || card.Filter.To is not null;
        Refuse(
            "days",
            card.Days is { } days
                && (hasFixedDays || report.Time is ReportTime.Now || days < 1 || days > report.LongestRange));
        Refuse("comparesBefore", card.ComparesBefore && report.Time is ReportTime.Now);
        Refuse(
            "filter",
            (hasFixedDays && report.Time is ReportTime.Now) || (card.Filter.TeamId is not null && !report.HasTeam)
                || (card.Filter.AssetId is not null && !report.HasAsset)
                || (card.Filter is { From: { } from, To: { } to }
                    && (from > to || to.DayNumber - from.DayNumber >= report.LongestRange)));

        void Refuse(string name, bool isRefused)
        {
            if (isRefused)
            {
                errors[$"{field}.{name}"] = ["not_supported"];
            }
        }
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private IQueryable<ReportBoard> VisibleTo(ActiveSession active, IReadOnlyCollection<AccessGrant> grants)
    {
        List<Permission> held =
            [.. Enum.GetValues<Permission>().Where(right => AccessRules.ScopeOf(grants, right) is not null)];
        return context.ReportBoards.Where(row => row.UserId == active.UserId
            || (row.SharedWith != null && held.Contains(row.SharedWith.Value)));
    }

    private async Task<ReportBoard> FindVisibleAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid id, CancellationToken cancellationToken) =>
        await VisibleTo(active, grants).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw NotFound();

    private async Task<ReportBoard> FindOwnAsync(
        ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await context.ReportBoards
            .SingleOrDefaultAsync(row => row.Id == id && row.UserId == active.UserId, cancellationToken) ?? throw NotFound();
        return row.Version == version ? row : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }

    private Task<DashboardItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection,
        Func<IReadOnlyCollection<AccessGrant>, CancellationToken, Task<ReportBoard>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            RequireReports(grants);
            await idempotency.EnterAsync(key, token);
            var row = await change(grants, token);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync("dashboard.name_taken", token);
            return await DescribeAsync(active, grants, row, token);
        }, cancellationToken);

    /// <summary>An id in the filter of a card stays an id. Its name is only in the answer, for whoever may see it.</summary>
    private async Task<DashboardItem> DescribeAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, ReportBoard row, CancellationToken cancellationToken)
    {
        var sites = await context.Facilities.Select(site => site.Id).ToListAsync(cancellationToken);
        var texts = ReportTexts.Languages[active.LanguageFor(null)];
        return new DashboardItem(
            row.Id, row.Name, row.SharedWith, row.UserId == active.UserId,
            [
                .. row.Cards.Select(card => new DashboardCardItem(
                    card, texts.Reports[card.ReportId].Name,
                    ReportService.ObstacleOf(
                        ReportCatalogue.Find(card.ReportId)!, grants,
                        card.Filter.FacilityId is { } site ? sites.FindAll(id => id == site) : sites))),
            ],
            row.Version);
    }
}
