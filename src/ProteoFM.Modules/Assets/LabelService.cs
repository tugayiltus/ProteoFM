using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assets;

/// <param name="RevokedAt">Empty while the label is valid.</param>
public sealed record LabelItem(Guid Id, string Code, DateTimeOffset CreatedAt, DateTimeOffset? RevokedAt);

/// <summary>Where a label leads.</summary>
public sealed record LabelTarget(Guid AssetId);

/// <summary>Creates, revokes and reads the labels of assets.</summary>
public sealed class LabelService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, IdempotencyGuard idempotency,
    EventRecorder events, IOptions<MailOptions> options, TimeProvider clock)
{
    /// <summary>Creates a label and revokes the one before, which may still be on the asset or lost.</summary>
    public Task<LabelItem> CreateAsync(
        ActiveSession active, Guid assetId, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageLabels, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageLabels, token);
            var asset = await assets.FindAsync(scope, assetId, token);
            if (await context.AssetLabels.SingleOrDefaultAsync(
                row => row.AssetId == asset.Id && row.RevokedAt == null, token) is { } old)
            {
                Revoke(old, active);

                // The database allows one valid label, so the old one has to go before the new one comes.
                await context.SaveChangesAsync(token);
            }

            var label = new AssetLabel
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = asset.Id,
                Code = LabelCode.Create(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(label);
            events.Audit("asset.label_created", AssetReader.Subject, asset.Id, active.UserId, new { labelId = label.Id });
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return Describe(label);
        }, cancellationToken);
    }

    /// <summary>Makes a label invalid, for example a lost one. A second time changes nothing.</summary>
    public Task<LabelItem> RevokeAsync(
        ActiveSession active, Guid id, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageLabels, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageLabels, token);
            var label = await context.AssetLabels.SingleOrDefaultAsync(row => row.Id == id, token) ?? throw NotFound();
            await assets.FindAsync(scope, label.AssetId, token);
            if (label.RevokedAt is null)
            {
                Revoke(label, active);
            }

            idempotency.Complete(key, $"{collection}/{label.AssetId}/labels/current");
            await context.SaveChangesAsync(token);
            return Describe(label);
        }, cancellationToken);
    }

    /// <returns>The valid label, or null when the asset has none.</returns>
    public Task<LabelItem?> ReadCurrentAsync(
        ActiveSession active, Guid assetId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            return await FindCurrentAsync(asset, token) is { } label ? Describe(label) : null;
        }, cancellationToken);

    /// <summary>Draws the valid label for printing.</summary>
    public Task<string> DrawCurrentAsync(
        ActiveSession active, Guid assetId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var label = await FindCurrentAsync(asset, token) ?? throw NotFound();
            return LabelDrawing.Draw(options.Value.CreateLabelLink(label.Code), label.Code, asset.Code);
        }, cancellationToken);

    /// <summary>
    /// Finds the asset of a code in the chosen organization. That a label was revoked is told only to people who see
    /// the asset.
    /// </summary>
    public Task<LabelTarget> ResolveAsync(ActiveSession active, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        return access.ExecuteAsync(active, Permission.ViewAssetNames, async (scope, token) =>
        {
            var wanted = LabelCode.Read(code);
            var label = await context.AssetLabels.AsNoTracking().SingleOrDefaultAsync(row => row.Code == wanted, token)
                ?? throw NotFound();
            var asset = await assets.FindAsync(scope, label.AssetId, token);
            return label.RevokedAt is null
                ? new LabelTarget(asset.Id)
                : throw new RejectedException(RejectionKind.Conflict, "label.revoked");
        }, cancellationToken);
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static LabelItem Describe(AssetLabel label) => new(label.Id, label.Code, label.CreatedAt, label.RevokedAt);

    private Task<AssetLabel?> FindCurrentAsync(Asset asset, CancellationToken cancellationToken) =>
        context.AssetLabels.AsNoTracking()
            .SingleOrDefaultAsync(row => row.AssetId == asset.Id && row.RevokedAt == null, cancellationToken);

    private void Revoke(AssetLabel label, ActiveSession active)
    {
        label.RevokedAt = clock.GetUtcNow();
        events.Audit(
            "asset.label_revoked", AssetReader.Subject, label.AssetId, active.UserId, new { labelId = label.Id });
    }
}
