using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Importing;

/// <summary>
/// Reads the catalogue of one or more vendors. Each vendor of the file gets a new version of its catalogue, and the offers of
/// the versions before end. Offers that somebody typed in stay (ADR-0067).
/// </summary>
internal sealed class OfferImport(ProteoDbContext context, EventRecorder events, TimeProvider clock) : IImportRules
{
    private const string DateFormat = "yyyy-MM-dd";

    private sealed record Head(Guid VendorId, string Currency, DateOnly ValidFrom, DateOnly ValidUntil);

    private sealed record Line(int Position, Head Head, NewQuoteLine Content);

    public async Task<ImportPlan> CheckAsync(
        ActiveSession active, Facility site, IReadOnlyList<CheckedRow> rows, CancellationToken cancellationToken)
    {
        var open = rows.Where(row => row.Status == ImportRowStatus.New).ToList();
        var codes = ValuesOf(open, ImportFields.VendorExternalCode);
        var vendors = await context.VendorsIn(new AccessScope([site.Id])).AsNoTracking()
            .Where(row => row.IsActive && row.ExternalCode != null && codes.Contains(row.ExternalCode))
            .ToDictionaryAsync(row => row.ExternalCode!, StringComparer.Ordinal, cancellationToken);
        var numbers = ValuesOf(open, ImportFields.Sku);
        var parts = await context.Parts.AsNoTracking().Where(row => row.IsActive && numbers.Contains(row.Sku))
            .ToDictionaryAsync(row => row.Sku, StringComparer.Ordinal, cancellationToken);
        var lines = new List<Line>();
        var known = new HashSet<(Head, string)>();
        foreach (var row in open)
        {
            var vendor = Find(row, ImportFields.VendorExternalCode, vendors, "import.vendor_missing");
            var part = Find(row, ImportFields.Sku, parts, "import.part_missing");
            var line = Read(row, vendor, part);
            if (line is not null && !known.Add((line.Head, line.Content.Price.VendorCode!)))
            {
                row.Refuse(ImportFields.VendorCode, "import.duplicate");
            }

            if (line is not null)
            {
                lines.Add(line);
            }
        }

        return new ImportPlan(
            [
                ImportPlan.Source(site),
                .. vendors.Values.Select(row => ImportPlan.Source("vendor", row.Id, row.Version)),
                .. parts.Values.Select(row => ImportPlan.Source("part", row.Id, row.Version)),
            ],
            token => CreateAsync(active, lines, token));
    }

    private async Task<Dictionary<int, Guid>> CreateAsync(
        ActiveSession active, List<Line> lines, CancellationToken cancellationToken)
    {
        var created = new Dictionary<int, Guid>();
        var now = clock.GetUtcNow();
        foreach (var ofVendor in lines.GroupBy(line => line.Head.VendorId).OrderBy(group => group.Key))
        {
            var vendorId = ofVendor.Key;
            var last = await context.CatalogVersions.Where(row => row.VendorId == vendorId)
                .MaxAsync(row => (int?)row.Number, cancellationToken) ?? 0;
            var catalog = new CatalogVersion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                VendorId = vendorId,
                Number = last + 1,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            context.Add(catalog);
            foreach (var before in await context.SupplierOffers
                .FromSql($"""
                    SELECT * FROM org.supplier_offers
                    WHERE vendor_id = {vendorId} AND catalog_version_id IS NOT NULL AND withdrawn_at IS NULL
                    ORDER BY id FOR UPDATE
                    """).ToListAsync(cancellationToken))
            {
                before.WithdrawnAt = now;
                before.Version++;
            }

            foreach (var chunk in ofVendor.GroupBy(line => line.Head)
                .SelectMany(group => group.Chunk(SupplierOfferService.MostLines)))
            {
                var head = chunk[0].Head;
                var offer = new SupplierOffer
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    VendorId = vendorId,
                    CatalogVersionId = catalog.Id,
                    Currency = head.Currency,
                    ValidFrom = head.ValidFrom,
                    ValidUntil = head.ValidUntil,
                    CreatedBy = active.UserId,
                    CreatedAt = now,
                };
                context.Add(offer);
                foreach (var line in chunk)
                {
                    var row = SupplierOfferService.LineOf(offer, line.Content);
                    context.Add(row);
                    created.Add(line.Position, row.Id);
                }
            }

            events.Audit(
                "supplier_catalog.imported", CatalogVersion.Subject, catalog.Id, active.UserId,
                new { number = catalog.Number });
        }

        return created;
    }

    private static Line? Read(CheckedRow row, Vendor? vendor, Part? part)
    {
        var errors = new Dictionary<string, string[]>();
        var price = new PurchasePrice(
            ReadNumber(row, ImportFields.PackSize, isNeeded: true), ReadNumber(row, ImportFields.PackPrice, isNeeded: true),
            ReadNumber(row, ImportFields.DiscountPercent, isNeeded: false),
            ReadNumber(row, ImportFields.TaxPercent, isNeeded: true),
            ReadNumber(row, ImportFields.Carriage, isNeeded: false), ReadDays(row), row[ImportFields.VendorCode]);
        var from = ReadDate(row, ImportFields.ValidFrom);
        var until = ReadDate(row, ImportFields.ValidUntil);
        errors.CheckText(ImportFields.VendorCode, price.VendorCode, Lengths.Name);
        errors.CheckCurrency(ImportFields.Currency, row[ImportFields.Currency]);
        if (until < from)
        {
            errors[ImportFields.ValidUntil] = ["not_supported"];
        }

        // A number that nobody can read has its own reason already.
        if (part is not null && row.Status == ImportRowStatus.New)
        {
            errors.CheckPrice(string.Empty, price, part.Unit);
        }

        row.Refuse(errors);
        return row.Status == ImportRowStatus.New
            ? new Line(
                row.Position, new Head(vendor!.Id, row[ImportFields.Currency]!, from!.Value, until!.Value),
                new NewQuoteLine(part!.Id, price))
            : null;
    }

    private static string[] ValuesOf(IEnumerable<CheckedRow> rows, string field) =>
        [.. rows.Select(row => row[field]).OfType<string>().Distinct()];

    private static T? Find<T>(CheckedRow row, string field, Dictionary<string, T> known, string missing)
        where T : class
    {
        if (row[field] is not { } code)
        {
            row.Refuse(field, "required");
            return null;
        }

        if (!known.TryGetValue(code, out var found))
        {
            row.Refuse(field, missing);
        }

        return found;
    }

    private static decimal ReadNumber(CheckedRow row, string field, bool isNeeded)
    {
        if (row[field] is not { } text)
        {
            if (isNeeded)
            {
                row.Refuse(field, "required");
            }

            return 0;
        }

        if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        row.Refuse(field, "import.wrong_number");
        return 0;
    }

    private static int? ReadDays(CheckedRow row)
    {
        if (row[ImportFields.DeliveryDays] is not { } text)
        {
            return null;
        }

        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var days))
        {
            return days;
        }

        row.Refuse(ImportFields.DeliveryDays, "import.wrong_number");
        return null;
    }

    private static DateOnly? ReadDate(CheckedRow row, string field)
    {
        if (row[field] is not { } text)
        {
            row.Refuse(field, "required");
            return null;
        }

        if (DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        row.Refuse(field, "import.wrong_date");
        return null;
    }
}
