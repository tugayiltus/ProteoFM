using System.Linq.Expressions;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assets;

/// <param name="ToFacilityId">The new site.</param>
public sealed record NewAssetTransfer(
    [property: JsonRequired] Guid AssetId, [property: JsonRequired] Guid ToFacilityId,
    [property: JsonRequired] string Reason);

/// <param name="FacilityId">The site that accepts. The person needs the right to manage assets there.</param>
/// <param name="ToLocationId">The place at the new site. Only the new site gives it.</param>
/// <param name="SerialChoice">Needed when another asset of the new site has the same serial number.</param>
/// <param name="NewSerialNumber">Only with <c>Replace</c>.</param>
public sealed record TransferAcceptance(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] int Version, Guid? ToLocationId = null,
    SerialChoice? SerialChoice = null, string? NewSerialNumber = null);

public sealed record TransferClosing([property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <param name="OpenWork">
/// Open work at the old site that the person may see. It stays there with its bookings and reserved parts.
/// </param>
public sealed record AssetTransferItem(
    Guid Id, Guid AssetId, string AssetCode, string AssetName, string? SerialNumber, Guid FromFacilityId,
    string FromFacilityName, Guid ToFacilityId, string ToFacilityName, Guid? ToLocationId, AssetTransferStatus Status,
    string Reason, string? RequestedBy, DateTimeOffset RequestedAt, string? FromAcceptedBy, DateTimeOffset? FromAcceptedAt,
    string? ToAcceptedBy, DateTimeOffset? ToAcceptedAt, SerialChoice? SerialChoice, string? ClosedBy,
    DateTimeOffset? ClosedAt, string? CloseReason, int OpenWork, int Version);

/// <summary>
/// Moves an asset to another site after one person of each site accepted. Cost, work, stock and readings of the time before stay
/// with the old site (ADR-0068).
/// </summary>
public sealed class AssetTransferService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders, AssetLife life, PersonDirectory people,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const string Open = "asset_transfer.open";

    public Task<Page<AssetTransferItem>> ListAsync(
        ActiveSession active, Guid? assetId, Guid? facilityId, AssetTransferStatus? status, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = Visible(grants).Where(row => (assetId == null || row.AssetId == assetId)
                && (facilityId == null || row.FromFacilityId == facilityId || row.ToFacilityId == facilityId)
                && (status == null || row.Status == status));
            return new Page<AssetTransferItem>(
                await ReadAsync(rows, grants, active.UserId, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<AssetTransferItem> FindAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
            (await ReadAsync(Visible(grants).Where(row => row.Id == id), grants, active.UserId, 0, 1, token))
                .SingleOrDefault() ?? throw NotFound(), cancellationToken);
    }

    /// <summary>Asks for a move. The request itself accepts nothing.</summary>
    public Task<AssetTransferItem> RequestAsync(
        ActiveSession active, NewAssetTransfer request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        CheckReason(request.Reason);
        return WriteAsync(active, key, collection, Open, async (scope, token) =>
        {
            var asset = await context.Assets.AsNoTracking().SingleOrDefaultAsync(row => row.Id == request.AssetId, token);
            if (asset is null || !scope.Includes(asset.FacilityId))
            {
                throw FieldChecks.NotSupported("assetId");
            }

            if (asset.SampleSetId is not null)
            {
                throw Conflict("sample.not_allowed");
            }

            RequireActive(asset);
            if (request.ToFacilityId == asset.FacilityId || !await context.Facilities.AnyAsync(
                row => row.Id == request.ToFacilityId && row.IsActive && row.SampleSetId == null, token))
            {
                throw FieldChecks.NotSupported("toFacilityId");
            }

            if (await context.AssetTransfers.AnyAsync(row => row.AssetId == asset.Id && row.ClosedAt == null, token))
            {
                throw Conflict(Open);
            }

            var transfer = new AssetTransfer
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = asset.Id,
                FromFacilityId = asset.FacilityId,
                ToFacilityId = request.ToFacilityId,
                Reason = request.Reason.Trim(),
                RequestedBy = active.UserId,
                RequestedAt = clock.GetUtcNow(),
            };
            context.Add(transfer);
            Audit("requested", transfer, active.UserId);
            return transfer;
        }, cancellationToken);
    }

    /// <summary>Accepts for one site. The second acceptance moves the asset.</summary>
    public Task<AssetTransferItem> AcceptAsync(
        ActiveSession active, Guid id, TransferAcceptance acceptance, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(acceptance);
        Validate(acceptance);
        return WriteAsync(active, key, collection, "version.conflict", async (scope, token) =>
        {
            var transfer = await FindOpenAsync(scope, id, acceptance.Version, token);
            var isNewSite = acceptance.FacilityId == transfer.ToFacilityId;
            if (!isNewSite && acceptance.FacilityId != transfer.FromFacilityId)
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            if (!scope.Includes(acceptance.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            if ((isNewSite ? transfer.ToAcceptedBy : transfer.FromAcceptedBy) is not null)
            {
                throw Conflict("asset_transfer.already_accepted");
            }

            if ((isNewSite ? transfer.FromAcceptedBy : transfer.ToAcceptedBy) == active.UserId)
            {
                throw Conflict("asset_transfer.second_person");
            }

            var asset = await context.Assets.AsNoTracking().SingleAsync(row => row.Id == transfer.AssetId, token);
            RequireActive(asset);
            if (isNewSite)
            {
                await AcceptAtNewSiteAsync(transfer, asset, acceptance, token);
                (transfer.ToAcceptedBy, transfer.ToAcceptedAt) = (active.UserId, clock.GetUtcNow());
            }
            else
            {
                await AcceptAtOldSiteAsync(transfer, asset, acceptance, token);
                (transfer.FromAcceptedBy, transfer.FromAcceptedAt) = (active.UserId, clock.GetUtcNow());
            }

            transfer.Version++;
            Audit("accepted", transfer, active.UserId);
            if (transfer is { FromAcceptedBy: not null, ToAcceptedBy: not null })
            {
                await MoveAsync(transfer, asset, active.UserId, token);
            }

            return transfer;
        }, cancellationToken);
    }

    /// <summary>One of the two sites says no.</summary>
    public Task<AssetTransferItem> RefuseAsync(
        ActiveSession active, Guid id, TransferClosing closing, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        CloseAsync(active, id, closing, AssetTransferStatus.Refused, key, collection, cancellationToken);

    /// <summary>The old site does not want to give the asset away any more.</summary>
    public Task<AssetTransferItem> CancelAsync(
        ActiveSession active, Guid id, TransferClosing closing, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        CloseAsync(active, id, closing, AssetTransferStatus.Cancelled, key, collection, cancellationToken);

    private Task<AssetTransferItem> CloseAsync(
        ActiveSession active, Guid id, TransferClosing closing, AssetTransferStatus status, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(closing);
        CheckReason(closing.Reason);
        return WriteAsync(active, key, collection, "version.conflict", async (scope, token) =>
        {
            var transfer = await FindOpenAsync(scope, id, closing.Version, token);
            if (status == AssetTransferStatus.Cancelled && !scope.Includes(transfer.FromFacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            transfer.Status = status;
            (transfer.ClosedBy, transfer.ClosedAt) = (active.UserId, clock.GetUtcNow());
            transfer.CloseReason = closing.Reason.Trim();
            transfer.Version++;
            Audit(status == AssetTransferStatus.Refused ? "refused" : "cancelled", transfer, active.UserId);
            return transfer;
        }, cancellationToken);
    }

    private async Task AcceptAtNewSiteAsync(
        AssetTransfer transfer, Asset asset, TransferAcceptance acceptance, CancellationToken cancellationToken)
    {
        if (acceptance.ToLocationId is { } locationId && !await context.Locations.AnyAsync(
            row => row.Id == locationId && row.FacilityId == transfer.ToFacilityId && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("toLocationId");
        }

        transfer.ToLocationId = acceptance.ToLocationId;
        Choose(transfer, acceptance);
        await RequireFreeSerialAsync(transfer, asset, cancellationToken);
    }

    /// <summary>
    /// The new site gives the place and decides about the serial number. Only when its decision no longer fits, because the
    /// number was taken there since, the person who completes the move decides again.
    /// </summary>
    private async Task AcceptAtOldSiteAsync(
        AssetTransfer transfer, Asset asset, TransferAcceptance acceptance, CancellationToken cancellationToken)
    {
        if (acceptance.ToLocationId is not null)
        {
            throw FieldChecks.NotSupported("toLocationId");
        }

        if (acceptance.SerialChoice is null)
        {
            return;
        }

        if (transfer.ToAcceptedBy is null || !await IsSerialTakenAsync(transfer, asset, cancellationToken))
        {
            throw FieldChecks.NotSupported("serialChoice");
        }

        Choose(transfer, acceptance);
    }

    private static void Choose(AssetTransfer transfer, TransferAcceptance acceptance) =>
        (transfer.SerialChoice, transfer.NewSerialNumber) = (acceptance.SerialChoice, acceptance.NewSerialNumber?.Trim());

    private static string? SerialAfterMove(AssetTransfer transfer, Asset asset) => transfer.SerialChoice switch
    {
        SerialChoice.Replace => transfer.NewSerialNumber,
        SerialChoice.Clear => null,
        _ => asset.SerialNumber,
    };

    /// <summary>Whoever chose to keep the number knows that two assets have it.</summary>
    private async Task<bool> IsSerialTakenAsync(AssetTransfer transfer, Asset asset, CancellationToken cancellationToken) =>
        transfer.SerialChoice != SerialChoice.Keep && SerialAfterMove(transfer, asset) is { } serial
        && await context.Assets.AnyAsync(
            row => row.FacilityId == transfer.ToFacilityId && row.SerialNumber == serial, cancellationToken);

    private async Task RequireFreeSerialAsync(AssetTransfer transfer, Asset asset, CancellationToken cancellationToken)
    {
        if (await IsSerialTakenAsync(transfer, asset, cancellationToken))
        {
            throw Conflict("asset_transfer.serial_clash");
        }
    }

    private async Task MoveAsync(AssetTransfer transfer, Asset asset, Guid userId, CancellationToken cancellationToken)
    {
        await CheckNothingRunsAsync(asset, cancellationToken);
        if (!await context.Facilities.AnyAsync(row => row.Id == transfer.ToFacilityId && row.IsActive, cancellationToken)
            || (transfer.ToLocationId is { } locationId && !await context.Locations.AnyAsync(
                row => row.Id == locationId && row.IsActive, cancellationToken)))
        {
            throw Conflict("asset.place_inactive");
        }

        // The new site may have got an asset with this number after it accepted.
        await RequireFreeSerialAsync(transfer, asset, cancellationToken);
        var responsible = await KeepAsync(asset.ResponsibleId, transfer.ToFacilityId, cancellationToken);
        var maintainer = await KeepAsync(asset.MaintainerId, transfer.ToFacilityId, cancellationToken);
        var inspector = await KeepAsync(asset.InspectorId, transfer.ToFacilityId, cancellationToken);
        var serial = SerialAfterMove(transfer, asset);

        // The measured point belongs to the old place.
        await context.PlaceCenters.Where(row => row.AssetId == asset.Id).ExecuteDeleteAsync(cancellationToken);

        // A vendor that does not cover the new site cannot stay linked. The next change of its card would fail otherwise.
        await context.VendorAssets.Where(link => link.AssetId == asset.Id && !context.VendorSites.Any(
                site => site.VendorId == link.VendorId && site.FacilityId == transfer.ToFacilityId))
            .ExecuteDeleteAsync(cancellationToken);

        // The site is part of a key, so the row changes in the database and is read again for the history.
        var moved = await context.Assets.Where(row => row.Id == asset.Id && row.Version == asset.Version)
            .ExecuteUpdateAsync(
                row => row.SetProperty(known => known.FacilityId, transfer.ToFacilityId)
                    .SetProperty(known => known.LocationId, transfer.ToLocationId)
                    .SetProperty(known => known.ParentId, (Guid?)null)
                    .SetProperty(known => known.SerialNumber, serial)
                    .SetProperty(known => known.ResponsibleId, responsible)
                    .SetProperty(known => known.MaintainerId, maintainer)
                    .SetProperty(known => known.InspectorId, inspector)
                    .SetProperty(known => known.Version, known => known.Version + 1), cancellationToken);
        if (moved != 1)
        {
            throw Conflict("version.conflict");
        }

        var present = await context.Assets.AsNoTracking().SingleAsync(row => row.Id == asset.Id, cancellationToken);
        await life.RecordNowAsync(
            present, AssetEventKind.Transfer, userId, transfer.Reason, cancellationToken, transfer.Id);
        transfer.Status = AssetTransferStatus.Completed;
        (transfer.ClosedBy, transfer.ClosedAt) = (userId, clock.GetUtcNow());
        events.Audit(
            "asset.moved", AssetReader.Subject, asset.Id, userId,
            new { transfer.FromFacilityId, transfer.ToFacilityId, TransferId = transfer.Id });
    }

    /// <summary>What would go on by itself at the wrong site has to end first. Nothing is stopped silently.</summary>
    private async Task CheckNothingRunsAsync(Asset asset, CancellationToken cancellationToken)
    {
        if (await context.Assets.AnyAsync(row => row.ParentId == asset.Id, cancellationToken))
        {
            throw Conflict("asset_transfer.has_parts");
        }

        if (await context.MaintenancePlans.AnyAsync(
                row => row.AssetId == asset.Id && row.NextAt != null, cancellationToken)
            || await context.Meters.AnyAsync(row => row.AssetId == asset.Id && row.IsActive, cancellationToken)
            || await context.Downtimes.AnyAsync(row => row.AssetId == asset.Id && row.EndedAt == null, cancellationToken)
            || await context.InspectionPrograms.AnyAsync(
                row => row.IsActive && context.InspectionProgramCheckpoints.Any(
                    point => point.ProgramId == row.Id && point.AssetId == asset.Id), cancellationToken))
        {
            throw Conflict("asset_transfer.still_running");
        }
    }

    /// <summary>A person stays on the card only when they also work at the new site.</summary>
    private async Task<Guid?> KeepAsync(Guid? membershipId, Guid facilityId, CancellationToken cancellationToken) =>
        membershipId is { } id && await people.WorkInAsync([id], facilityId, cancellationToken) ? id : null;

    private async Task<AssetTransfer> FindOpenAsync(
        AccessScope scope, Guid id, int version, CancellationToken cancellationToken)
    {
        var transfer = await context.AssetTransfers.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (transfer is null || !(scope.Includes(transfer.FromFacilityId) || scope.Includes(transfer.ToFacilityId)))
        {
            throw NotFound();
        }

        PurchaseRefusals.RequireVersion(transfer.Version, version);
        return transfer.Status == AssetTransferStatus.Requested ? transfer : throw Conflict("asset_transfer.closed");
    }

    private Task<AssetTransferItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, string conflict,
        Func<AccessScope, CancellationToken, Task<AssetTransfer>> change, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageAssets, token);
            var transfer = await change(scope, token);
            idempotency.Complete(key, $"{collection}/{transfer.Id}");
            await context.SaveOrRejectAsync(conflict, token);
            var rows = context.AssetTransfers.Where(row => row.Id == transfer.Id);
            return (await ReadAsync(
                rows, await context.ReadGrantsAsync(active.UserId, token), active.UserId, 0, 1, token))[0];
        }, cancellationToken);

    /// <summary>Both sites see the transfer, and with it the name and the numbers of the asset that comes to them.</summary>
    private IQueryable<AssetTransfer> Visible(IReadOnlyCollection<AccessGrant> grants)
    {
        var scope = AccessRules.ScopeOf(grants, Permission.ViewAssets)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        var everywhere = scope.IsWholeOrganization;
        var sites = (scope.FacilityIds ?? []).ToArray();
        Expression<Func<AssetTransfer, bool>> reached =
            row => everywhere || sites.Contains(row.FromFacilityId) || sites.Contains(row.ToFacilityId);
        return context.AssetTransfers.Where(reached);
    }

    private async Task<List<AssetTransferItem>> ReadAsync(
        IQueryable<AssetTransfer> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId, int offset, int size,
        CancellationToken cancellationToken)
    {
        var works = workOrders.VisibleOrNone(grants, userId)
            .Where(work => work.Status != WorkOrderStatus.Closed && work.Status != WorkOrderStatus.Cancelled
                && work.Status != WorkOrderStatus.Rejected);
        var found = await rows.OrderByDescending(row => row.RequestedAt).ThenByDescending(row => row.Id)
            .Skip(offset).Take(size)
            .Select(row => new
            {
                Transfer = row,
                Asset = context.Assets.Where(asset => asset.Id == row.AssetId)
                    .Select(asset => new { asset.Code, asset.Name, asset.SerialNumber }).First(),
                From = context.Facilities.Where(site => site.Id == row.FromFacilityId).Select(site => site.Name).First(),
                To = context.Facilities.Where(site => site.Id == row.ToFacilityId).Select(site => site.Name).First(),
                OpenWork = works.Count(work => work.AssetId == row.AssetId && work.FacilityId == row.FromFacilityId),
            }).AsNoTracking().ToListAsync(cancellationToken);
        var userIds = found.SelectMany(row => new[]
        {
            row.Transfer.RequestedBy, row.Transfer.FromAcceptedBy, row.Transfer.ToAcceptedBy, row.Transfer.ClosedBy,
        }).OfType<Guid>().Distinct().ToArray();
        var names = await context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        return found.ConvertAll(row => new AssetTransferItem(
            row.Transfer.Id, row.Transfer.AssetId, row.Asset.Code, row.Asset.Name, row.Asset.SerialNumber,
            row.Transfer.FromFacilityId, row.From, row.Transfer.ToFacilityId, row.To, row.Transfer.ToLocationId,
            row.Transfer.Status, row.Transfer.Reason, NameOf(row.Transfer.RequestedBy), row.Transfer.RequestedAt,
            NameOf(row.Transfer.FromAcceptedBy), row.Transfer.FromAcceptedAt, NameOf(row.Transfer.ToAcceptedBy),
            row.Transfer.ToAcceptedAt, row.Transfer.SerialChoice, NameOf(row.Transfer.ClosedBy), row.Transfer.ClosedAt,
            row.Transfer.CloseReason, row.OpenWork, row.Transfer.Version));

        string? NameOf(Guid? id) => id is { } known ? names.GetValueOrDefault(known) : null;
    }

    private void Audit(string step, AssetTransfer transfer, Guid userId) =>
        events.Audit($"asset_transfer.{step}", AssetTransfer.Subject, transfer.Id, userId, new { transfer.AssetId });

    private static void Validate(TransferAcceptance acceptance)
    {
        var errors = new Dictionary<string, string[]>();
        if (acceptance.SerialChoice is { } choice && !Enum.IsDefined(choice))
        {
            errors["serialChoice"] = ["not_supported"];
        }

        if (acceptance.SerialChoice == SerialChoice.Replace)
        {
            errors.CheckText("newSerialNumber", acceptance.NewSerialNumber!, Lengths.Name);
        }
        else if (acceptance.NewSerialNumber is not null)
        {
            errors["newSerialNumber"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static void CheckReason(string reason)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private static void RequireActive(Asset asset)
    {
        if (!asset.IsActive)
        {
            throw Conflict("asset.inactive");
        }
    }

    private static RejectedException Conflict(string code) => new(RejectionKind.Conflict, code);

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");
}
