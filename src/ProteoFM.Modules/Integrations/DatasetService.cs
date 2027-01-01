using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// The reports of the screens as tables for an analysis tool. The figures come from the same place as those of the screens, so
/// both show the same total. A key never gets more than its scopes at its sites (ADR-0076).
/// </summary>
public sealed class DatasetService(
    ProteoDbContext context, IntegrationAccess access, ReportService reports, TimeProvider clock)
{
    public const int Version = 1;

    /// <summary>The stock by part. It alone has a price for each row.</summary>
    internal const string StockDataset = "R34";

    private const int UsualDays = 30;
    private const int UsualPage = 500;
    private const int LargestPage = 1000;

    /// <summary>The oldest reading of a connection makes room for the next one.</summary>
    private const int MostSnapshots = 10;

    private const char CursorBreak = '.';

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web);

    private static readonly Permission[] Rights =
        [Permission.ViewReports, Permission.ViewWorkOrders, Permission.ViewAssets, Permission.ViewStock];

    private static readonly string[] Columns =
    [
        "key", "change", "id", "name", "facilityId", "facilityName", "on", "teamId", "teamName", "assetId", "assetName",
        "kind", "value", "numerator", "denominator", "unit", "isPartial",
    ];

    public Task<DatasetOverview> DescribeAsync(string? key, string? language, CancellationToken cancellationToken) =>
        access.ReadAsync(key, IntegrationScope.ReadDatasets, async (connector, token) =>
        {
            var reader = ReaderOf(connector);
            var texts = ReportTexts.Languages[reader.LanguageFor(language)];
            var grants = GrantsOf(connector);
            var sites = await context.Facilities.AsNoTracking().Where(row => connector.FacilityIds.Contains(row.Id))
                .OrderBy(row => row.Name).ThenBy(row => row.Id)
                .Select(row => new DatasetSite(row.Id, row.Name, row.TimeZone)).ToListAsync(token);
            var organization = await context.Tenants.Where(row => row.Id == connector.TenantId).Select(row => row.Name)
                .SingleAsync(token);
            return new DatasetOverview(Version, connector.TenantId, organization, clock.GetUtcNow(), sites,
            [
                .. ReportCatalogue.All
                    .Where(report => ReportService.ObstacleOf(report, grants, connector.FacilityIds) is null)
                    .Select(report => new DatasetItem(
                        report.Id, texts.Reports[report.Id].Name, texts.Reports[report.Id].Description, report.Unit,
                        report.Fold, report.Source, report.TimeField, HasDays(report) ? UsualDays : null,
                        HasDays(report) ? report.LongestRange : null, report.LooksAhead, ColumnsOf(connector, report.Id))),
            ]);
        }, cancellationToken);

    public Task<DatasetPage> ReadAsync(
        string? key, string datasetId, DatasetQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        Check(question);
        return access.ReadAsync(key, IntegrationScope.ReadDatasets, async (connector, token) =>
        {
            var report = ReportService.Find(datasetId);
            if (ReportService.ObstacleOf(report, GrantsOf(connector), connector.FacilityIds) is not null)
            {
                throw new RejectedException(RejectionKind.Forbidden, "integration.scope_missing");
            }

            if (question.Cursor is { } cursor)
            {
                var (id, offset) = Parse("cursor", cursor);
                var (kept, content) = await FindAsync(connector, report.Id, id, token);
                return PageOf(connector, kept, content, offset, question.PageSize);
            }

            var earlier = question.Since is { } since
                ? (await FindAsync(connector, report.Id, Parse("since", since).Id, token)).Content
                : null;
            var fresh = await AskAsync(connector, report, question, earlier, token);
            var snapshot = await KeepAsync(connector, report.Id, fresh, token);
            return PageOf(connector, snapshot, fresh, 0, question.PageSize);
        }, cancellationToken);
    }

    /// <summary>No person: it sees nothing that is hidden from everybody but the people on the work.</summary>
    private static ActiveSession ReaderOf(Connector connector) =>
        new(connector.Id, connector.TenantId, connector.Id, null, connector.ValidUntil, "en");

    private static List<AccessGrant> GrantsOf(Connector connector)
    {
        var rights = new HashSet<Permission>(Rights);
        if (connector.Has(IntegrationScope.ReadCosts))
        {
            rights.Add(Permission.ViewStockCosts);
        }

        return connector.FacilityIds.ConvertAll<AccessGrant>(site => new ProfileGrant(rights, site));
    }

    /// <summary>
    /// The right to see work alone shows a person only the own work and the open work of the own teams. A connection has
    /// neither, so it reads its datasets with the right that shows all work of a site. The right opens no further dataset.
    /// </summary>
    private static List<AccessGrant> WideGrantsOf(Connector connector) =>
    [
        .. GrantsOf(connector),
        .. connector.FacilityIds.Select(site => new ProfileGrant(new HashSet<Permission> { Permission.ManageWorkOrders }, site)),
    ];

    private static bool HasDays(ReportDefinition report) => report.Time is not ReportTime.Now;

    private static bool HasPrice(Connector connector, string datasetId) =>
        datasetId == StockDataset && connector.Has(IntegrationScope.ReadCosts);

    private static string[] ColumnsOf(Connector connector, string datasetId) =>
        HasPrice(connector, datasetId) ? [.. Columns, "price", "currency"] : Columns;

    private static void Check(DatasetQuestion question)
    {
        var errors = new Dictionary<string, string[]>();
        if (question.PageSize is < 1 or > LargestPage)
        {
            errors["pageSize"] = ["not_supported"];
        }

        // Both ask an earlier question again. A second one beside it would be left out in silence.
        var isRepeated = question.Cursor is not null || question.Since is not null;
        if (isRepeated && question is not { From: null, To: null, FacilityId: null, Language: null })
        {
            errors[question.Cursor is null ? "since" : "cursor"] = ["not_supported"];
        }

        if (question is { Cursor: not null, Since: not null })
        {
            errors["since"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static (Guid Id, int Offset) Parse(string field, string cursor)
    {
        var parts = cursor.Split(CursorBreak);
        var offset = 0;
        return Guid.TryParseExact(parts[0], "N", out var id)
            && (parts.Length == 1 || (parts.Length == 2
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out offset)))
            ? (id, offset)
            : throw FieldChecks.NotSupported(field);
    }

    /// <summary>Another connection's reading is as unknown as one that is over.</summary>
    private async Task<(DatasetSnapshot Snapshot, DatasetContent Content)> FindAsync(
        Connector connector, string datasetId, Guid id, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var snapshot = await context.DatasetSnapshots.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id && row.ConnectorId == connector.Id && row.DatasetId == datasetId && row.ExpiresAt > now,
            cancellationToken) ?? throw new RejectedException(RejectionKind.Conflict, "integration.cursor_ended");
        return (snapshot, JsonSerializer.Deserialize<DatasetContent>(snapshot.Content, Format)!);
    }

    private async Task<DatasetContent> AskAsync(
        Connector connector, ReportDefinition report, DatasetQuestion question, DatasetContent? earlier,
        CancellationToken cancellationToken)
    {
        var filter = earlier?.Filter ?? new ReportFilter(question.From, question.To, question.FacilityId);
        var language = earlier is null ? question.Language : earlier.Language;
        var answer = await reports.AskAsync(
            ReaderOf(connector), WideGrantsOf(connector), report.Id, filter, language, cancellationToken, UsualDays);
        var prices = HasPrice(connector, report.Id) ? await PricesAsync(answer, cancellationToken) : [];
        var uses = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = answer.Facts.ConvertAll(fact =>
        {
            var row = answer.RowOf(fact);
            var name = string.Create(
                CultureInfo.InvariantCulture, $"{row.Id:N}:{row.FacilityId:N}:{row.On:yyyyMMdd}:{fact.Kind?.Key}:{fact.Unit}");
            uses[name] = uses.GetValueOrDefault(name) + 1;
            var (price, currency) = prices.GetValueOrDefault(row.Id);
            return new DatasetRow(
                uses[name] == 1 ? name : $"{name}:{uses[name]}", null, row.Id, row.Name, row.FacilityId, row.FacilityName,
                row.On, row.TeamId, row.TeamName, row.AssetId, row.AssetName, row.Kind, row.Value, row.Numerator,
                row.Denominator, row.Unit, row.IsPartial, price, currency);
        });
        return new DatasetContent(
            filter, language, HasDays(report) ? answer.Question.From : null, HasDays(report) ? answer.Question.To : null,
            answer.Totals, answer.IsPartial, rows, earlier is null ? null : Compare(earlier.Rows, rows));
    }

    private Task<Dictionary<Guid, (decimal? Price, string? Currency)>> PricesAsync(
        ReportAnswer answer, CancellationToken cancellationToken)
    {
        var parts = answer.Facts.Select(fact => fact.Id).Distinct().ToList();
        return context.Parts.Where(row => parts.Contains(row.Id) && row.UnitCost != null)
            .Select(row => new { row.Id, row.UnitCost, row.Currency })
            .ToDictionaryAsync(row => row.Id, row => (row.UnitCost, (string?)row.Currency), cancellationToken);
    }

    private static List<DatasetRow> Compare(List<DatasetRow> before, List<DatasetRow> now)
    {
        var known = before.ToDictionary(row => row.Key, StringComparer.Ordinal);
        var changes = new List<DatasetRow>();
        foreach (var row in now)
        {
            if (!known.Remove(row.Key, out var old))
            {
                changes.Add(row with { Change = DatasetChange.Added });
            }
            else if (old != row)
            {
                changes.Add(row with { Change = DatasetChange.Changed });
            }
        }

        changes.AddRange(before.Where(row => known.ContainsKey(row.Key))
            .Select(row => row with { Change = DatasetChange.Removed }));
        return changes;
    }

    private async Task<DatasetSnapshot> KeepAsync(
        Connector connector, string datasetId, DatasetContent content, CancellationToken cancellationToken)
    {
        var old = await context.DatasetSnapshots.Where(row => row.ConnectorId == connector.Id && row.DatasetId == datasetId)
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Skip(MostSnapshots - 1)
            .Select(row => row.Id).ToListAsync(cancellationToken);
        if (old.Count > 0)
        {
            await context.DatasetSnapshots.Where(row => old.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
        }

        var now = clock.GetUtcNow();
        var snapshot = new DatasetSnapshot
        {
            Id = Guid.CreateVersion7(),
            TenantId = connector.TenantId,
            ConnectorId = connector.Id,
            DatasetId = datasetId,
            Content = JsonSerializer.Serialize(content, Format),
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        };
        context.Add(snapshot);
        await context.SaveChangesAsync(cancellationToken);
        return snapshot;
    }

    private static DatasetPage PageOf(
        Connector connector, DatasetSnapshot snapshot, DatasetContent content, int offset, int? pageSize)
    {
        var rows = content.Changes ?? content.Rows;
        var size = pageSize ?? UsualPage;
        var end = (long)offset + size;
        var name = snapshot.Id.ToString("N");
        return new DatasetPage(
            snapshot.DatasetId, Version, content.From, content.To, snapshot.CreatedAt,
            ColumnsOf(connector, snapshot.DatasetId), content.Totals, [.. rows.Skip(offset).Take(size)], rows.Count,
            content.IsPartial,
            end < rows.Count ? string.Create(CultureInfo.InvariantCulture, $"{name}{CursorBreak}{end}") : null, name,
            snapshot.ExpiresAt);
    }
}
