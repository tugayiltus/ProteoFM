using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Assets;

/// <summary>
/// A step that a person writes into the history. An installation and a warranty also change the asset. A transfer, a retirement
/// and putting back into use come only from their own actions.
/// </summary>
/// <param name="EndsOn">The last day of a contract, a warranty, an insurance or a renewal.</param>
/// <param name="Amount">Needs the right to see costs at the site. It is a note for the history and no line of cost.</param>
/// <param name="VendorId">A vendor that the person may see at the site. A hidden one is refused like an unknown one.</param>
/// <param name="Version">The version of the asset.</param>
public sealed record NewAssetEvent(
    [property: JsonRequired] AssetEventKind Kind, [property: JsonRequired] DateOnly OccurredOn,
    [property: JsonRequired] int Version, DateOnly? EndsOn = null, decimal? Amount = null, string? Currency = null,
    Guid? VendorId = null, string? Reference = null, string? Note = null);

/// <param name="FacilityId">The site at that time.</param>
/// <param name="Amount">Null also when the person may not see costs at that site.</param>
/// <param name="VendorId">Null also when the person may not see vendors at that site.</param>
/// <param name="VendorName">Null also when the person may not see vendors at that site.</param>
/// <param name="Reference">Of an agreement with somebody outside: only with the right to see vendors at that site.</param>
/// <param name="Note">Of an agreement with somebody outside: only with the right to see vendors at that site.</param>
public sealed record AssetEventItem(
    Guid Id, AssetEventKind Kind, DateOnly OccurredOn, DateOnly? EndsOn, Guid FacilityId, string FacilityName,
    decimal? Amount, string? Currency, Guid? VendorId, string? VendorName, string? Reference, string? Note, Guid? TransferId,
    string? RecordedBy, DateTimeOffset RecordedAt);

