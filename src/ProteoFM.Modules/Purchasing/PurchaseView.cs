using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Purchasing;

/// <summary>What a person may do with requests and orders, and at which sites. Each right stands alone (ADR-0067).</summary>
internal sealed record PurchaseView(IReadOnlyCollection<AccessGrant> Grants, Guid UserId)
{
    public bool Has(Permission permission, Guid facilityId) => AccessRules.IsAllowed(Grants, permission, facilityId);

    public bool HasAny(params Permission[] permissions) =>
        permissions.Any(permission => AccessRules.ScopeOf(Grants, permission) is not null);

    /// <summary>Whoever only receives goods sees quantities and no prices, unless they see the costs of the stock.</summary>
    public bool SeesMoney(Guid facilityId) => Has(Permission.ManagePurchases, facilityId)
        || Has(Permission.ApprovePurchases, facilityId) || Has(Permission.ViewStockCosts, facilityId);

    public Reach Of(Permission permission) => AccessRules.ScopeOf(Grants, permission) is { } scope
        ? new Reach(scope.IsWholeOrganization, [.. scope.FacilityIds ?? []])
        : new Reach(Everywhere: false, []);
}

/// <summary>Sites in a form that a query can carry.</summary>
internal sealed record Reach(bool Everywhere, Guid[] Sites);

internal static class PurchaseQueries
{
    /// <summary>
    /// The requests of the queues of a purchaser, all of them for whoever approves at the site, and always the own ones.
    /// </summary>
    public static IQueryable<PurchaseRequest> RequestsFor(this ProteoDbContext context, PurchaseView view)
    {
        var (asksEverywhere, asks) = view.Of(Permission.RequestPurchases);
        var (approvesEverywhere, approves) = view.Of(Permission.ApprovePurchases);
        var handled = context.RequestsHandledBy(view);
        var userId = view.UserId;
        return context.PurchaseRequests.Where(row =>
            approvesEverywhere || approves.Contains(row.FacilityId)
            || (row.CreatedBy == userId && (asksEverywhere || asks.Contains(row.FacilityId)))
            || handled.Any(other => other.Id == row.Id));
    }

    /// <summary>
    /// The requests that a purchaser buys for. A request without a queue belongs to the purchasers who have no queue at the
    /// site, so a purchaser of one queue sees nothing of the others.
    /// </summary>
    public static IQueryable<PurchaseRequest> RequestsHandledBy(this ProteoDbContext context, PurchaseView view)
    {
        var (everywhere, sites) = view.Of(Permission.ManagePurchases);
        var (approvesEverywhere, approves) = view.Of(Permission.ApprovePurchases);
        var queues = context.QueuesOf(view.UserId);
        return context.PurchaseRequests.Where(row =>
            (everywhere || sites.Contains(row.FacilityId))
            && (approvesEverywhere || approves.Contains(row.FacilityId)
                || (row.QueueId == null
                    ? !queues.Any(queue => queue.FacilityId == row.FacilityId)
                    : queues.Any(queue => queue.Id == row.QueueId))));
    }

    /// <summary>Beside the purchasers and approvers, whoever receives goods sees what was sent to a vendor.</summary>
    public static IQueryable<PurchaseOrder> OrdersFor(this ProteoDbContext context, PurchaseView view)
    {
        var (everywhere, sites) = view.Of(Permission.ManagePurchases);
        var (approvesEverywhere, approves) = view.Of(Permission.ApprovePurchases);
        var (receivesEverywhere, receives) = view.Of(Permission.ReceiveStock);
        var queues = context.QueuesOf(view.UserId);
        var userId = view.UserId;
        return context.PurchaseOrders.Where(row =>
            approvesEverywhere || approves.Contains(row.FacilityId)
            || (row.SentVersion != null && (receivesEverywhere || receives.Contains(row.FacilityId)))
            || ((everywhere || sites.Contains(row.FacilityId))
                && (row.CreatedBy == userId || (row.QueueId == null
                    ? !queues.Any(queue => queue.FacilityId == row.FacilityId)
                    : queues.Any(queue => queue.Id == row.QueueId)))));
    }

