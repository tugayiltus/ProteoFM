using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Images;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Files;

/// <summary>A file on its way in. The type is what the sender claims.</summary>
public sealed record Upload(string? Name, string? ContentType, Stream Content);

/// <param name="ScanState">The content and the preview are given only when it is clean.</param>
public sealed record FileItem(
    Guid Id, string Name, string ContentType, long Size, bool HasThumbnail, string? CreatedByName,
    DateTimeOffset CreatedAt, FileScanState ScanState);

/// <summary>What a person downloads. The receiver closes the stream.</summary>
public sealed record FileContent(Stream Content, string ContentType, string Name);

/// <summary>Keeps the photos and documents of assets and locations, the photos of requests, the evidence of work and the logo of the organization.</summary>
public sealed class FileService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, LocationReader locations,
    WorkOrderReader workOrders, IObjectStorage storage, ImageServiceClient images, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    public const string DeletedEvent = "file.deleted";
    internal const string ThumbnailEnding = "-thumbnail";
    public const int LargestSize = 20 * 1024 * 1024;
    private const int LongestName = 200;
    private const int MostRequestPhotos = 10;
    private const int MostWorkFiles = 100;
    internal const string Pdf = "application/pdf";
    private const string LogoSubject = "organization";
    private static readonly byte[] PdfStart = "%PDF-"u8.ToArray();

    // The first ending is added to a name that has none of them. A file never gets the ending of another type.
    private static readonly Dictionary<string, string[]> Endings = new()
    {
        ["image/jpeg"] = [".jpg", ".jpeg"],
        ["image/png"] = [".png"],
        ["image/webp"] = [".webp"],
        [Pdf] = [".pdf"],
    };

    public Task<Page<FileItem>> ListForAssetAsync(
        ActiveSession active, Guid assetId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            return await PageAsync(context.Files.Where(row => row.AssetId == asset.Id), page, token);
        }, cancellationToken);
    }

    public async Task<FileItem> AddToAssetAsync(
        ActiveSession active, Guid assetId, Upload upload, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);

        // Nobody makes the server read and decode a file without the right to add it.
        await access.ExecuteAsync(
            active, Permission.ManageAssets, (scope, token) => assets.FindAsync(scope, assetId, token),
            cancellationToken);
        return await StoreAsync(active, FileOwner.OfAsset(assetId), upload, (file, token) => access.ExecuteAsync(
            active, Permission.ManageAssets, async (scope, inner) =>
            {
                await idempotency.EnterAsync(key, inner);
                await assets.FindAsync(scope, assetId, inner);
                context.Add(file);
                events.Audit("asset.file_added", AssetReader.Subject, assetId, active.UserId, new { fileId = file.Id });
                idempotency.Complete(key, collection);
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(file, inner);
            }, token), cancellationToken);
    }

    /// <summary>The files of a location itself, without those of the locations below it.</summary>
    public Task<Page<FileItem>> ListForLocationAsync(
        ActiveSession active, Guid locationId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewLocations, async (scope, token) =>
        {
            var node = await locations.FindAsync(scope, locationId, token);
            return await PageAsync(
                context.Files.Where(row => row.LocationId == node.Id || row.OwnerFacilityId == node.Id), page, token);
        }, cancellationToken);
    }

    public async Task<FileItem> AddToLocationAsync(
        ActiveSession active, Guid locationId, Upload upload, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        var node = await access.ExecuteAsync(
            active, Permission.ManageLocations, (scope, token) => locations.FindAsync(scope, locationId, token),
            cancellationToken);
        return await StoreAsync(
            active, node.Kind == LocationKind.Facility ? FileOwner.OfFacility(node.Id) : FileOwner.OfLocation(node.Id),
            upload, (file, token) => access.ExecuteAsync(
                active, Permission.ManageLocations, async (scope, inner) =>
                {
                    await idempotency.EnterAsync(key, inner);
                    await locations.FindAsync(scope, locationId, inner);
                    context.Add(file);
                    events.Audit(
                        "location.file_added", LocationReader.Subject, locationId, active.UserId, new { fileId = file.Id });
                    idempotency.Complete(key, collection);
                    await context.SaveChangesAsync(inner);
                    return await DescribeAsync(file, inner);
                }, token), cancellationToken);
    }

    /// <summary>Adds a photo to a request of the person, as long as nobody has decided about it.</summary>
    public async Task<FileItem> AddToRequestAsync(
        ActiveSession active, Guid requestId, Upload upload, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(active, Permission.CreateRequests, async (_, token) =>
        {
            await context.FindForPhotoAsync(active.UserId, requestId, token);
            CheckType(upload, FilePurpose.Request);
            await RequireRoomForPhotoAsync(requestId, key, token);
            return true;
        }, cancellationToken);
        return await StoreAsync(active, FileOwner.OfRequest(requestId), upload, (file, token) => access.ExecuteAsync(
            active, Permission.CreateRequests, async (_, inner) =>
            {
                await idempotency.EnterAsync(key, inner);
                await context.LockWorkOrderAsync(requestId, inner);
                await context.FindForPhotoAsync(active.UserId, requestId, inner);
                await RequireRoomForPhotoAsync(requestId, key, inner);
                context.Add(file);
                events.Audit(
                    "request.photo_added", WorkOrder.Subject, requestId, active.UserId, new { fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(file, inner);
            }, token), cancellationToken);
    }

    /// <summary>The files that were added to the work itself. The photos of the request are not among them.</summary>
    public Task<Page<FileItem>> ListForWorkAsync(
        ActiveSession active, Guid workOrderId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            RequireWorkAccess(grants);
            var work = await workOrders.FindAsync(grants, active.UserId, workOrderId, token);
            return await PageAsync(
                context.Files.Where(row => row.WorkOrderId == work.Id && row.Purpose == FilePurpose.Work), page, token);
        }, cancellationToken);
    }

    /// <summary>Adds a file to work: by the assigned technician as evidence, or by a planner to explain it.</summary>
    public async Task<FileItem> AddToWorkAsync(
        ActiveSession active, Guid workOrderId, Upload upload, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await FindForFileAsync(active, grants, workOrderId, token);
            CheckType(upload, FilePurpose.Work);
            await RequireRoomForWorkFileAsync(workOrderId, key, token);
            return true;
        }, cancellationToken);
        return await StoreAsync(active, FileOwner.OfWork(workOrderId), upload, (file, token) =>
            access.ExecuteForMemberAsync(active, async (grants, inner) =>
            {
                await idempotency.EnterAsync(key, inner);
                await context.LockWorkOrderAsync(workOrderId, inner);
                await FindForFileAsync(active, grants, workOrderId, inner);
                await RequireRoomForWorkFileAsync(workOrderId, key, inner);
                context.Add(file);
                events.Audit(
                    "work_order.file_added", WorkOrder.Subject, workOrderId, active.UserId, new { fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(file, inner);
            }, token), cancellationToken);
    }

    /// <summary>Replaces the logo of the organization. The one before is deleted.</summary>
    public async Task<FileItem> SetLogoAsync(
        ActiveSession active, Upload upload, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(
            active, Permission.ManageOrgSettings, _ => Task.FromResult(true), cancellationToken);
        return await StoreAsync(active, new FileOwner(FilePurpose.Logo), upload, (file, token) => access.ExecuteAsync(
            active, Permission.ManageOrgSettings, async inner =>
            {
                await idempotency.EnterAsync(key, inner);

                // Two logos at once would both see no logo before them.
                await access.LockAsync(active, Permission.ManageOrgSettings, inner);
                if (await context.Files.SingleOrDefaultAsync(row => row.Purpose == FilePurpose.Logo, inner) is { } old)
                {
                    Remove(old);
                    await context.SaveChangesAsync(inner);
                }

                context.Add(file);
                events.Audit(
                    "organization.logo_changed", LogoSubject, active.TenantId, active.UserId, new { fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(file, inner);
            }, token), cancellationToken);
    }

    public async Task<FileContent> OpenAsync(
        ActiveSession active, Guid id, bool isThumbnail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var file = await access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var found = await context.Files.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token);
            return found switch
            {
                { Purpose: FilePurpose.Request or FilePurpose.Work } =>
                    await CheckWorkAsync(found, grants, active.UserId, token),
                { Purpose: FilePurpose.Location } => await CheckLocationAsync(
                    found, AccessRules.ScopeOf(grants, Permission.ViewLocations) ?? throw Forbidden(), token),
                _ => await FindOfAssetAsync(
                    AccessRules.ScopeOf(grants, Permission.ViewAssets) ?? throw Forbidden(), id, token),
            };
        }, cancellationToken);
        return isThumbnail && file.ContentType == Pdf
            ? throw NotFound()
            : await OpenAsync(file, isThumbnail, cancellationToken);
    }

    /// <summary>Every member sees the logo. It comes in a size for the screen.</summary>
    public async Task<FileContent> OpenLogoAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        var file = await access.ExecuteForMemberAsync(
            active,
            async (_, token) => await context.Files.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Purpose == FilePurpose.Logo, token) ?? throw NotFound(),
            cancellationToken);
        return await OpenAsync(file, isThumbnail: true, cancellationToken);
    }

    /// <summary>Deletes the record now. The worker deletes the content, so an outage of the store loses nothing.</summary>
    public Task<bool> DeleteAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.LockTenantAsync(active.TenantId, token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            var file = await context.Files.SingleOrDefaultAsync(row => row.Id == id, token) ?? throw NotFound();
            if (file.AssetId is { } assetId)
            {
                await FindOfAssetAsync(AccessRules.ScopeOf(grants, Permission.ViewAssets) ?? throw NotFound(), id, token);
                await assets.FindAsync(
                    AccessRules.ScopeOf(grants, Permission.ManageAssets) ?? throw Forbidden(), assetId, token);
                events.Audit("asset.file_deleted", AssetReader.Subject, assetId, active.UserId, new { fileId = id });
            }
            else if (file.Purpose == FilePurpose.Location)
            {
                await CheckLocationAsync(
                    file, AccessRules.ScopeOf(grants, Permission.ViewLocations) ?? throw NotFound(), token);
                await CheckLocationAsync(
                    file, AccessRules.ScopeOf(grants, Permission.ManageLocations) ?? throw Forbidden(), token);
                events.Audit(
                    "location.file_deleted", LocationReader.Subject, PlaceOf(file), active.UserId, new { fileId = id });
            }
            else if (file.Purpose is FilePurpose.Request or FilePurpose.Work)
            {
                // It belongs to what the planner decides about.
                throw NotFound();
            }
            else
            {
                if (!AccessRules.IsAllowed(grants, Permission.ManageOrgSettings, facilityId: null))
                {
                    throw Forbidden();
                }

                events.Audit("organization.logo_deleted", LogoSubject, active.TenantId, active.UserId);
            }

            Remove(file);
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    internal static string KeyOf(Guid tenantId, Guid fileId) => $"{tenantId}/{fileId}";

    internal static string ThumbnailKeyOf(Guid tenantId, Guid fileId) => KeyOf(tenantId, fileId) + ThumbnailEnding;

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>Runs before the image is decoded, and again under the lock of the request.</summary>
    private async Task RequireRoomForPhotoAsync(Guid requestId, WriteKey? key, CancellationToken cancellationToken)
    {
        if (await context.Files.CountAsync(row => row.WorkOrderId == requestId, cancellationToken) >= MostRequestPhotos)
        {
            // Whoever repeats the upload of the last photo hears that it is there, and not that there is no room.
            await idempotency.EnterAsync(key, cancellationToken);
            throw new RejectedException(RejectionKind.Conflict, "request.too_many_photos");
        }
    }

    /// <summary>Runs before the image is decoded, and again under the lock of the work.</summary>
    private async Task RequireRoomForWorkFileAsync(
        Guid workOrderId, WriteKey? key, CancellationToken cancellationToken)
    {
        if (await context.Files.CountAsync(
            row => row.WorkOrderId == workOrderId && row.Purpose == FilePurpose.Work, cancellationToken) >= MostWorkFiles)
        {
            await idempotency.EnterAsync(key, cancellationToken);
            throw new RejectedException(RejectionKind.Conflict, "work_order.too_many_files");
        }
    }

    /// <summary>A file of a wrong type is refused for that, also when there is no room for another one.</summary>
    private static string CheckType(Upload upload, FilePurpose purpose)
    {
        var contentType = upload.ContentType ?? string.Empty;
        return Endings.ContainsKey(contentType)
            && (contentType != Pdf || purpose is FilePurpose.Asset or FilePurpose.Work or FilePurpose.Location)
            ? contentType
            : throw WrongType();
    }

    private static string CheckName(string? name, string contentType)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, LongestName);
        RejectedException.ThrowIfAny(errors);

        // Marks that change the reading direction can make "gpj.exe" look like "exe.jpg".
        var trimmed = name!.Trim();
        if (trimmed.Any(letter => char.IsControl(letter) || letter is '/' or '\\'
            || char.GetUnicodeCategory(letter) == UnicodeCategory.Format))
        {
            throw FieldChecks.NotSupported("name");
        }

        var endings = Endings[contentType];
        return endings.Any(ending => trimmed.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            ? trimmed
            : trimmed + endings[0];
    }

    private static async Task<byte[]> ReadAsync(Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int count;
        while ((count = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + count > LargestSize)
            {
                throw new RejectedException(RejectionKind.TooLarge, "file.too_large");
            }

            buffer.Write(chunk, 0, count);
        }

        return buffer.ToArray();
    }

    private async Task<FileItem> StoreAsync(
        ActiveSession active, FileOwner owner, Upload upload,
        Func<StoredFile, CancellationToken, Task<FileItem>> save, CancellationToken cancellationToken)
    {
        var contentType = CheckType(upload, owner.Purpose);
        var name = CheckName(upload.Name, contentType);
        var content = await ReadAsync(upload.Content, cancellationToken);
        byte[]? thumbnail = null;
        if (contentType != Pdf)
        {
            (content, thumbnail) = await images.PrepareAsync(active.TenantId, content, contentType, cancellationToken);
        }
        else if (!content.AsSpan().StartsWith(PdfStart))
        {
            throw WrongType();
        }

        var now = clock.GetUtcNow();
        var file = new StoredFile
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            Purpose = owner.Purpose,
            AssetId = owner.AssetId,
            WorkOrderId = owner.WorkOrderId,
            LocationId = owner.LocationId,
            OwnerFacilityId = owner.FacilityId,
            Name = name,
            ContentType = contentType,
            Size = content.Length,
            PreviewSize = thumbnail?.Length,
            CreatedBy = active.UserId,
            CreatedAt = now,
            ScanState = FileScanState.Waiting,
            ActionDueAt = now,
        };

        // The content goes first: a record without content would be a broken file, content without a record is only
        // waste. No transaction is open meanwhile. After any other error than a refusal the record may exist, so
        // the content stays.
        try
        {
            await storage.PutAsync(KeyOf(file.TenantId, file.Id), content, contentType, cancellationToken);
            if (thumbnail is not null)
            {
                await storage.PutAsync(
                    ThumbnailKeyOf(file.TenantId, file.Id), thumbnail, ImageProtocol.PreviewType, cancellationToken);
            }

            return await save(file, cancellationToken);
        }
        catch (RejectedException)
        {
            await DiscardAsync(file);
            throw;
        }
    }

    private async Task DiscardAsync(StoredFile file)
    {
        try
        {
            await storage.DeleteAsync(KeyOf(file.TenantId, file.Id), CancellationToken.None);
            await storage.DeleteAsync(ThumbnailKeyOf(file.TenantId, file.Id), CancellationToken.None);
        }
        catch (RejectedException)
        {
            // The store has logged its outage. The first error is the one that the person has to see.
        }
    }

    /// <summary>The only way to the content for a person. It opens nothing but what the scanner has passed.</summary>
    private async Task<FileContent> OpenAsync(StoredFile file, bool isThumbnail, CancellationToken cancellationToken)
    {
        if (file.ScanState != FileScanState.Clean)
        {
            throw NotOpen(file.ScanState);
        }

        var key = isThumbnail ? ThumbnailKeyOf(file.TenantId, file.Id) : KeyOf(file.TenantId, file.Id);
        var content = await storage.OpenAsync(key, cancellationToken) ?? throw NotFound();
        return isThumbnail
            ? new FileContent(content, ImageProtocol.PreviewType, $"{file.Id}.webp")
            : new FileContent(content, file.ContentType, file.Name);
    }

    private async Task<StoredFile> FindOfAssetAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var file = await context.Files.SingleOrDefaultAsync(
            row => row.Id == id && row.AssetId != null, cancellationToken) ?? throw NotFound();
        await assets.FindAsync(scope, file.AssetId!.Value, cancellationToken);
        return file;
    }

    private async Task<StoredFile> CheckLocationAsync(
        StoredFile file, AccessScope scope, CancellationToken cancellationToken)
    {
        await locations.FindAsync(scope, PlaceOf(file), cancellationToken);
        return file;
    }

    /// <summary>The location of a file with this purpose. The database has exactly one of the two.</summary>
    private static Guid PlaceOf(StoredFile file) => (file.LocationId ?? file.OwnerFacilityId)!.Value;

    private static void RequireWorkAccess(IReadOnlyCollection<Grant> grants)
    {
        if (AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is null)
        {
            throw Forbidden();
        }
    }

    private async Task<WorkOrder> FindForFileAsync(
        ActiveSession active, IReadOnlyCollection<Grant> grants, Guid workOrderId, CancellationToken cancellationToken)
    {
        RequireWorkAccess(grants);

        // Not tracked: the check runs again after the upload, and has to see the state of that moment.
        var work = await workOrders.Visible(grants, active.UserId).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == workOrderId, cancellationToken) ?? throw NotFound();
        if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId)
            && !await workOrders.IsWorkerAsync(work, grants, active.UserId, cancellationToken))
        {
            throw Forbidden();
        }

        return WorkOrderRules.Allows(work.Status, WorkOrderAction.AddFile)
            ? work
            : throw WorkOrderRefusals.WrongStatus();
    }

    private async Task<Page<FileItem>> PageAsync(
        IQueryable<StoredFile> rows, PageRequest page, CancellationToken cancellationToken)
    {
        var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Skip(page.Offset).Take(page.Size)
            .Select(row => new FileItem(
                row.Id, row.Name, row.ContentType, row.Size, row.ContentType != Pdf,
                context.MemberProfiles.Where(profile => profile.UserId == row.CreatedBy)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
                row.CreatedAt, row.ScanState))
            .ToListAsync(cancellationToken);
        return new Page<FileItem>(found, await rows.CountAsync(cancellationToken));
    }

    /// <summary>
    /// Everybody who sees the work sees its files. The person who asked sees only the photos of the request.
    /// </summary>
    private async Task<StoredFile> CheckWorkAsync(
        StoredFile file, IReadOnlyCollection<Grant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var request = await context.WorkOrders.AsNoTracking()
            .SingleAsync(row => row.Id == file.WorkOrderId, cancellationToken);
        var isOwn = file.Purpose == FilePurpose.Request && request.CreatedBy == userId
            && AccessRules.ScopeOf(grants, Permission.CreateRequests) is not null;
        return isOwn || (AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is not null
                && await workOrders.Visible(grants, userId).AnyAsync(row => row.Id == request.Id, cancellationToken))
            ? file
            : throw NotFound();
    }

    private void Remove(StoredFile file)
    {
        context.Remove(file);

        // Nobody can open a refused file, but its content stays for the whole time of the quarantine.
        events.Publish(DeletedEvent, $"{file.Id}", new
        {
            schema = 1,
            fileId = file.Id,
            keepUntil = file.ScanState == FileScanState.Refused ? file.ActionDueAt : null,
        });
    }

    private async Task<FileItem> DescribeAsync(StoredFile file, CancellationToken cancellationToken) => new(
        file.Id, file.Name, file.ContentType, file.Size, file.ContentType != Pdf,
        await context.MemberProfiles.Where(profile => profile.UserId == file.CreatedBy)
            .Select(profile => profile.DisplayName).FirstOrDefaultAsync(cancellationToken),
        file.CreatedAt, file.ScanState);

    private static RejectedException NotOpen(FileScanState state) => state switch
    {
        FileScanState.Refused => new RejectedException(RejectionKind.Conflict, "file.scan_refused"),
        FileScanState.Uncheckable => new RejectedException(RejectionKind.Conflict, "file.scan_uncheckable"),
        FileScanState.Failed => new RejectedException(RejectionKind.Unavailable, "file.scan_failed"),
        _ => new RejectedException(RejectionKind.Conflict, "file.scan_waiting"),
    };

    private static RejectedException WrongType() => new(RejectionKind.Invalid, "file.type");

    /// <summary>What a new file belongs to. The logo belongs to the organization and has no more than its purpose.</summary>
    private sealed record FileOwner(
        FilePurpose Purpose, Guid? AssetId = null, Guid? WorkOrderId = null, Guid? LocationId = null,
        Guid? FacilityId = null)
    {
        public static FileOwner OfAsset(Guid id) => new(FilePurpose.Asset, AssetId: id);

        public static FileOwner OfRequest(Guid id) => new(FilePurpose.Request, WorkOrderId: id);

        public static FileOwner OfWork(Guid id) => new(FilePurpose.Work, WorkOrderId: id);

        public static FileOwner OfLocation(Guid id) => new(FilePurpose.Location, LocationId: id);

        public static FileOwner OfFacility(Guid id) => new(FilePurpose.Location, FacilityId: id);
    }
}
