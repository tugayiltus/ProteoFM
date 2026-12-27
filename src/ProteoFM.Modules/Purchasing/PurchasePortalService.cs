using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Purchasing;

/// <param name="Received">What the organization received and kept, so a partial delivery is visible.</param>
public sealed record PortalOrderLine(
    string? VendorCode, string Sku, string PartName, PartUnit Unit, decimal Quantity, decimal Received, PurchasePrice Price,
    decimal Net, decimal Tax, decimal Gross);

public sealed record PortalOrderUpdate(
    PurchaseUpdateKind Kind, string? Text, DateOnly? ExpectedOn, DateTimeOffset RecordedAt);

/// <summary>
/// An order as the vendor sees it. It names no request, no work, no approval, no other offer and no answer that the
/// organization wrote down itself. A new field here is a decision about what goes out (ADR-0067).
/// </summary>
/// <param name="Note">The note of the order, which is written for the vendor.</param>
public sealed record PortalOrder(
    Guid Id, string Number, PurchaseOrderState State, int OrderVersion, string DeliveryAddress, string InvoiceAddress,
    string? Note, PurchaseTotals Totals, DateTimeOffset SentAt, IReadOnlyList<PortalOrderLine> Lines,
    IReadOnlyList<PortalOrderUpdate> Updates, int Version);

/// <summary>
/// Shows the sent version of an order to the people of its vendor whose access opens orders. While the organization revises
/// an order, nobody outside sees it.
/// </summary>
public sealed class PurchasePortalService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    public Task<Page<PortalOrder>> ListAsync(ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForVendorAsync(active, async (vendorId, token) =>
        {
            var rows = OpenOrders(active.UserId, vendorId);
            var found = await rows.AsNoTracking().OrderByDescending(row => row.SentAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<PortalOrder>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PortalOrder> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForVendorAsync(active, async (vendorId, token) =>
        {
            var row = await OpenOrders(active.UserId, vendorId).AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == id, token) ?? throw PurchaseRefusals.NotFound();
            return (await DescribeAsync([row], token))[0];
        }, cancellationToken);
    }

    /// <summary>Accepts the order, declines it for a reason, or names the day on which the goods arrive.</summary>
    public Task<PortalOrder> AnswerAsync(
        ActiveSession active, Guid id, VendorAnswer answer, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(answer);
        PurchaseAnswers.Check(answer);
        return access.ExecuteForVendorAsync(active, async (vendorId, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await context.ShareTenantAsync(active.TenantId, token);
            var order = await context.PurchaseOrders
                .FromSql($"SELECT * FROM org.purchase_orders WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(token);

            // The access can have ended while this request waited for the order.
            if (order is null || !await OpenOrders(active.UserId, vendorId).AnyAsync(row => row.Id == id, token))
            {
                throw PurchaseRefusals.NotFound();
            }

            PurchaseRefusals.RequireVersion(order.Version, answer.Version);
            if (answer.ExpectedOn < await context.TodayAsync(clock, token))
            {
                throw FieldChecks.NotSupported("expectedOn");
            }

            context.Add(PurchaseAnswers.Apply(
                order, answer, PurchaseUpdateSource.Portal, active.UserId, clock.GetUtcNow()));
            order.Version++;
            events.Audit(
                "purchase_order.vendor_answered", PurchaseOrder.Subject, id, active.UserId, new { kind = answer.Kind });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync([order], token))[0];
        }, cancellationToken);
    }

    private IQueryable<PurchaseOrder> OpenOrders(Guid userId, Guid vendorId)
    {
        var now = clock.GetUtcNow();
        return context.PurchaseOrders.Where(row => row.VendorId == vendorId && row.SentVersion == row.CurrentVersion
            && context.Vendors.Any(vendor => vendor.Id == vendorId && vendor.IsActive)
            && context.VendorAccesses.Any(open => open.VendorId == vendorId && open.OpensOrders && open.EndedAt == null
                && open.ValidUntil > now && context.Memberships.Any(member =>
                    member.Id == open.MembershipId && member.UserId == userId && member.IsActive)));
    }

    private async Task<List<PortalOrder>> DescribeAsync(List<PurchaseOrder> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var versions = await context.PurchaseOrderVersions.AsNoTracking()
            .Where(version => ids.Contains(version.OrderId) && context.PurchaseOrders.Any(
                order => order.Id == version.OrderId && order.SentVersion == version.Number))
            .ToDictionaryAsync(version => version.OrderId, cancellationToken);
        var lines = await context.CurrentLines().AsNoTracking().Where(line => ids.Contains(line.OrderId))
            .OrderBy(line => line.Position).ToListAsync(cancellationToken);
        var received = await context.ReceivedAsync([.. lines.Select(line => line.Id)], cancellationToken);
        var updates = await context.PurchaseOrderUpdates.AsNoTracking()
            .Where(row => ids.Contains(row.OrderId) && row.Source == PurchaseUpdateSource.Portal)
            .OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id).ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(row =>
            {
                var version = versions[row.Id];
                return new PortalOrder(
                    row.Id, row.Number, row.State, version.Number, version.DeliveryAddress, version.InvoiceAddress,
                    version.Note,
                    new PurchaseTotals(version.Currency, version.NetTotal, version.TaxTotal, version.GrossTotal),
                    row.SentAt!.Value,
                    [
                        .. lines.Where(line => line.OrderId == row.Id).Select(line => new PortalOrderLine(
                            line.VendorCode, line.Sku, line.PartName, line.Unit, line.Quantity,
                            received.GetValueOrDefault(line.Id), PurchaseOrderReader.PriceOf(line), line.Net, line.Tax,
                            line.Gross)),
                    ],
                    [
                        .. updates.Where(update => update.OrderId == row.Id && update.VersionNumber == version.Number)
                            .Select(update => new PortalOrderUpdate(
                                update.Kind, update.Text, update.ExpectedOn, update.RecordedAt)),
                    ],
                    row.Version);
            }),
        ];
    }
}
