using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Images;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Manuals;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.Workforce;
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

/// <summary>
/// Keeps the photos and documents of assets and locations, the photos of requests, the evidence of work and of inspections, the
/// files that explain a procedure, the papers of certificates, vendors and
/// environmental obligations, the photos of parts, the files of messages and the logo of the organization.
/// </summary>
public sealed class FileService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, LocationReader locations,
    WorkOrderReader workOrders, InspectionReader inspections, CertificateReader certificates, IncidentReader incidents,
    EnvironmentReader obligations, SuggestionAccess suggestions,
    IObjectStorage storage, ImageServiceClient images, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public const string DeletedEvent = "file.deleted";
    internal const string ThumbnailEnding = "-thumbnail";
    public const int LargestSize = 20 * 1024 * 1024;
    private const int LongestName = 200;
    internal const int MostRequestPhotos = 10;
    internal const int MostWorkFiles = 100;
    private const string LogoSubject = "organization";
    private static readonly byte[] PdfStart = "%PDF-"u8.ToArray();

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
        return await StoreAsync(active.TenantId, active.UserId, FileOwner.OfAsset(assetId), upload, (file, token) => access.ExecuteAsync(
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

    public Task<Page<FileItem>> ListForPartAsync(
        ActiveSession active, Guid partId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewStock, async (AccessScope _, CancellationToken token) =>
        {
            await RequirePartAsync(partId, token);
            return await PageAsync(context.Files.Where(row => row.PartId == partId), page, token);
        }, cancellationToken);
    }

    /// <summary>A photo of a part. The catalogue belongs to the organization, so whoever keeps it adds the photos.</summary>
    public async Task<FileItem> AddToPartAsync(
        ActiveSession active, Guid partId, Upload upload, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(
            active, Permission.ManageParts, token => RequirePartAsync(partId, token), cancellationToken);
        return await StoreAsync(active.TenantId, active.UserId, FileOwner.OfPart(partId), upload, (file, token) => access.ExecuteAsync(
            active, Permission.ManageParts, async inner =>
            {
                await idempotency.EnterAsync(key, inner);
                await RequirePartAsync(partId, inner);
                context.Add(file);
                events.Audit("part.file_added", Part.Subject, partId, active.UserId, new { fileId = file.Id });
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
            active.TenantId, active.UserId,
            node.Kind == LocationKind.Facility ? FileOwner.OfFacility(node.Id) : FileOwner.OfLocation(node.Id),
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
        return await StoreAsync(active.TenantId, active.UserId, FileOwner.OfRequest(requestId), upload, (file, token) => access.ExecuteAsync(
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

    /// <summary>
    /// Keeps a photo for the form of a request that is not sent yet. Files of the person that waited too long are
    /// deleted here, and so is the oldest one when there are too many.
    /// </summary>
    public async Task<FileItem> AddForAnswerAsync(
        ActiveSession active, Upload upload, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(active, Permission.CreateRequests, async (_, token) =>
        {
            CheckType(upload, FilePurpose.Answer);

            // Whoever repeats an upload hears that it is there before the image is decoded again.
            await idempotency.EnterAsync(key, token);
            return true;
        }, cancellationToken);
        return await StoreAsync(active.TenantId, active.UserId, new FileOwner(FilePurpose.Answer), upload, (file, token) => access.ExecuteAsync(
            active, Permission.CreateRequests, async (_, inner) =>
            {
                await idempotency.EnterAsync(key, inner);
                await MakeRoomForAnswerAsync(active.TenantId, active.UserId, MostRequestPhotos, inner);
                context.Add(file);
                events.Audit("request.answer_file_added", "file", file.Id, active.UserId);
                idempotency.Complete(key, $"{collection}/{file.Id}/content");
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(file, inner);
            }, token), cancellationToken);
    }

    /// <summary>
    /// Takes a photo of somebody without an account through the same checks and the same store as every other one. The
    /// caller says before and in <paramref name="save"/> whether there is room for it.
    /// </summary>
    internal Task<T> KeepForGuestAsync<T>(
        Guid tenantId, Guid guestId, Upload upload, Func<StoredFile, CancellationToken, Task<T>> save,
        CancellationToken cancellationToken) =>
        StoreAsync(tenantId, guestId, new FileOwner(FilePurpose.Answer), upload, save, cancellationToken);

    /// <summary>Keeps the voice of a person for a request. The caller has checked who sends it, and saves the record.</summary>
    internal Task<T> KeepRecordingAsync<T>(
        ActiveSession active, Upload upload, Func<StoredFile, CancellationToken, Task<T>> save,
        CancellationToken cancellationToken) =>
        StoreAsync(active.TenantId, active.UserId, new FileOwner(FilePurpose.Recording), upload, save, cancellationToken);

    /// <summary>
    /// Keeps a photo, a sound or a PDF for a message that is not written yet. It follows the rules of a photo for a request:
    /// it goes after a day, and the oldest one gives way to a new one.
    /// </summary>
    public async Task<FileItem> AddForMessageAsync(
        ActiveSession active, Upload upload, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.RequireMessagingAsync(active.UserId, token);
            CheckType(upload, FilePurpose.MessageDraft);
            await idempotency.EnterAsync(key, token);
            return true;
        }, cancellationToken);
        return await StoreAsync(active.TenantId, active.UserId, new FileOwner(FilePurpose.MessageDraft), upload, (file, token) =>
            access.ExecuteForMemberAsync(active, async (_, inner) =>
            {
                await idempotency.EnterAsync(key, inner);
                await context.RequireMessagingAsync(active.UserId, inner);
                await MakeRoomAsync(
                    context.UnsentMessageFilesOf(active.UserId), $"message-files:{active.TenantId}:{active.UserId}",
                    MessageService.MostFiles, inner);
                context.Add(file);
                events.Audit("message.file_added", "file", file.Id, active.UserId);
                idempotency.Complete(key, $"{collection}/{file.Id}/content");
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
        return await StoreAsync(active.TenantId, active.UserId, FileOwner.OfWork(workOrderId), upload, (file, token) =>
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

    /// <summary>What a procedure has for its draft and in its versions. Only for a person who writes the library.</summary>
    public Task<Page<FileItem>> ListForProcedureAsync(
        ActiveSession active, Guid procedureId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await FindProcedureAsync(procedureId, token);
            return await PageAsync(context.FilesOfProcedure(procedureId), page, token);
        }, cancellationToken);
    }

    /// <summary>Adds an image, a PDF or a video that explains the work. The draft names it afterwards.</summary>
    public async Task<FileItem> AddToProcedureAsync(
        ActiveSession active, Guid procedureId, Upload upload, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            RequireOpen(await FindProcedureAsync(procedureId, token));
            CheckType(upload, FilePurpose.Procedure);
            await RequireRoomForProcedureFileAsync(procedureId, key, token);
            return true;
        }, cancellationToken);
        return await StoreAsync(active.TenantId, active.UserId, new FileOwner(FilePurpose.Procedure), upload, (file, token) => access.ExecuteAsync(
            active, Permission.ManageCategories, async inner =>
            {
                await idempotency.EnterAsync(key, inner);
                await context.LockProcedureAsync(procedureId, inner);
                RequireOpen(await FindProcedureAsync(procedureId, inner));
                await RequireRoomForProcedureFileAsync(procedureId, key, inner);
                context.Add(file);
                context.Add(new ProcedureFile { TenantId = active.TenantId, ProcedureId = procedureId, FileId = file.Id });
                events.Audit(
                    "procedure.file_added", ProcedureService.Subject, procedureId, active.UserId, new { fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(file, inner);
            }, token), cancellationToken);
    }

    /// <summary>Adds the paper of a version of a certificate. A version has one, because nothing of it changes later.</summary>
    public async Task<FileItem> AddToCertificateAsync(
        ActiveSession active, Guid certificateId, Guid versionId, Upload upload, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(active, Permission.ManageAssets, async (scope, token) =>
        {
            await certificates.FindVersionAsync(scope, certificateId, versionId, token);
            return CheckType(upload, FilePurpose.Certificate);
        }, cancellationToken);
        return await StoreAsync(active.TenantId, active.UserId, new FileOwner(FilePurpose.Certificate), upload, (file, token) => access.ExecuteAsync(
            active, Permission.ManageAssets, async (scope, inner) =>
            {
                await idempotency.EnterAsync(key, inner);
                await certificates.HoldAsync(certificateId, inner);
                var version = await certificates.FindVersionAsync(scope, certificateId, versionId, inner);
                if (version.FileId is not null)
                {
                    throw new RejectedException(RejectionKind.Conflict, "certificate.has_file");
                }

                context.Add(file);
                version.FileId = file.Id;
                events.Audit(
                    "certificate.file_added", Certificate.Subject, certificateId, active.UserId, new { fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(file, inner);
            }, token), cancellationToken);
    }

    /// <summary>Adds the scan of a document of an environmental obligation. A document has one.</summary>
    public async Task<FileItem> AddToEnvironmentDocumentAsync(
        ActiveSession active, Guid obligationId, Guid documentId, Upload upload, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await obligations.FindDocumentAsync(scope, obligationId, documentId, token);
            return CheckType(upload, FilePurpose.Environment);
        }, cancellationToken);
        return await StoreAsync(active.TenantId, active.UserId, new FileOwner(FilePurpose.Environment), upload, (file, token) => access.ExecuteAsync(
            active, Permission.ManageWorkOrders, async (scope, inner) =>
            {
                await idempotency.EnterAsync(key, inner);
                await context.LockEnvironmentObligationAsync(obligationId, inner);
                var document = await obligations.FindDocumentAsync(scope, obligationId, documentId, inner);
                if (document.FileId is not null)
                {
                    throw new RejectedException(RejectionKind.Conflict, "environment.has_file");
                }

                context.Add(file);
                document.FileId = file.Id;
                events.Audit(
                    "environment.file_added", EnvironmentObligation.Subject, obligationId, active.UserId,
                    new { fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(file, inner);
            }, token), cancellationToken);
    }

    /// <summary>
    /// Takes a file away from a procedure that uses it neither in its draft nor in a version. The file itself goes with the
    /// last procedure that has it.
    /// </summary>
    public Task<bool> DeleteFromProcedureAsync(
        ActiveSession active, Guid procedureId, Guid fileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            // Two procedures that give up the same file at once would both see that the other one still has it.
            await context.LockTenantAsync(active.TenantId, token);
            await context.LockProcedureAsync(procedureId, token);
            var procedure = await FindProcedureAsync(procedureId, token);
            var link = await context.ProcedureFiles.SingleOrDefaultAsync(
                row => row.ProcedureId == procedureId && row.FileId == fileId, token) ?? throw NotFound();
            RequireOpen(procedure);
            if (ProcedureReferences.FileIds(ProcedureJson.Read(procedure.Draft)).Contains(fileId)
                || await context.PublishedProcedureFiles.AnyAsync(
                    row => row.ProcedureId == procedureId && row.FileId == fileId, token))
            {
                // A template names only files of a published version, so this covers its document too.
                throw new RejectedException(RejectionKind.Conflict, "procedure.file_in_use");
            }

            context.Remove(link);
            if (!await context.ProcedureFiles.AnyAsync(
                row => row.FileId == fileId && row.ProcedureId != procedureId, token))
            {
                Remove(await context.Files.SingleAsync(row => row.Id == fileId, token));
            }

            events.Audit("procedure.file_deleted", ProcedureService.Subject, procedureId, active.UserId, new { fileId });
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    /// <summary>Replaces the logo of the organization. The one before is deleted.</summary>
    public async Task<FileItem> SetLogoAsync(
        ActiveSession active, Upload upload, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(
            active, Permission.ManageOrgSettings, _ => Task.FromResult(true), cancellationToken);
        return await StoreAsync(active.TenantId, active.UserId, new FileOwner(FilePurpose.Logo), upload, (file, token) => access.ExecuteAsync(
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
                { Purpose: FilePurpose.Answer or FilePurpose.MessageDraft } =>
                    found.CreatedBy == active.UserId ? found : throw NotFound(),
                { Purpose: FilePurpose.Recording } => await CheckRecordingAsync(found, grants, active.UserId, token),
                { Purpose: FilePurpose.Suggestion } => await suggestions.HasFileAsync(grants, active.UserId, id, token)
                    ? found
                    : throw NotFound(),
                { Purpose: FilePurpose.Message } => await CheckMessageAsync(found, active.UserId, token),
                { Purpose: FilePurpose.Location } => await CheckLocationAsync(
                    found, AccessRules.ScopeOf(grants, Permission.ViewLocations) ?? throw Forbidden(), token),
                { Purpose: FilePurpose.Procedure } => await CheckProcedureAsync(found, grants, active.UserId, token),
                { Purpose: FilePurpose.Inspection } => await CheckInspectionAsync(found, grants, active.UserId, token),
                { Purpose: FilePurpose.Qualification } => await CheckQualificationAsync(
                    found, grants, active.UserId, token),
                { Purpose: FilePurpose.Certificate } => await certificates.HasFileAsync(
                    AccessRules.ScopeOf(grants, Permission.ViewAssets) ?? throw NotFound(), id, token)
                    ? found
                    : throw NotFound(),
                { Purpose: FilePurpose.Incident } => await incidents.HasFileAsync(
                    AccessRules.ScopeOf(grants, Permission.HandleIncidents) ?? throw NotFound(), id, token)
                    ? found
                    : throw NotFound(),
                { Purpose: FilePurpose.Environment } => await obligations.HasFileAsync(grants, active.UserId, id, token)
                    ? found
                    : throw NotFound(),
                { Purpose: FilePurpose.Vendor } => await VendorPaperService.HasFileAsync(
                    context, AccessRules.ScopeOf(grants, Permission.ViewVendors) ?? throw NotFound(), id, token)
                    ? found
                    : throw NotFound(),
                { Purpose: FilePurpose.Manual } =>
                    AccessRules.ScopeOf(grants, Permission.ViewAssets) is not null
                    && await ManualService.HasFileAsync(context, id, token) ? found : throw NotFound(),
                { Purpose: FilePurpose.Part } =>
                    AccessRules.ScopeOf(grants, Permission.ViewStock) is not null ? found : throw NotFound(),
                _ => await FindOfAssetAsync(
                    AccessRules.ScopeOf(grants, Permission.ViewAssets) ?? throw NotFound(), id, token),
            };
        }, cancellationToken);
        return isThumbnail && !FileKinds.IsImage(file.ContentType)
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
            else if (file.PartId is { } partId)
            {
                if (AccessRules.ScopeOf(grants, Permission.ViewStock) is null)
                {
                    throw NotFound();
                }

                if (!AccessRules.IsAllowed(grants, Permission.ManageParts, facilityId: null))
                {
                    throw Forbidden();
                }

                events.Audit("part.file_deleted", Part.Subject, partId, active.UserId, new { fileId = id });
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
            else if (file.Purpose is FilePurpose.Request or FilePurpose.Work or FilePurpose.Procedure or FilePurpose.Inspection
                or FilePurpose.Certificate or FilePurpose.Vendor or FilePurpose.Qualification or FilePurpose.Message
                or FilePurpose.Incident or FilePurpose.Environment or FilePurpose.Recording
                or FilePurpose.Suggestion or FilePurpose.Manual)
            {
                // It belongs to what the planner decides about or to a history that stays, or goes only through the
                // procedure or the qualification that has it.
                throw NotFound();
            }
            else if (file.Purpose is FilePurpose.Answer or FilePurpose.MessageDraft)
            {
                // The person may send the request or the message at this moment. Then the file belongs to it.
                if (file.CreatedBy != active.UserId
                    || await context.RemoveUnusedAnswersAsync(events, [id], token) == 0)
                {
                    throw NotFound();
                }

                events.Audit(
                    file.Purpose == FilePurpose.Answer ? "request.answer_file_deleted" : "message.file_deleted", "file", id,
                    active.UserId);
                await context.SaveChangesAsync(token);
                return true;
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

    /// <summary>
    /// Runs before the photo is saved. The lock is the one of the person, so that several uploads at the same moment cannot
    /// pass the limit. Every upload takes it after its key. The oldest photo gives way: nobody sees the photos of a form
    /// that was left, so nobody could delete them.
    /// </summary>
    internal Task MakeRoomForAnswerAsync(
        Guid tenantId, Guid personId, int most, CancellationToken cancellationToken) =>
        MakeRoomAsync(
            context.UnusedAnswerFilesOf(personId), $"answer-files:{tenantId}:{personId}", most, cancellationToken);

    private async Task MakeRoomAsync(
        IQueryable<StoredFile> rows, string lockName, int most, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockName}, 0))", cancellationToken);
        var oldest = clock.GetUtcNow() - UnusedAnswerFiles.Lifetime;
        var waiting = await rows
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Select(row => new { row.Id, row.CreatedAt }).ToListAsync(cancellationToken);
        await context.RemoveUnusedAnswersAsync(
            events, [.. waiting.Where((file, index) => index >= most - 1 || file.CreatedAt < oldest).Select(file => file.Id)],
            cancellationToken);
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

    /// <summary>Runs before the file is read, and again under the lock of the procedure.</summary>
    private async Task RequireRoomForProcedureFileAsync(
        Guid procedureId, WriteKey? key, CancellationToken cancellationToken)
    {
        if (await context.ProcedureFiles.CountAsync(row => row.ProcedureId == procedureId, cancellationToken)
            >= ProcedureLimits.MostFiles)
        {
            await idempotency.EnterAsync(key, cancellationToken);
            throw new RejectedException(RejectionKind.Conflict, "procedure.too_many_files");
        }
    }

    private async Task<bool> RequirePartAsync(Guid id, CancellationToken cancellationToken) =>
        await context.Parts.AnyAsync(row => row.Id == id, cancellationToken) ? true : throw NotFound();

    // Not tracked: the check runs again after the upload, and has to see the state of that moment.
    private async Task<Procedure> FindProcedureAsync(Guid id, CancellationToken cancellationToken) =>
        await context.Procedures.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw NotFound();

    private static void RequireOpen(Procedure procedure)
    {
        if (!procedure.IsActive)
        {
            throw new RejectedException(RejectionKind.Conflict, "procedure.archived");
        }
    }

    /// <summary>A file of a wrong type is refused for that, also when there is no room for another one.</summary>
    /// <returns>What the sender claims. Which kind of sound it is, only the content says.</returns>
    internal static string CheckType(Upload upload, FilePurpose purpose)
    {
        var claimed = upload.ContentType ?? string.Empty;
        var fits = FileKinds.MayBeSound(claimed)
            ? purpose is FilePurpose.Work or FilePurpose.Inspection or FilePurpose.MessageDraft or FilePurpose.Recording
            : (FileKinds.IsImage(claimed) && purpose is not (FilePurpose.Recording or FilePurpose.Manual))
                || (claimed == FileKinds.Pdf
                    && purpose is FilePurpose.Asset or FilePurpose.Work or FilePurpose.Location or FilePurpose.Procedure
                        or FilePurpose.Inspection or FilePurpose.Certificate or FilePurpose.Vendor or FilePurpose.Qualification
                        or FilePurpose.MessageDraft or FilePurpose.Incident or FilePurpose.Environment
                        or FilePurpose.Manual)
                || (claimed == FileKinds.Video && purpose == FilePurpose.Procedure);
        return fits ? claimed : throw WrongType();
    }

    /// <summary>Finds out from the content what a file that is no image really is.</summary>
    private static string? ReadType(string claimed, ReadOnlySpan<byte> content) => claimed switch
    {
        FileKinds.Pdf => content.StartsWith(PdfStart) ? FileKinds.Pdf : null,
        FileKinds.Video => VideoKind.Read(content),
        _ => SoundKind.Read(content),
    };

    private static string CheckName(string? name)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, LongestName);
        RejectedException.ThrowIfAny(errors);

        // Marks that change the reading direction can make "gpj.exe" look like "exe.jpg".
        var trimmed = name!.Trim();
        return trimmed.Any(letter => char.IsControl(letter) || letter is '/' or '\\'
            || char.GetUnicodeCategory(letter) == UnicodeCategory.Format)
            ? throw FieldChecks.NotSupported("name")
            : trimmed;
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

    /// <param name="save">Writes the record in a transaction of its own. After a refusal the content goes again.</param>
    internal async Task<T> StoreAsync<T>(
        Guid tenantId, Guid personId, FileOwner owner, Upload upload,
        Func<StoredFile, CancellationToken, Task<T>> save, CancellationToken cancellationToken)
    {
        var contentType = CheckType(upload, owner.Purpose);
        var name = CheckName(upload.Name);
        var content = await ReadAsync(upload.Content, cancellationToken);
        byte[]? thumbnail = null;
        if (FileKinds.IsImage(contentType))
        {
            (content, thumbnail) = await images.PrepareAsync(tenantId, content, contentType, cancellationToken);
        }
        else
        {
            contentType = ReadType(contentType, content) ?? throw WrongType();
        }

        var now = clock.GetUtcNow();
        var file = new StoredFile
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Purpose = owner.Purpose,
            AssetId = owner.AssetId,
            WorkOrderId = owner.WorkOrderId,
            PartId = owner.PartId,
            LocationId = owner.LocationId,
            OwnerFacilityId = owner.FacilityId,
            Name = FileKinds.AddEnding(name, contentType),
            ContentType = contentType,
            Size = content.Length,
            PreviewSize = thumbnail?.Length,
            CreatedBy = personId,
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
    internal async Task<FileContent> OpenAsync(StoredFile file, bool isThumbnail, CancellationToken cancellationToken)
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

    /// <summary>The person sees the own document, and so does everybody who plans the work of the person.</summary>
    private async Task<StoredFile> CheckQualificationAsync(
        StoredFile file, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var people = context.Memberships.Where(member => member.UserId == userId);
        if (AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is { } scope)
        {
            var planned = WorkforceService.TechniciansIn(context, scope);
            people = context.Memberships.Where(
                member => member.UserId == userId || planned.Any(one => one.Id == member.Id));
        }

        return await context.Qualifications.AnyAsync(
            row => row.FileId == file.Id && people.Any(member => member.Id == row.MembershipId), cancellationToken)
            ? file
            : throw NotFound();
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

    private static void RequireWorkAccess(IReadOnlyCollection<AccessGrant> grants)
    {
        if (AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is null)
        {
            throw Forbidden();
        }
    }

    private async Task<WorkOrder> FindForFileAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid workOrderId, CancellationToken cancellationToken)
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
        var found = await context.DescribeFiles(rows.OrderByDescending(row => row.CreatedAt)
            .ThenByDescending(row => row.Id).Skip(page.Offset).Take(page.Size)).ToListAsync(cancellationToken);
        return new Page<FileItem>(found, await rows.CountAsync(cancellationToken));
    }

    /// <summary>
    /// Everybody who sees the work sees its files. The person who asked sees only the photos of the request.
    /// </summary>
    private async Task<StoredFile> CheckWorkAsync(
        StoredFile file, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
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

    /// <summary>
    /// Whoever writes the library sees all files of the procedures. Whoever plans work sees those of the published versions,
    /// like the versions themselves. Whoever sees work or an inspection sees those of the version that it is bound to. For
    /// everybody else the file does not exist.
    /// </summary>
    private async Task<StoredFile> CheckProcedureAsync(
        StoredFile file, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        AccessRules.ScopeOf(grants, Permission.ManageCategories) is { IsWholeOrganization: true }
            || (AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is not null
                && await context.PublishedProcedureFiles.AnyAsync(row => row.FileId == file.Id, cancellationToken))
            || (AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is not null
                && (await workOrders.Visible(grants, userId).AnyAsync(
                        work => context.PublishedProcedureFiles.Any(
                            row => row.FileId == file.Id && row.VersionId == work.ProcedureVersionId), cancellationToken)
                    || await inspections.Visible(grants, userId).AnyAsync(
                        row => context.PublishedProcedureFiles.Any(
                            link => link.FileId == file.Id && link.VersionId == row.ProcedureVersionId), cancellationToken)))
            ? file
            : throw NotFound();

    /// <summary>Whoever sees an inspection sees all its evidence, also what was taken away.</summary>
    private async Task<StoredFile> CheckInspectionAsync(
        StoredFile file, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is not null
            && await inspections.Visible(grants, userId).AnyAsync(
                row => context.InspectionEvidence.Any(
                    piece => piece.FileId == file.Id && piece.InspectionId == row.Id), cancellationToken)
            ? file
            : throw NotFound();

    /// <summary>Asked for each time a file is opened, so the end of a membership or a department closes it at once.</summary>
    private async Task<StoredFile> CheckMessageAsync(StoredFile file, Guid userId, CancellationToken cancellationToken) =>
        await context.ConversationsOf(userId).AnyAsync(
            row => context.ConversationMessages.Any(
                message => message.Id == file.MessageId && message.ConversationId == row.Id), cancellationToken)
            ? file
            : throw NotFound();

    /// <summary>The voice follows its words: first only the person, and later whoever sees the request.</summary>
    private async Task<StoredFile> CheckRecordingAsync(
        StoredFile file, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        await context.Transcripts.AsNoTracking().SingleOrDefaultAsync(row => row.FileId == file.Id, cancellationToken) is { } row
            && await TranscriptService.MayReadAsync(context, workOrders, row, grants, userId, cancellationToken)
            ? file
            : throw NotFound();

    private void Remove(StoredFile file)
    {
        context.Remove(file);
        events.PublishRemoval(file);
    }

    /// <summary>Takes the scan of a vendor's paper away after a newer one took its place.</summary>
    internal async Task RemoveVendorFileAsync(Guid id, CancellationToken cancellationToken) =>
        Remove(await context.Files.SingleAsync(
            row => row.Id == id && row.Purpose == FilePurpose.Vendor, cancellationToken));

    internal async Task<FileItem> DescribeAsync(StoredFile file, CancellationToken cancellationToken) => new(
        file.Id, file.Name, file.ContentType, file.Size, FileKinds.IsImage(file.ContentType),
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
    internal sealed record FileOwner(
        FilePurpose Purpose, Guid? AssetId = null, Guid? WorkOrderId = null, Guid? LocationId = null,
        Guid? FacilityId = null, Guid? PartId = null)
    {
        public static FileOwner OfAsset(Guid id) => new(FilePurpose.Asset, AssetId: id);

        public static FileOwner OfRequest(Guid id) => new(FilePurpose.Request, WorkOrderId: id);

        public static FileOwner OfWork(Guid id) => new(FilePurpose.Work, WorkOrderId: id);

        public static FileOwner OfLocation(Guid id) => new(FilePurpose.Location, LocationId: id);

        public static FileOwner OfPart(Guid id) => new(FilePurpose.Part, PartId: id);

        public static FileOwner OfFacility(Guid id) => new(FilePurpose.Location, FacilityId: id);
    }
}
