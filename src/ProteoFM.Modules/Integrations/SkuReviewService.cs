using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <param name="VendorId">The supplier whose code it is, or empty when a report of stock brought it.</param>
/// <param name="OutsideCode">The number of the outside system.</param>
/// <param name="Sku">What the outside system took for our number, or empty.</param>
/// <param name="Name">What the outside system calls it, or empty.</param>
/// <param name="PartId">The part that a person named.</param>
/// <param name="SeenAt">When the code last came.</param>
/// <param name="Version">Has to come back with every change.</param>
public sealed record SkuReviewItem(
    Guid Id, string SourceSystem, Guid? VendorId, string? VendorName, string OutsideCode, string? Sku, string? Name,
    SkuReviewReason Reason, SkuReviewState State, Guid? PartId, string? PartSku, string? PartName, DateTimeOffset SeenAt, DateTimeOffset? DecidedAt, int Version);

/// <param name="PartId">An active part. The next catalogue uses it for the code.</param>
public sealed record SkuMapping([property: JsonRequired] int Version, [property: JsonRequired] Guid PartId);

/// <summary>The codes of outside systems that a person has to look at.</summary>
public sealed class SkuReviewService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<Page<SkuReviewItem>> ListAsync(
        ActiveSession active, SkuReviewState? state, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            var rows = context.SkuReviews.AsNoTracking().Where(row => state == null || row.State == state);
            var found = await rows.OrderByDescending(row => row.SeenAt).ThenBy(row => row.OutsideCode).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<SkuReviewItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<SkuReviewItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            var review = await context.SkuReviews.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw NotFound();
            return (await DescribeAsync([review], token))[0];
        }, cancellationToken);

    public Task<SkuReviewItem> MapAsync(
        ActiveSession active, Guid id, SkuMapping input, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return DecideAsync(active, id, input.Version, key, location, async (review, token) =>
        {
            if (!await context.Parts.AnyAsync(row => row.Id == input.PartId && row.IsActive, token))
            {
                throw FieldChecks.NotSupported("partId");
            }

            (review.State, review.PartId, review.ConfirmedSku) = (SkuReviewState.Mapped, input.PartId, review.Sku);
            events.Audit("sku_review.mapped", SkuReview.Subject, id, active.UserId, new { review.OutsideCode, input.PartId });
        }, cancellationToken);
    }

    public Task<SkuReviewItem> DismissAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken) =>
        DecideAsync(active, id, version, key, location, (review, _) =>
        {
            (review.State, review.PartId, review.ConfirmedSku) = (SkuReviewState.Dismissed, null, null);
            events.Audit("sku_review.dismissed", SkuReview.Subject, id, active.UserId, new { review.OutsideCode });
            return Task.CompletedTask;
        }, cancellationToken);

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private Task<SkuReviewItem> DecideAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Func<SkuReview, CancellationToken, Task> decide, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageIntegrations, token);
            var review = await context.SkuReviews.SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw NotFound();
            if (review.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await decide(review, token);
            (review.DecidedBy, review.DecidedAt) = (active.UserId, clock.GetUtcNow());
            review.Version++;
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return (await DescribeAsync([review], token))[0];
        }, cancellationToken);

    private async Task<List<SkuReviewItem>> DescribeAsync(List<SkuReview> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.PartId).OfType<Guid>().Distinct().ToList();
        var parts = await context.Parts.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var suppliers = rows.Select(row => row.VendorId).OfType<Guid>().Distinct().ToList();
        var names = await context.Vendors.Where(row => suppliers.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        return [.. rows.Select(row =>
        {
            var part = row.PartId is { } partId ? parts[partId] : null;
            return new SkuReviewItem(
                row.Id, row.SourceSystem, row.VendorId, row.VendorId is { } vendorId ? names[vendorId] : null, row.OutsideCode,
                row.Sku, row.Name, row.Reason, row.State, row.PartId, part?.Sku, part?.Name, row.SeenAt, row.DecidedAt, row.Version);
        })];
    }
}
