using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Purchasing;

/// <param name="WarehouseId">The store that receives the goods.</param>
/// <param name="QueueId">Without one, the order goes to the queue that all its requests have in common.</param>
public sealed record NewPurchaseOrder(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] Guid WarehouseId,
    [property: JsonRequired] Guid VendorId, [property: JsonRequired] string Currency,
    [property: JsonRequired] string DeliveryAddress, [property: JsonRequired] string InvoiceAddress,
    [property: JsonRequired] IReadOnlyList<NewPurchaseOrderLine> Lines, Guid? QueueId = null, string? Note = null);

public sealed record PurchaseOrderChange(
    [property: JsonRequired] string Currency, [property: JsonRequired] string DeliveryAddress,
    [property: JsonRequired] string InvoiceAddress, [property: JsonRequired] IReadOnlyList<NewPurchaseOrderLine> Lines,
    [property: JsonRequired] int Version, string? Note = null);

/// <param name="Version">The version of the record that the person has seen.</param>
public sealed record PurchaseOrderReason([property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <param name="Text">Needed when the vendor declines.</param>
/// <param name="ExpectedOn">The day on which the goods arrive. Needed for a shipment.</param>
public sealed record VendorAnswer(
    [property: JsonRequired] int Version, [property: JsonRequired] PurchaseUpdateKind Kind, string? Text = null,
    DateOnly? ExpectedOn = null);

/// <summary>Writes orders and takes them through approval and sending (ADR-0067).</summary>
public sealed class PurchaseOrderService(
    ProteoDbContext context, PurchaseGate gate, PurchaseOrderLines lines, PurchaseOrderReader reader, StockLedger ledger,
    EventRecorder events, WebhookWriter webhooks, TimeProvider clock)
{
    public Task<PurchaseOrderDetails> CreateAsync(
        ActiveSession active, NewPurchaseOrder content, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(content);
        Check(content.Currency, content.DeliveryAddress, content.InvoiceAddress, content.Note, content.Lines);
        return gate.WriteAsync<PurchaseOrderDetails>(active, key, async (view, token) =>
        {
            if (!view.Has(Permission.ManagePurchases, content.FacilityId))
            {
                throw PurchaseRefusals.Forbidden();
            }

            var order = await AddAsync(active.TenantId, content, view, token);
            events.Audit("purchase_order.added", PurchaseOrder.Subject, order.Id, active.UserId);
            return new($"{collection}/{order.Id}", token => reader.DescribeAsync(order.Id, view, token));
        }, cancellationToken);
    }

    public Task<PurchaseOrderDetails> ChangeAsync(
        ActiveSession active, Guid id, PurchaseOrderChange content, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(content);
        Check(content.Currency, content.DeliveryAddress, content.InvoiceAddress, content.Note, content.Lines);
        return StepAsync(
            active, id, content.Version, PurchaseOrderAction.Change, "purchase_order.changed", key, location,
            (order, version, view, token) => RewriteAsync(order, version, content, view, token), cancellationToken);
    }

    /// <summary>Writes the draft that an outside system asks for. Its caller has checked the site and records the change.</summary>
    internal Task<PurchaseOrder> AddFromOutsideAsync(
        Guid tenantId, NewPurchaseOrder content, PurchaseView view, CancellationToken cancellationToken)
    {
        Check(content.Currency, content.DeliveryAddress, content.InvoiceAddress, content.Note, content.Lines);
        return AddAsync(tenantId, content, view, cancellationToken);
    }

    /// <summary>
    /// Takes what an outside system changed into its draft. An order that somebody changed or submitted since stays as it is.
    /// </summary>
    internal async Task<PurchaseOrder> ChangeFromOutsideAsync(
        Guid id, NewPurchaseOrder content, int recordVersion, PurchaseView view, CancellationToken cancellationToken)
    {
        Check(content.Currency, content.DeliveryAddress, content.InvoiceAddress, content.Note, content.Lines);
        var order = await context.PurchaseOrders.FromSql($"SELECT * FROM org.purchase_orders WHERE id = {id} FOR UPDATE")
            .SingleAsync(cancellationToken);
        if (!PurchaseRules.Allows(order.State, PurchaseOrderAction.Change, await HasGoodsAsync(id, cancellationToken)))
        {
            throw PurchaseRefusals.WrongStatus();
        }

        PurchaseRefusals.RequireVersion(order.Version, recordVersion);

        if ((order.FacilityId, order.WarehouseId, order.VendorId)
            != (content.FacilityId, content.WarehouseId, content.VendorId))
        {
            throw FieldChecks.NotSupported("vendorId");
        }

        var version = await context.PurchaseOrderVersions.SingleAsync(
            row => row.OrderId == id && row.Number == order.CurrentVersion, cancellationToken);
        await RewriteAsync(
            order, version,
            new(content.Currency, content.DeliveryAddress, content.InvoiceAddress, content.Lines, recordVersion, content.Note),
            view, cancellationToken);
        order.Version++;
        return order;
    }

    /// <summary>Hands the version over for a decision. From now on it stays as it is.</summary>
    public Task<PurchaseOrderDetails> SubmitAsync(
        ActiveSession active, Guid id, int recordVersion, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        StepAsync(
            active, id, recordVersion, PurchaseOrderAction.Submit, "purchase_order.submitted", key, location,
            (order, version, _, _) =>
            {
                version.SubmittedBy = active.UserId;
                version.SubmittedAt = clock.GetUtcNow();
                order.State = PurchaseOrderState.Submitted;
                return Task.CompletedTask;
            }, cancellationToken);

    public Task<PurchaseOrderDetails> ApproveAsync(
        ActiveSession active, Guid id, int recordVersion, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        DecideAsync(
            active, id, recordVersion, PurchaseDecision.Approved, reason: null, key, location, cancellationToken);

    /// <summary>The reason and the version stay, also after somebody corrected the order.</summary>
    public Task<PurchaseOrderDetails> RejectAsync(
        ActiveSession active, Guid id, PurchaseOrderReason rejection, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rejection);
        CheckReason(rejection.Reason);
        return DecideAsync(
            active, id, rejection.Version, PurchaseDecision.Rejected, rejection.Reason.Trim(), key, location,
            cancellationToken);
    }

    /// <summary>
    /// Opens the next version as a copy of the last one. It needs its own approval, and the vendor does not see the one
    /// before it any more.
    /// </summary>
    public Task<PurchaseOrderDetails> ReviseAsync(
        ActiveSession active, Guid id, int recordVersion, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        StepAsync(
            active, id, recordVersion, PurchaseOrderAction.Revise, "purchase_order.revised", key, location,
            async (order, version, _, token) =>
            {
                var next = new PurchaseOrderVersion
                {
                    TenantId = order.TenantId,
                    OrderId = order.Id,
                    Number = version.Number + 1,
                    Currency = version.Currency,
                    DeliveryAddress = version.DeliveryAddress,
                    InvoiceAddress = version.InvoiceAddress,
                    Note = version.Note,
                    NetTotal = version.NetTotal,
                    TaxTotal = version.TaxTotal,
                    GrossTotal = version.GrossTotal,
                    CreatedBy = active.UserId,
                    CreatedAt = clock.GetUtcNow(),
                };
                context.Add(next);
                await lines.CopyAsync(version, next, token);
                order.CurrentVersion = next.Number;
                order.State = PurchaseOrderState.Draft;
            }, cancellationToken);

    /// <summary>Shows the approved version to the vendor in the portal. No mail goes out.</summary>
    public Task<PurchaseOrderDetails> SendAsync(
        ActiveSession active, Guid id, int recordVersion, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        StepAsync(
            active, id, recordVersion, PurchaseOrderAction.Send, "purchase_order.sent", key, location,
            async (order, _, _, token) =>
            {
                if (!await context.Vendors.AnyAsync(row => row.Id == order.VendorId && row.IsActive, token))
                {
                    throw new RejectedException(RejectionKind.Conflict, "vendor.inactive");
                }

                order.SentVersion = order.CurrentVersion;
                order.SentAt = clock.GetUtcNow();
                order.State = PurchaseOrderState.Sent;
                await webhooks.TellAsync(WebhookEvent.OrderSent, order, token);
            }, cancellationToken);

    /// <summary>Writes down what the vendor said by telephone or mail.</summary>
    public Task<PurchaseOrderDetails> RecordAnswerAsync(
        ActiveSession active, Guid id, VendorAnswer answer, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        PurchaseAnswers.Check(answer);
        return StepAsync(
            active, id, answer.Version, PurchaseOrderAction.RecordAnswer, "purchase_order.answer_recorded", key, location,
            (order, _, _, _) =>
            {
                context.Add(PurchaseAnswers.Apply(
                    order, answer, PurchaseUpdateSource.Organization, active.UserId, clock.GetUtcNow()));
                return Task.CompletedTask;
            }, cancellationToken);
    }

    /// <summary>
    /// Ends the order with a reason. What arrived stays, and the requests for which nothing arrived are open again.
    /// </summary>
    public Task<PurchaseOrderDetails> CancelAsync(
        ActiveSession active, Guid id, PurchaseOrderReason cancellation, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancellation);
        CheckReason(cancellation.Reason);
        return StepAsync(
            active, id, cancellation.Version, PurchaseOrderAction.Cancel, "purchase_order.cancelled", key, location,
            async (order, version, _, token) =>
            {
                await lines.ReleaseRequestsAsync(order, token);
                order.State = PurchaseOrderState.Closed;
                order.ClosedAt = clock.GetUtcNow();
                order.CloseReason = cancellation.Reason.Trim();
                var parts = await context.PurchaseOrderLines
                    .Where(line => line.OrderId == order.Id && line.VersionNumber == version.Number)
                    .Select(line => line.PartId).Distinct().ToListAsync(token);
                await ledger.AskForCheckAsync(parts, order.WarehouseId, token);
                if (order.SentVersion is not null)
                {
                    await webhooks.TellAsync(WebhookEvent.OrderCancelled, order, token);
                }
            }, cancellationToken);
    }

    /// <summary>A new draft with its first version, after the place, the vendor and the queue fit.</summary>
    private async Task<PurchaseOrder> AddAsync(
        Guid tenantId, NewPurchaseOrder content, PurchaseView view, CancellationToken cancellationToken)
    {
        await CheckPlaceAsync(content, cancellationToken);
        var now = clock.GetUtcNow();
        var queueId = await ChooseQueueAsync(content, view, cancellationToken);
        var (year, sequence) = await context.TakeOrderNumberAsync(tenantId, clock, cancellationToken);
        var order = new PurchaseOrder
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            FacilityId = content.FacilityId,
            WarehouseId = content.WarehouseId,
            QueueId = queueId,
            VendorId = content.VendorId,
            Year = year,
            Sequence = sequence,
            CreatedBy = view.UserId,
            CreatedAt = now,
        };
        var version = new PurchaseOrderVersion
        {
            TenantId = tenantId,
            OrderId = order.Id,
            Number = order.CurrentVersion,
            Currency = content.Currency,
            DeliveryAddress = content.DeliveryAddress.Trim(),
            InvoiceAddress = content.InvoiceAddress.Trim(),
            Note = Optional(content.Note),
            CreatedBy = view.UserId,
            CreatedAt = now,
        };
        context.Add(order);
        context.Add(version);
        await lines.ReplaceAsync(order, version, content.Lines, view, cancellationToken);
        return order;
    }

    private Task RewriteAsync(
        PurchaseOrder order, PurchaseOrderVersion version, PurchaseOrderChange content, PurchaseView view,
        CancellationToken cancellationToken)
    {
        version.Currency = content.Currency;
        version.DeliveryAddress = content.DeliveryAddress.Trim();
        version.InvoiceAddress = content.InvoiceAddress.Trim();
        version.Note = Optional(content.Note);
        return lines.ReplaceAsync(order, version, content.Lines, view, cancellationToken);
    }

    private Task<PurchaseOrderDetails> DecideAsync(
        ActiveSession active, Guid id, int recordVersion, PurchaseDecision decision, string? reason, WriteKey? key,
        string location, CancellationToken cancellationToken) =>
        StepAsync(
            active, id, recordVersion, PurchaseOrderAction.Decide,
            decision == PurchaseDecision.Approved ? "purchase_order.approved" : "purchase_order.rejected", key, location,
            (order, version, _, _) =>
            {
                if (PurchaseOrderReader.IsOwn(order, version, active.UserId))
                {
                    throw PurchaseRefusals.OwnOrder();
                }

                version.Decision = decision;
                version.DecidedBy = active.UserId;
                version.DecidedAt = clock.GetUtcNow();
                version.DecisionReason = reason;
                order.State = decision == PurchaseDecision.Approved
                    ? PurchaseOrderState.Approved
                    : PurchaseOrderState.Rejected;
                return Task.CompletedTask;
            }, cancellationToken);

    private Task<PurchaseOrderDetails> StepAsync(
        ActiveSession active, Guid id, int recordVersion, PurchaseOrderAction action, string audit, WriteKey? key,
        string location, Func<PurchaseOrder, PurchaseOrderVersion, PurchaseView, CancellationToken, Task> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return gate.WriteAsync<PurchaseOrderDetails>(active, key, async (view, token) =>
        {
            var order = await context.HoldOrderAsync(view, id, token);
            var right = action == PurchaseOrderAction.Decide ? Permission.ApprovePurchases : Permission.ManagePurchases;
            if (!view.Has(right, order.FacilityId))
            {
                throw PurchaseRefusals.Forbidden();
            }

            PurchaseRefusals.RequireVersion(order.Version, recordVersion);
            if (!PurchaseRules.Allows(order.State, action, await HasGoodsAsync(id, token)))
            {
                throw PurchaseRefusals.WrongStatus();
            }

            var version = await context.PurchaseOrderVersions.SingleAsync(
                row => row.OrderId == id && row.Number == order.CurrentVersion, token);
            await change(order, version, view, token);
            order.Version++;
            events.Audit(
                audit, PurchaseOrder.Subject, id, active.UserId, new { orderVersion = version.Number });
            return new(location, token => reader.DescribeAsync(id, view, token));
        }, cancellationToken);
    }

    private async Task<bool> HasGoodsAsync(Guid orderId, CancellationToken cancellationToken) =>
        await context.PurchaseReceiptLines.Where(row => row.OrderId == orderId)
            .SumAsync(row => row.Quantity, cancellationToken) > 0;

    private async Task CheckPlaceAsync(NewPurchaseOrder content, CancellationToken cancellationToken)
    {
        if (!await context.Warehouses.AnyAsync(
            row => row.Id == content.WarehouseId && row.FacilityId == content.FacilityId && row.IsActive,
            cancellationToken))
        {
            throw FieldChecks.NotSupported("warehouseId");
        }

        if (!await context.VendorsIn(new AccessScope([content.FacilityId]))
            .AnyAsync(row => row.Id == content.VendorId && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("vendorId");
        }
    }

    /// <summary>A purchaser writes orders for the own queues. Whoever approves at the site can name each of them.</summary>
    private async Task<Guid?> ChooseQueueAsync(
        NewPurchaseOrder content, PurchaseView view, CancellationToken cancellationToken)
    {
        if (content.QueueId is not { } queueId)
        {
            var requests = content.Lines.Select(line => line.RequestId).OfType<Guid>().ToArray();
            var queues = await context.PurchaseRequests.Where(row => requests.Contains(row.Id))
                .Select(row => row.QueueId).Distinct().ToListAsync(cancellationToken);
            return queues is [var only] ? only : null;
        }

        var allowed = view.Has(Permission.ApprovePurchases, content.FacilityId)
            ? context.PurchaseQueues
            : context.QueuesOf(view.UserId);
        return await allowed.AnyAsync(
            row => row.Id == queueId && row.FacilityId == content.FacilityId && row.IsActive, cancellationToken)
            ? queueId
            : throw FieldChecks.NotSupported("queueId");
    }

    private static void Check(
        string currency, string deliveryAddress, string invoiceAddress, string? note,
        IReadOnlyList<NewPurchaseOrderLine> newLines)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckCurrency("currency", currency);
        errors.CheckText("deliveryAddress", deliveryAddress, Lengths.Reason);
        errors.CheckText("invoiceAddress", invoiceAddress, Lengths.Reason);
        errors.CheckOptionalText("note", note, Lengths.Comment);
        PurchaseOrderLines.Check(errors, newLines);
        RejectedException.ThrowIfAny(errors);
    }

    private static void CheckReason(string? reason)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>The answers of a vendor, whoever writes them down.</summary>
internal static class PurchaseAnswers
{
    public static void Check(VendorAnswer answer)
    {
        var errors = new Dictionary<string, string[]>();
        if (answer.Kind == PurchaseUpdateKind.Declined)
        {
            errors.CheckText("text", answer.Text, Lengths.Reason);
        }
        else
        {
            errors.CheckOptionalText("text", answer.Text, Lengths.Reason);
        }

        if (answer.Kind == PurchaseUpdateKind.Shipped && answer.ExpectedOn is null)
        {
            errors["expectedOn"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>Changes the state of an order that this transaction holds.</summary>
    public static PurchaseOrderUpdate Apply(
        PurchaseOrder order, VendorAnswer answer, PurchaseUpdateSource source, Guid userId, DateTimeOffset now)
    {
        order.State = PurchaseRules.After(order.State, answer.Kind) ?? throw PurchaseRefusals.WrongStatus();
        return new PurchaseOrderUpdate
        {
            Id = Guid.CreateVersion7(),
            TenantId = order.TenantId,
            VendorId = order.VendorId,
            OrderId = order.Id,
            VersionNumber = order.CurrentVersion,
            Kind = answer.Kind,
            Source = source,
            Text = string.IsNullOrWhiteSpace(answer.Text) ? null : answer.Text.Trim(),
            ExpectedOn = answer.ExpectedOn,
            RecordedBy = userId,
            RecordedAt = now,
        };
    }
}