/// <param name="Reason">Why it comes back.</param>
public sealed record AssetReturn([property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <summary>The history of an asset from its purchase to its retirement. Rows are only added.</summary>
public sealed class AssetLifeService(
    ProteoDbContext context, OrganizationAccess access, AssetReader reader, AssetLife life, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private static readonly DateOnly FirstDay = new(1900, 1, 1);
    private static readonly DateOnly LastDay = new(2999, 12, 31);

    public Task<Page<AssetEventItem>> ListAsync(
        ActiveSession active, Guid assetId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ViewAssets)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var facilityId = await context.Assets.Where(row => row.Id == assetId).Select(row => (Guid?)row.FacilityId)
                .SingleOrDefaultAsync(token);
            if (facilityId is not { } site || !scope.Includes(site))
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            var rows = context.AssetEvents.Where(row => row.AssetId == assetId);
            return new Page<AssetEventItem>(
                await ReadAsync(rows, grants, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<AssetEventItem> AddAsync(
        ActiveSession active, Guid assetId, NewAssetEvent step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(step);
        Validate(step);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var asset = await FindAsync(active, assetId, step.Version, token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            if (step.Amount is not null
                && AccessRules.ScopeOf(grants, Permission.ViewStockCosts)?.Includes(asset.FacilityId) != true)
            {
                throw FieldChecks.NotSupported("amount");
            }

            if (step.VendorId is { } vendorId && !await context.SeesVendorAsync(grants, vendorId, asset.FacilityId, token))
            {
                throw FieldChecks.NotSupported("vendorId");
            }

            if (step.Kind == AssetEventKind.Installation)
            {
                asset.InstalledOn = step.OccurredOn;
                asset.Version++;
            }
            else if (step.Kind == AssetEventKind.Warranty)
            {
                (asset.WarrantyStartsOn, asset.WarrantyEndsOn) = (step.OccurredOn, step.EndsOn);
                asset.Version++;
            }

            var row = new AssetEvent
            {
                Id = Guid.CreateVersion7(),
                TenantId = asset.TenantId,
                AssetId = asset.Id,
                FacilityId = asset.FacilityId,
                Kind = step.Kind,
                OccurredOn = step.OccurredOn,
                EndsOn = step.EndsOn,
                Amount = step.Amount,
                Currency = step.Currency,
                VendorId = step.VendorId,
                Reference = Clean(step.Reference),
                Note = Clean(step.Note),
                RecordedBy = active.UserId,
                RecordedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit(
                "asset.event_added", AssetReader.Subject, asset.Id, active.UserId,
                new { row.Id, Kind = row.Kind.ToString() });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await ReadAsync(context.AssetEvents.Where(known => known.Id == row.Id), grants, 0, 1, token))[0];
        }, cancellationToken);
    }

    /// <summary>Puts a retired asset back into use, at the place where it was.</summary>
    public Task<AssetDetails> ReturnAsync(
        ActiveSession active, Guid assetId, AssetReturn change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", change.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var asset = await FindAsync(active, assetId, change.Version, token);
            if (!asset.IsActive)
            {
                if (!await context.Facilities.AnyAsync(row => row.Id == asset.FacilityId && row.IsActive, token)
                    || await context.Locations.AnyAsync(row => row.Id == asset.LocationId && !row.IsActive, token)
                    || await context.Assets.AnyAsync(row => row.Id == asset.ParentId && !row.IsActive, token))
                {
                    throw new RejectedException(RejectionKind.Conflict, "asset.place_inactive");
                }

                asset.IsActive = true;
                asset.Version++;
                await life.RecordNowAsync(asset, AssetEventKind.BackInUse, active.UserId, change.Reason.Trim(), token);
                events.Audit("asset.reactivated", AssetReader.Subject, asset.Id, active.UserId);
            }

            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(asset, token);
        }, cancellationToken);
    }

    private static void Validate(NewAssetEvent step)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Enum.IsDefined(step.Kind)
            || step.Kind is AssetEventKind.Transfer or AssetEventKind.Retirement or AssetEventKind.BackInUse)
        {
            errors["kind"] = ["not_supported"];
        }

        if (step.OccurredOn < FirstDay || step.OccurredOn > LastDay)
        {
            errors["occurredOn"] = ["not_supported"];
        }

        var lasts = IsAgreement(step.Kind);
        if (step.EndsOn is { } endsOn && (!lasts || endsOn < step.OccurredOn || endsOn > LastDay))
        {
            errors["endsOn"] = ["not_supported"];
        }

        if (step.Amount is { } amount)
        {
            errors.CheckAmount("amount", amount, PurchaseMoney.Places);
            errors.CheckCurrency("currency", step.Currency ?? string.Empty);
        }
        else if (step.Currency is not null)
        {
            errors["currency"] = ["not_supported"];
        }

        errors.CheckOptionalText("reference", step.Reference, Lengths.Name);
        errors.CheckOptionalText("note", step.Note, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private async Task<Asset> FindAsync(ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        var scope = await access.LockAsync(active, Permission.ManageAssets, cancellationToken);
        var asset = await context.Assets.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (asset is null || !scope.Includes(asset.FacilityId))
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }

        if (asset.SampleSetId is not null)
        {
            throw new RejectedException(RejectionKind.Conflict, "sample.not_allowed");
        }

        PurchaseRefusals.RequireVersion(asset.Version, version);
        return asset;
    }

    private async Task<List<AssetEventItem>> ReadAsync(
        IQueryable<AssetEvent> rows, IReadOnlyCollection<AccessGrant> grants, int offset, int size,
        CancellationToken cancellationToken)
    {
        var costs = AccessRules.ScopeOf(grants, Permission.ViewStockCosts);
        var vendors = AccessRules.ScopeOf(grants, Permission.ViewVendors);
        var found = await rows.OrderByDescending(row => row.OccurredOn).ThenByDescending(row => row.RecordedAt)
            .ThenByDescending(row => row.Id).Skip(offset).Take(size)
            .Select(row => new
            {
                Step = row,
                Site = context.Facilities.Where(site => site.Id == row.FacilityId).Select(site => site.Name).First(),
                Vendor = context.Vendors.Where(vendor => vendor.Id == row.VendorId).Select(vendor => vendor.Name)
                    .FirstOrDefault(),
                Person = context.MemberProfiles.Where(profile => profile.UserId == row.RecordedBy)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
            }).AsNoTracking().ToListAsync(cancellationToken);
        return found.ConvertAll(row =>
        {
            var seesCost = costs?.Includes(row.Step.FacilityId) == true;
            var seesVendor = vendors?.Includes(row.Step.FacilityId) == true;
            var seesTerms = seesVendor || !IsAgreement(row.Step.Kind);
            return new AssetEventItem(
                row.Step.Id, row.Step.Kind, row.Step.OccurredOn, row.Step.EndsOn, row.Step.FacilityId, row.Site,
                seesCost ? row.Step.Amount : null, seesCost ? row.Step.Currency : null, seesVendor ? row.Step.VendorId : null,
                seesVendor ? row.Vendor : null, seesTerms ? row.Step.Reference : null, seesTerms ? row.Step.Note : null, row.Step.TransferId, row.Person, row.Step.RecordedAt);
        });
    }

    /// <summary>An agreement with somebody outside. It has an end, and its terms are for those who see vendors.</summary>
    private static bool IsAgreement(AssetEventKind kind) =>
        kind is AssetEventKind.Contract or AssetEventKind.Warranty or AssetEventKind.Insurance or AssetEventKind.Renewal;

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
