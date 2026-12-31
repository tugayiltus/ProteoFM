using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Costs;

/// <summary>
/// Cost that nothing counts by itself. Time and parts of work get their lines from the time entry and from the movement, so
/// they are refused here.
/// </summary>
/// <param name="Kind"><c>OutsideService</c> or <c>Other</c>.</param>
/// <param name="CostOn">The day at the site. Not after today.</param>
/// <param name="AssetId">For work, the asset of the work. It may be left out there.</param>
/// <param name="DepartmentId">Without it, the department of the asset, else the one of the work.</param>
/// <param name="VendorJobId">The job of a vendor on this work that the amount pays. A job is counted once.</param>
/// <param name="Minutes">The time of outside people on this job, who need no account. Only with <c>HourlyRate</c>.</param>
/// <param name="HourlyRate">The agreed price of one hour. The amount has to be the time at this price.</param>
/// <param name="PurchaseOrderId">
/// The order that the amount pays. Such an amount is refused: the parts of an order become a cost when work uses them, so the
/// invoice would count them twice (ADR-0075).
/// </param>
public sealed record NewCost(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] CostKind Kind,
    [property: JsonRequired] DateOnly CostOn, [property: JsonRequired] decimal Amount,
    [property: JsonRequired] string Currency, [property: JsonRequired] string Description, Guid? WorkOrderId = null,
    Guid? AssetId = null, Guid? DepartmentId = null, Guid? VendorId = null, Guid? VendorJobId = null,
    int? Minutes = null, decimal? HourlyRate = null, Guid? PurchaseOrderId = null);

/// <param name="Reason">Why the line was wrong.</param>
public sealed record CostReversal([property: JsonRequired] string Reason);

