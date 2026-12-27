using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// Writes the stock and the ledger into a file. It reads the same queries as the lists, so a file never says more than the
/// person sees there: a cost needs its right, and hidden work leaves no trace.
/// </summary>
public sealed class StockExportService(
    ProteoDbContext context, StockReader stock, StockQueries queries, TimeProvider clock)
{
    private const string DayFormat = "yyyy-MM-dd";

    private sealed record Place(string Name, string TimeZone);

    public Task<ExportedFile> ExportStockAsync(
        ActiveSession active, StockFilter filter, ExportFormat format, string? language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        var texts = ExportTexts.Languages[active.LanguageFor(language)];
        return stock.ReadAsync(active, async (view, token) =>
        {
            var rows = queries.Balances(view, filter);
            await RequireSizeAsync(rows, token);
            var places = await PlacesAsync(view.Stock, token);
            var cells = (await queries.ReadAsync(rows, view, 0, ReportExportService.LargestExport, token))
                .ConvertAll(row => (IReadOnlyList<object?>)
                [
                    row.Sku, row.PartName, texts.Stock.Units[row.Unit], places[row.FacilityId].Name, row.WarehouseName,
                    row.BinCode, row.OnHand, row.Reserved, row.OnHand - row.Reserved, row.UnitCost, row.Currency,
                ]);
            return Write(
                format, "stock", new XlsxSheet(texts.Stock.Sheet, texts.Stock.Columns, cells), texts,
                [
                    .. await DescribeAsync(
                        view, filter.PartId, filter.FacilityId, filter.WarehouseId, filter.BinId, places, texts, token),
                ]);
        }, cancellationToken);
    }

    public Task<ExportedFile> ExportMovementsAsync(
        ActiveSession active, MovementFilter filter, ExportFormat format, string? language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        var texts = ExportTexts.Languages[active.LanguageFor(language)];
        return stock.ReadAsync(active, async (view, token) =>
        {
            var rows = queries.Movements(view, filter);
            await RequireSizeAsync(rows, token);
            var places = await PlacesAsync(view.Stock, token);
            var cells = (await queries.ReadAsync(rows, view, 0, ReportExportService.LargestExport, token))
                .ConvertAll(row =>
                {
                    var place = places[row.FacilityId];
                    var zone = TimeZoneInfo.FindSystemTimeZoneById(place.TimeZone);
                    return (IReadOnlyList<object?>)
                    [
                        TimeZoneInfo.ConvertTime(row.MovedAt, zone).DateTime, place.TimeZone, texts.Stock.Kinds[row.Kind],
                        row.Sku, row.PartName, texts.Stock.Units[row.Unit], place.Name, row.WarehouseName, row.BinCode,
                        row.Quantity, row.OnHandAfter, row.WorkOrderNumber, row.Reason, row.UnitCost, row.Currency,
                        row.MovedBy,
                    ];
                });
            var known = await stock.KnownWork(view).Where(work => work.Id == filter.WorkOrderId)
                .Select(work => new { work.Year, work.Sequence }).SingleOrDefaultAsync(token);
            var number = known is null
                ? null : string.Create(CultureInfo.InvariantCulture, $"{known.Year}-{known.Sequence:D5}");
            return Write(
                format, "stock-movements", new XlsxSheet(texts.Stock.LedgerSheet, texts.Stock.LedgerColumns, cells), texts,
                [
                    .. await DescribeAsync(
                        view, filter.PartId, filter.FacilityId, filter.WarehouseId, filter.BinId, places, texts, token),
                    [texts.Stock.Filters[StockFilterLine.WorkOrder], Named(filter.WorkOrderId, number, texts)],
                    [texts.Stock.Filters[StockFilterLine.Kind],
                        filter.Kind is { } kind ? texts.Stock.Kinds[kind] : texts.All],
                    [texts.Filters[ExportFilter.From], Moment(filter.From, texts)],
                    [texts.Filters[ExportFilter.To], Moment(filter.Until, texts)],
                ]);
        }, cancellationToken);
    }

    private static async Task RequireSizeAsync<T>(IQueryable<T> rows, CancellationToken cancellationToken)
    {
        if (await rows.Take(ReportExportService.LargestExport + 1).CountAsync(cancellationToken)
            > ReportExportService.LargestExport)
        {
            throw new RejectedException(RejectionKind.Mismatch, "report.export_too_large");
        }
    }

    private Task<Dictionary<Guid, Place>> PlacesAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var facilities = scope.FacilityIds;
        return context.Facilities.Where(row => facilities == null || facilities.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => new Place(row.Name, row.TimeZone), cancellationToken);
    }

    private ExportedFile Write(
        ExportFormat format, string name, XlsxSheet sheet, ExportTexts texts, List<IReadOnlyList<object?>> filters)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var file = $"{name}-{now.ToString(DayFormat, CultureInfo.InvariantCulture)}";
        return format is ExportFormat.Csv
            ? new ExportedFile(CsvFile.Write(sheet.Headers, sheet.Rows), ReportExportService.CsvType, $"{file}.csv")
            : new ExportedFile(
                XlsxFile.Write(
                [
                    sheet,
                    new XlsxSheet(
                        texts.FilterSheet, [texts.Filter, texts.Value],
                        [
                            [texts.Filters[ExportFilter.CreatedAt], now],
                            [texts.Filters[ExportFilter.Records], sheet.Rows.Count],
                            .. filters,
                        ]),
                ]),
                ReportExportService.XlsxType, $"{file}.xlsx");
    }

    /// <summary>Every filter with its value. A name that the person may not see stays an id.</summary>
    private async Task<List<IReadOnlyList<object?>>> DescribeAsync(
        StockView view, Guid? partId, Guid? facilityId, Guid? warehouseId, Guid? binId,
        Dictionary<Guid, Place> places, ExportTexts texts, CancellationToken cancellationToken)
    {
        var stores = stock.Warehouses(view.Stock);
        var part = await context.Parts.Where(row => row.Id == partId).Select(row => row.Sku)
            .SingleOrDefaultAsync(cancellationToken);
        var store = await stores.Where(row => row.Id == warehouseId).Select(row => row.Name)
            .SingleOrDefaultAsync(cancellationToken);
        var bin = await context.Bins.Where(row => row.Id == binId && stores.Any(place => place.Id == row.WarehouseId))
            .Select(row => row.Code).SingleOrDefaultAsync(cancellationToken);
        var facility = facilityId is { } id ? places.GetValueOrDefault(id)?.Name : null;
        return
        [
            [texts.Stock.Filters[StockFilterLine.Part], Named(partId, part, texts)],
            [texts.Filters[ExportFilter.Facility], Named(facilityId, facility, texts)],
            [texts.Stock.Filters[StockFilterLine.Store], Named(warehouseId, store, texts)],
            [texts.Stock.Filters[StockFilterLine.Bin], Named(binId, bin, texts)],
        ];
    }

    private static string Named(Guid? id, string? name, ExportTexts texts) =>
        id is null ? texts.All : name ?? id.Value.ToString();

    private static string Moment(DateTimeOffset? time, ExportTexts texts) =>
        time?.ToUniversalTime().ToString("yyyy-MM-dd HH:mm'Z'", CultureInfo.InvariantCulture) ?? texts.All;
}