    /// <summary>Holds an order that the person sees. The order comes before requests, parts and stock.</summary>
    public static async Task<PurchaseOrder> HoldOrderAsync(
        this ProteoDbContext context, PurchaseView view, Guid id, CancellationToken cancellationToken)
    {
        var order = await context.PurchaseOrders.FromSql($"SELECT * FROM org.purchase_orders WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        return order is not null && await context.OrdersFor(view).AnyAsync(row => row.Id == id, cancellationToken)
            ? order
            : throw PurchaseRefusals.NotFound();
    }

    /// <summary>What arrived of each line and has not gone back.</summary>
    public static async Task<Dictionary<Guid, decimal>> ReceivedAsync(
        this ProteoDbContext context, IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken)
    {
        var ids = lineIds.ToArray();
        return await context.PurchaseReceiptLines.Where(row => ids.Contains(row.OrderLineId))
            .GroupBy(row => row.OrderLineId)
            .Select(group => new { group.Key, Sum = group.Sum(row => row.Quantity) })
            .ToDictionaryAsync(row => row.Key, row => row.Sum, cancellationToken);
    }

    public static IQueryable<PurchaseOrderLine> CurrentLines(this ProteoDbContext context) =>
        context.PurchaseOrderLines.Where(line => context.PurchaseOrders.Any(
            order => order.Id == line.OrderId && order.CurrentVersion == line.VersionNumber));

    /// <summary>
    /// The queue that takes the shortages of a category at a site. What belongs to no queue goes to the general one.
    /// </summary>
    public static async Task<Guid?> QueueForAsync(
        this ProteoDbContext context, Guid facilityId, Guid? categoryId, CancellationToken cancellationToken)
    {
        var queues = context.PurchaseQueues.Where(row => row.FacilityId == facilityId && row.IsActive);
        return await queues
            .Where(row => context.PurchaseQueueCategories.Any(
                link => link.QueueId == row.Id && link.CategoryId == categoryId))
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken)
            ?? await queues.Where(row => row.Kind == PurchaseQueueKind.General).OrderBy(row => row.Id)
                .Select(row => (Guid?)row.Id).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>The queues that a person buys for.</summary>
    public static IQueryable<PurchaseQueueRecord> QueuesOf(this ProteoDbContext context, Guid userId) =>
        context.PurchaseQueues.Where(queue => context.PurchaseQueueMembers.Any(member => member.QueueId == queue.Id
            && context.Memberships.Any(
                row => row.Id == member.MembershipId && row.UserId == userId && row.IsActive)));
}

/// <summary>Opens the organization for a purchase step, with the grants held until the change is stored.</summary>
public sealed class PurchaseGate(ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency)
{
    private static readonly Permission[] Any =
    [
        Permission.RequestPurchases, Permission.ManagePurchases, Permission.ApprovePurchases, Permission.ReceiveStock,
    ];

    internal Task<T> ReadAsync<T>(
        ActiveSession active, Func<PurchaseView, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active, (grants, token) => read(Enter(new PurchaseView(grants, active.UserId)), token), cancellationToken);
    }

    /// <summary>Stores the change and the key of the request in one transaction.</summary>
    /// <param name="change">Changes the rows and says how to describe the result and which record it is.</param>
    internal Task<T> WriteAsync<T>(
        ActiveSession active, WriteKey? key, Func<PurchaseView, CancellationToken, Task<PurchaseChange<T>>> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var view = Enter(new PurchaseView(await context.HoldGrantsAsync(active, token), active.UserId));
            var done = await change(view, token);
            idempotency.Complete(key, done.Location);
            await context.SaveOrRejectAsync(done.Conflict, token);
            return await done.Describe(token);
        }, cancellationToken);
    }

    private static PurchaseView Enter(PurchaseView view) => view.HasAny(Any) ? view : throw PurchaseRefusals.Forbidden();
}

/// <param name="Location">The address of the record, for a repeated request.</param>
/// <param name="Conflict">The answer when a rule of the database refuses the change.</param>
internal sealed record PurchaseChange<T>(
    string Location, Func<CancellationToken, Task<T>> Describe, string Conflict = "version.conflict");