/// <summary>The lines of cost: what work counted, and what people add.</summary>
public sealed class CostService(
    ProteoDbContext context, OrganizationAccess access, CostReader costs, WorkOrderReader workOrders,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private static readonly DateOnly FirstDay = new(1900, 1, 1);

    public Task<CostPage> ListAsync(
        ActiveSession active, CostFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var lines = costs.Find(grants, active.UserId, filter);
            return new CostPage(
                await costs.ReadAsync(lines.Shown, grants, page.Offset, page.Size, token), await lines.Shown.CountAsync(token),
                await lines.LeftOut.AnyAsync(token));
        }, cancellationToken);
    }

    public Task<CostSummary> SummarizeAsync(ActiveSession active, CostFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        return access.ExecuteForMemberAsync(
            active, (grants, token) => costs.SummarizeAsync(grants, active.UserId, filter, token), cancellationToken);
    }

    public Task<CostItem> AddAsync(
        ActiveSession active, NewCost cost, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(cost);
        var errors = new Dictionary<string, string[]>();
        if (cost.Kind is not (CostKind.OutsideService or CostKind.Other))
        {
            errors["kind"] = ["not_supported"];
        }

        errors.CheckAmount("amount", cost.Amount, PurchaseMoney.Places);
        errors.CheckCurrency("currency", cost.Currency);
        errors.CheckText("description", cost.Description, Lengths.Reason);
        if (cost.Kind != CostKind.OutsideService && cost.VendorId is not null)
        {
            errors["vendorId"] = ["not_supported"];
        }

        if (cost.VendorJobId is not null && (cost.VendorId is null || cost.WorkOrderId is null))
        {
            errors["vendorJobId"] = ["not_supported"];
        }

        CheckHours(cost, errors);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, async (scope, grants, token) =>
        {
            scope.Require(cost.FacilityId);
            var zone = await context.Facilities.Where(row => row.Id == cost.FacilityId && row.SampleSetId == null)
                .Select(row => row.TimeZone).SingleOrDefaultAsync(token) ?? throw FieldChecks.NotSupported("facilityId");
            if (cost.CostOn < FirstDay
                || cost.CostOn > TimeZoneInfo.FindSystemTimeZoneById(zone).DayOf(clock.GetUtcNow()))
            {
                throw FieldChecks.NotSupported("costOn");
            }

            var work = cost.WorkOrderId is { } workOrderId
                ? await FindWorkAsync(workOrderId, cost, grants, active.UserId, token)
                : null;
            var assetId = work is null ? cost.AssetId : work.AssetId;
            if (cost.AssetId is not null && cost.AssetId != assetId)
            {
                throw FieldChecks.NotSupported("assetId");
            }

            var asset = await context.Assets.AsNoTracking().SingleOrDefaultAsync(row => row.Id == assetId, token);
            if (work is null && assetId is not null
                && (asset is null || asset.FacilityId != cost.FacilityId || asset.SampleSetId is not null))
            {
                throw FieldChecks.NotSupported("assetId");
            }

            if (cost.DepartmentId is { } departmentId
                && !await context.Departments.AnyAsync(row => row.Id == departmentId, token))
            {
                throw FieldChecks.NotSupported("departmentId");
            }

            await RefuseOrderAsync(cost, grants, active.UserId, token);
            await CheckVendorAsync(cost, grants, token);
            var line = new CostEntry
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = cost.FacilityId,
                AssetId = assetId,
                WorkOrderId = cost.WorkOrderId,
                DepartmentId = cost.DepartmentId ?? asset?.DepartmentId ?? work?.DepartmentId,
                Kind = cost.Kind,
                CostOn = cost.CostOn,
                Amount = cost.Amount,
                Currency = cost.Currency,
                Minutes = cost.Minutes,
                UnitPrice = cost.HourlyRate,
                VendorId = cost.VendorId,
                VendorJobId = cost.VendorJobId,
                Description = cost.Description.Trim(),
                EnteredBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            events.Audit("cost.added", CostEntry.Subject, line.Id, active.UserId);
            return line;
        }, collection, cancellationToken);
    }

    /// <summary>
    /// Takes a written line back with a second one for the same day, so a sum over the period is right again and both lines stay
    /// readable.
    /// </summary>
    public Task<CostItem> ReverseAsync(
        ActiveSession active, Guid id, CostReversal reversal, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(reversal);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", reversal.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, async (scope, grants, token) =>
        {
            var row = await costs.Visible(grants, active.UserId).Shown.AsNoTracking().SingleOrDefaultAsync(line => line.Id == id, token)
                ?? throw CostRefusals.NotFound();
            scope.Require(row.FacilityId);
            if (row.EnteredBy is null || row.ReversesId is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "cost.not_reversible");
            }

            if (await context.CostEntries.AnyAsync(line => line.ReversesId == id, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "cost.already_reversed");
            }

            events.Audit("cost.reversed", CostEntry.Subject, id, active.UserId);
            return new CostEntry
            {
                Id = Guid.CreateVersion7(),
                TenantId = row.TenantId,
                FacilityId = row.FacilityId,
                AssetId = row.AssetId,
                WorkOrderId = row.WorkOrderId,
                DepartmentId = row.DepartmentId,
                Kind = row.Kind,
                CostOn = row.CostOn,
                Amount = -row.Amount,
                Currency = row.Currency,
                VendorId = row.VendorId,
                VendorJobId = row.VendorJobId,
                ReversesId = row.Id,
                Description = reversal.Reason.Trim(),
                EnteredBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
        }, collection, cancellationToken);
    }

    private async Task<WorkOrder> FindWorkAsync(
        Guid id, NewCost cost, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        await workOrders.VisibleOrNone(grants, userId).AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id && row.FacilityId == cost.FacilityId && row.SampleSetId == null, cancellationToken)
        ?? throw FieldChecks.NotSupported("workOrderId");

    /// <summary>Hours always belong to a job, so that an invoice of the same job cannot count them again.</summary>
    private static void CheckHours(NewCost cost, Dictionary<string, string[]> errors)
    {
        if (cost is { Minutes: null, HourlyRate: null })
        {
            return;
        }

        if (cost.VendorJobId is null || cost.Minutes is null or < 1)
        {
            errors["minutes"] = ["not_supported"];
        }

        errors.CheckAmount("hourlyRate", cost.HourlyRate ?? 0, StockRules.CostPlaces);
        if (errors.Count == 0 && cost.Amount != PurchaseMoney.Round(
            cost.HourlyRate!.Value * cost.Minutes!.Value / CostRecorder.MinutesPerHour))
        {
            errors["amount"] = ["not_supported"];
        }
    }

    private async Task RefuseOrderAsync(
        NewCost cost, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        if (cost.PurchaseOrderId is not { } orderId)
        {
            return;
        }

        throw await context.OrdersFor(new PurchaseView(grants, userId))
            .AnyAsync(row => row.Id == orderId && row.FacilityId == cost.FacilityId, cancellationToken)
            ? new RejectedException(RejectionKind.Conflict, "cost.order_already_counted")
            : FieldChecks.NotSupported("purchaseOrderId");
    }

    private async Task CheckVendorAsync(
        NewCost cost, IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken)
    {
        if (cost.VendorId is { } vendorId
            && !await context.SeesVendorAsync(grants, vendorId, cost.FacilityId, cancellationToken))
        {
            throw FieldChecks.NotSupported("vendorId");
        }

        var counted = context.CostEntries.Where(row => row.VendorId == cost.VendorId && row.WorkOrderId == cost.WorkOrderId
            && row.ReversesId == null && !context.CostEntries.Any(line => line.ReversesId == row.Id));
        if (cost.VendorJobId is not { } jobId)
        {
            // An invoice that names no job can still be the one for hours that are counted.
            if (cost is { VendorId: not null, WorkOrderId: not null }
                && await counted.AnyAsync(row => row.Minutes != null, cancellationToken))
            {
                throw new RejectedException(RejectionKind.Conflict, "cost.already_counted");
            }

            return;
        }

        if (!await context.VendorJobs.AnyAsync(
            row => row.Id == jobId && row.VendorId == cost.VendorId && row.WorkOrderId == cost.WorkOrderId, cancellationToken))
        {
            throw FieldChecks.NotSupported("vendorJobId");
        }

        // The organization is held, so nobody adds the same job at the same time.
        var isHours = cost.Minutes is not null;
        if (await counted.AnyAsync(
            row => row.VendorJobId == jobId || (isHours && row.VendorJobId == null), cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "cost.already_counted");
        }
    }

    private Task<CostItem> WriteAsync(
        ActiveSession active, WriteKey? key,
        Func<AccessScope, IReadOnlyCollection<AccessGrant>, CancellationToken, Task<CostEntry>> change, string collection,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageCosts, token);
            var line = await change(scope, await context.ReadGrantsAsync(active.UserId, token), token);
            context.Add(line);
            idempotency.Complete(key, $"{collection}/{line.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await costs.ReadAsync(
                context.CostEntries.Where(row => row.Id == line.Id), await context.ReadGrantsAsync(active.UserId, token), 0, 1,
                token))[0];
        }, cancellationToken);
}

internal static class CostRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static void Require(this AccessScope scope, Guid facilityId)
    {
        if (!scope.Includes(facilityId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    public static void CheckAmount(this Dictionary<string, string[]> errors, string field, decimal amount, int places)
    {
        if (amount <= 0 || amount > StockRules.LargestQuantity || decimal.Round(amount, places) != amount)
        {
            errors[field] = ["not_supported"];
        }
    }
}
