using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assets;

/// <param name="RevokedAt">Empty while the label is valid.</param>
public sealed record LabelItem(Guid Id, string Code, DateTimeOffset CreatedAt, DateTimeOffset? RevokedAt);

/// <summary>Where the label of an asset leads.</summary>
public sealed record LabelTarget(Guid AssetId);

/// <summary>Where a label leads.</summary>
/// <param name="Kind">What the code belongs to.</param>
/// <param name="Id">The asset or the location.</param>
/// <param name="IsActive">An inactive location still opens because of its history, but nothing new is recorded there.</param>
/// <param name="FacilityId">The site that it belongs to. Rights can differ between sites, so the client decides with it.</param>
public sealed record LabelDestination(LabelKind Kind, Guid Id, bool IsActive, Guid FacilityId);

/// <summary>Creates, revokes and reads the labels of assets and locations.</summary>
public sealed class LabelService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, LocationReader locations,
    IdempotencyGuard idempotency, EventRecorder events, IOptions<MailOptions> options, TimeProvider clock)
{
    /// <summary>Creates a label and revokes the one before, which may still be in its place or lost.</summary>
    public Task<LabelItem> CreateAsync(
        ActiveSession active, LabelKind kind, Guid targetId, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageLabels, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageLabels, token);
            var target = await FindTargetAsync(kind, scope, targetId, token);
            if (kind == LabelKind.Location && !target.IsActive)
            {
                throw new RejectedException(RejectionKind.Conflict, "label.location_inactive");
            }

            if (await FindCurrentAsync(target, token) is { } old)
            {
                Revoke(old, active);

                // The database allows one valid label, so the old one has to go before the new one comes.
                await context.SaveChangesAsync(token);
            }

            var label = CreateLabel(target, active.TenantId);
            context.Add((object)label);
            Record("label_created", label, active);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return Describe(label);
        }, cancellationToken);
    }

    /// <summary>Makes a label invalid, for example a lost one. A second time changes nothing.</summary>
    /// <param name="active">The signed-in person.</param>
    /// <param name="id">The label.</param>
    /// <param name="key">Makes a repeat harmless, or null.</param>
    /// <param name="root">The address of the organization.</param>
    /// <param name="cancellationToken">Ends the work early.</param>
    public Task<LabelItem> RevokeAsync(
        ActiveSession active, Guid id, WriteKey? key, string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageLabels, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageLabels, token);
            IPrintedLabel? found = await context.AssetLabels.SingleOrDefaultAsync(row => row.Id == id, token);
            var label = found ?? await context.LocationLabels.SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw NotFound();
            await FindTargetAsync(label.Kind, scope, label.TargetId, token);
            if (label.RevokedAt is null)
            {
                Revoke(label, active);
            }

            var collection = label.Kind == LabelKind.Asset ? "assets" : "locations";
            idempotency.Complete(key, $"{root}/{collection}/{label.TargetId}/labels/current");
            await context.SaveChangesAsync(token);
            return Describe(label);
        }, cancellationToken);
    }

    /// <returns>The valid label, or null when there is none.</returns>
    public Task<LabelItem?> ReadCurrentAsync(
        ActiveSession active, LabelKind kind, Guid targetId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, ViewingOf(kind), async (scope, token) =>
        {
            var target = await FindTargetAsync(kind, scope, targetId, token);
            return await FindCurrentAsync(target, token) is { } label ? Describe(label) : null;
        }, cancellationToken);

    /// <summary>Draws the valid label for printing.</summary>
    public Task<string> DrawCurrentAsync(
        ActiveSession active, LabelKind kind, Guid targetId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, ViewingOf(kind), async (scope, token) =>
        {
            var target = await FindTargetAsync(kind, scope, targetId, token);
            var label = await FindCurrentAsync(target, token) ?? throw NotFound();
            return LabelDrawing.Draw(options.Value.CreateLabelLink(label.Code), label.Code, target.Code);
        }, cancellationToken);

    /// <summary>
    /// Finds the asset of a code in the chosen organization. That a label was revoked is told only to people who see
    /// the asset. The code of a location is unknown here, because the answer has no other kind of target.
    /// </summary>
    public Task<LabelTarget> ResolveAssetAsync(ActiveSession active, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        return access.ExecuteAsync(
            active, Permission.ViewAssetNames,
            async (scope, token) => new LabelTarget(
                (await FindAssetAsync(scope, LabelCode.Read(code), token) ?? throw NotFound()).Id),
            cancellationToken);
    }

    /// <summary>
    /// Finds what a code leads to in the chosen organization. For a location, a revoked code, an unknown one, one of
    /// another organization and one outside of the facilities of the person get the same answer.
    /// </summary>
    public Task<LabelDestination> ResolveAsync(ActiveSession active, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        return access.ExecuteAsync(active, Permission.ViewAssetNames, async (scope, token) =>
        {
            var wanted = LabelCode.Read(code);
            if (await FindAssetAsync(scope, wanted, token) is { } asset)
            {
                return new LabelDestination(LabelKind.Asset, asset.Id, asset.IsActive, asset.FacilityId);
            }

            var label = await context.LocationLabels.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Code == wanted && row.RevokedAt == null, token) ?? throw NotFound();
            var location = await locations.FindAsync(scope, label.LocationId ?? label.FacilityId, token);
            return new LabelDestination(LabelKind.Location, location.Id, location.IsActive, location.FacilityId);
        }, cancellationToken);
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static Permission ViewingOf(LabelKind kind) =>
        kind == LabelKind.Asset ? Permission.ViewAssets : Permission.ViewLocations;

    private static LabelItem Describe(IPrintedLabel label) =>
        new(label.Id, label.Code, label.CreatedAt, label.RevokedAt);

    private async Task<Target> FindTargetAsync(
        LabelKind kind, AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        if (kind == LabelKind.Asset)
        {
            var asset = await assets.FindAsync(scope, id, cancellationToken);
            return new Target(kind, asset.Id, asset.FacilityId, asset.Code, asset.IsActive);
        }

        var location = await locations.FindAsync(scope, id, cancellationToken);
        return new Target(kind, location.Id, location.FacilityId, location.Code, location.IsActive);
    }

    private async Task<IPrintedLabel?> FindCurrentAsync(Target target, CancellationToken cancellationToken)
    {
        if (target.Kind == LabelKind.Asset)
        {
            return await context.AssetLabels.SingleOrDefaultAsync(
                row => row.AssetId == target.Id && row.RevokedAt == null, cancellationToken);
        }

        var locationId = target.LocationId;
        return await context.LocationLabels.SingleOrDefaultAsync(
            row => row.FacilityId == target.FacilityId && row.LocationId == locationId && row.RevokedAt == null,
            cancellationToken);
    }

    /// <returns>The asset, or null when no label of an asset has the code.</returns>
    private async Task<Asset?> FindAssetAsync(AccessScope scope, string? code, CancellationToken cancellationToken)
    {
        if (await context.AssetLabels.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Code == code, cancellationToken) is not { } label)
        {
            return null;
        }

        var asset = await assets.FindAsync(scope, label.AssetId, cancellationToken);
        return label.RevokedAt is null
            ? asset
            : throw new RejectedException(RejectionKind.Conflict, "label.revoked");
    }

    private IPrintedLabel CreateLabel(Target target, Guid tenantId) =>
        target.Kind == LabelKind.Asset
            ? new AssetLabel
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                AssetId = target.Id,
                Code = LabelCode.Create(),
                CreatedAt = clock.GetUtcNow(),
            }
            : new LocationLabel
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                FacilityId = target.FacilityId,
                LocationId = target.LocationId,
                Code = LabelCode.Create(),
                CreatedAt = clock.GetUtcNow(),
            };

    private void Revoke(IPrintedLabel label, ActiveSession active)
    {
        label.RevokedAt = clock.GetUtcNow();
        Record("label_revoked", label, active);
    }

    /// <summary>Writes the event to the history of the asset or the location.</summary>
    private void Record(string action, IPrintedLabel label, ActiveSession active)
    {
        var subject = label.Kind == LabelKind.Asset ? AssetReader.Subject : LocationReader.Subject;
        events.Audit($"{subject}.{action}", subject, label.TargetId, active.UserId, new { labelId = label.Id });
    }

    /// <summary>What a label is created for.</summary>
    private sealed record Target(LabelKind Kind, Guid Id, Guid FacilityId, string Code, bool IsActive)
    {
        /// <summary>Null for a facility itself.</summary>
        public Guid? LocationId => Id == FacilityId ? null : Id;
    }
}
