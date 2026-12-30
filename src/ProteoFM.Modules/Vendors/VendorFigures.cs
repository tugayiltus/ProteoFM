using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Vendors;

/// <param name="Met">The jobs that kept the target.</param>
/// <param name="Measured">The jobs that kept it or missed it. One that still has time counts nowhere.</param>
public sealed record VendorTarget(int Met, int Measured);

/// <param name="AverageScore">Empty before the first rating.</param>
/// <param name="Spending">What was ordered, by currency. Empty when nothing was ordered or the reader may not see the costs.</param>
public sealed record VendorOverview(
    int OpenJobs, int CompletedJobs, VendorTarget Response, VendorTarget Service, double? AverageScore, int Ratings,
    IReadOnlyList<VendorAmount> Spending);

/// <param name="WorkOrderId">Empty when this person does not see the work itself.</param>
/// <param name="Title">Empty for the same reason.</param>
public sealed record VendorJobSummary(
    Guid Id, Guid? WorkOrderId, string Number, string? Title, string FacilityName, VendorJobStatus Status,
    DateTimeOffset DispatchedAt, DateTimeOffset? ServiceDueAt, DateTimeOffset? ClosedAt, int? Score);

/// <summary>What the record of a vendor shows about its jobs. A person sees only the figures of the own sites.</summary>
public sealed class VendorFigures(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders, IVendorSpending spending,
    TimeProvider clock)
{
    public Task<VendorOverview> ReadAsync(ActiveSession active, Guid vendorId, CancellationToken cancellationToken) =>
        ReadAsync(active, vendorId, async (rows, grants, _, token) =>
        {
            var now = clock.GetUtcNow();
            var counted = rows.Where(row => row.Status != VendorJobStatus.Cancelled);
            var answered = counted.Where(row => row.ResponseDueAt != null
                && (row.RespondedAt != null || (row.ClosedAt == null && row.ResponseDueAt < now)));
            var served = counted.Where(row => row.ServiceDueAt != null && row.Status != VendorJobStatus.Declined
                && (row.SubmittedAt != null || row.ClosedAt != null || row.ServiceDueAt < now));
            var ratings = context.VendorRatings.Where(rating => rows.Any(row => row.Id == rating.JobId));
            var costs = AccessRules.ScopeOf(grants, Permission.ViewStockCosts);
            var today = await context.TodayAsync(clock, token);
            return new VendorOverview(
                await rows.CountAsync(row => row.ClosedAt == null, token),
                await rows.CountAsync(row => row.Status == VendorJobStatus.Completed, token),
                new VendorTarget(
                    await answered.CountAsync(row => row.RespondedAt <= row.ResponseDueAt, token),
                    await answered.CountAsync(token)),
                new VendorTarget(
                    await served.CountAsync(row => (row.SubmittedAt ?? row.ClosedAt) <= row.ServiceDueAt, token),
                    await served.CountAsync(token)),
                await ratings.AverageAsync(rating => (double?)rating.Score, token),
                await ratings.CountAsync(token),
                costs is null
                    ? []
                    : await spending.SinceAsync(vendorId, costs.FacilityIds, new DateOnly(today.Year, 1, 1), token));
        }, cancellationToken);

    /// <summary>The jobs of the vendor, the latest first.</summary>
    public Task<Page<VendorJobSummary>> ListJobsAsync(
        ActiveSession active, Guid vendorId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return ReadAsync(active, vendorId, async (rows, _, seen, token) =>
        {
            var found = await rows.OrderByDescending(row => row.DispatchedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new
                {
                    row.Id,
                    row.WorkOrderId,
                    Number = context.WorkOrders.Where(work => work.Id == row.WorkOrderId).Select(work => work.Number).Single(),
                    Title = seen.Where(work => work.Id == row.WorkOrderId).Select(work => work.Title).FirstOrDefault(),
                    FacilityName = context.Facilities.Where(site => site.Id == row.FacilityId)
                        .Select(site => site.Name).Single(),
                    row.Status,
                    row.DispatchedAt,
                    row.ServiceDueAt,
                    row.ClosedAt,
                    Score = context.VendorRatings.Where(rating => rating.JobId == row.Id)
                        .Select(rating => (int?)rating.Score).FirstOrDefault(),
                })
                .ToListAsync(token);
            return new Page<VendorJobSummary>(
                [.. found.Select(row => new VendorJobSummary(
                    row.Id, row.Title is null ? null : row.WorkOrderId, row.Number, row.Title, row.FacilityName,
                    row.Status, row.DispatchedAt, row.ServiceDueAt, row.ClosedAt, row.Score))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// Leaves out jobs at other sites, jobs whose type of work this person may not see (ADR-0054), and jobs whose work
    /// became sensitive afterwards, unless this person handles it.
    /// </summary>
    internal IQueryable<VendorJob> JobsFor(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var scope = AccessRules.ScopeOf(grants, Permission.ViewVendors) ?? throw VendorRefusals.Forbidden();
        var facilities = scope.FacilityIds;
        var seen = workOrders.VisibleOrNone(grants, userId);
        var ofTypes = context.WorkOrders.WithinTypes(context, userId);
        return context.VendorJobs.AsNoTracking().Where(row => (facilities == null || facilities.Contains(row.FacilityId))
            && (seen.Any(work => work.Id == row.WorkOrderId)
                || ofTypes.Any(work => work.Id == row.WorkOrderId && !context.RequestCategories.Any(
                    category => category.Id == work.CategoryId && category.IsSensitive))));
    }

    private Task<T> ReadAsync<T>(
        ActiveSession active, Guid vendorId,
        Func<IQueryable<VendorJob>, IReadOnlyCollection<AccessGrant>, IQueryable<WorkOrder>, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ViewVendors) ?? throw VendorRefusals.Forbidden();
            if (!await context.VendorsIn(scope).AnyAsync(row => row.Id == vendorId, token))
            {
                throw VendorRefusals.NotFound();
            }

            var rows = JobsFor(grants, active.UserId).Where(row => row.VendorId == vendorId);
            return await read(rows, grants, workOrders.VisibleOrNone(grants, active.UserId), token);
        }, cancellationToken);
    }
}
