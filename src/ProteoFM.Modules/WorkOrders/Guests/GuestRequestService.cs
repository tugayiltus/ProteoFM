using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.WorkOrders.Guests;

/// <param name="Code">The code from the address of the link.</param>
public sealed record GuestCode(string? Code);

/// <param name="Key">The key that the guest got for the request.</param>
public sealed record GuestTrackingKey(string? Key);

/// <param name="Id">The service. It stays the same when the form or the title changes.</param>
/// <param name="VersionId">What the request names.</param>
/// <param name="Title">What a guest can ask for.</param>
/// <param name="Description">When to choose this service. Can be empty.</param>
/// <param name="Icon">The name of a symbol.</param>
/// <param name="Definition">The fields.</param>
public sealed record GuestServiceItem(
    Guid Id, Guid VersionId, string Title, string Description, string? Icon, ProcedureDefinition Definition);

/// <summary>What a guest sees behind a link.</summary>
/// <param name="OrganizationName">Who takes the request.</param>
/// <param name="Place">The names from the facility down to the place.</param>
/// <param name="Services">The services of this link. Empty when none is open now.</param>
public sealed record GuestPlace(
    string OrganizationName, IReadOnlyList<string> Place, IReadOnlyList<GuestServiceItem> Services);

/// <param name="Code">The code from the address of the link.</param>
/// <param name="SendKey">
/// 64 random hexadecimal digits that the browser makes once for each request. Sending again with the same ones gives the
/// same request.
/// </param>
/// <param name="DefinitionVersionId">The service, in its newest version.</param>
/// <param name="Title">What is wrong, in a few words.</param>
/// <param name="Description">What the organization has to know.</param>
/// <param name="Answers">The answers to the fields of the service.</param>
/// <param name="PhotoIds">Up to 5 photos that belong to no field.</param>
public sealed record NewGuestRequest(
    string? Code, string? SendKey, [property: JsonRequired] Guid DefinitionVersionId, string Title, string Description,
    IReadOnlyList<RequestAnswer>? Answers = null, IReadOnlyList<Guid>? PhotoIds = null);

/// <param name="TrackingKey">The only way back to the request. It is not stored and cannot be read again.</param>
/// <param name="Status">Where the request stands.</param>
public sealed record GuestReceipt(string TrackingKey, PortalStatus Status);

/// <summary>A photo that waits for its request.</summary>
public sealed record GuestPhoto(Guid Id, string Name, long Size);

/// <summary>
/// All that a guest learns about a request. It has no number, because people talk about work with it, and nothing that
/// somebody in the organization wrote.
/// </summary>
/// <param name="Status">Where it stands.</param>
/// <param name="ServiceTitle">The service, as it was called when the guest asked.</param>
/// <param name="Title">What the guest wrote.</param>
/// <param name="Description">What the guest wrote.</param>
/// <param name="CreatedAt">When it was sent.</param>
public sealed record GuestRequestStatus(
    PortalStatus Status, string ServiceTitle, string Title, string Description, DateTimeOffset CreatedAt);

/// <summary>
/// The part of the requests that needs no account. Every unusable link gets the same answer, and so does every unknown key,
/// so nobody learns here what else exists.
/// </summary>
public sealed class GuestRequestService(
    ProteoDbContext context, ITenantSession session, GuestServices services, RequestForms forms, RequestIntake intake,
    FileService files, LocationReader locations, GuestLimits limits, TrialGate trial, EventRecorder events,
    TimeProvider clock)
{
    internal const int MostExtraPhotos = 5;

    /// <summary>A guest sends the photos of the form and those beside it only after all of them have been uploaded.</summary>
    private const int MostWaitingPhotos = FileService.MostRequestPhotos + MostExtraPhotos;

    public async Task<GuestPlace> PreviewAsync(string? code, CancellationToken cancellationToken)
    {
        var found = await FindLinkAsync(code, cancellationToken);
        return await session.ExecuteAsync(new TenantScope(found.TenantId, null), async token =>
        {
            var link = await ReadOpenLinkAsync(found.LinkId, token);
            var organization = await context.Tenants.Select(row => row.Name).SingleAsync(token);
            var place = link.LocationId ?? link.FacilityId;
            var paths = await locations.PathAsync([place], token);
            var offered = await services.OfferedByAsync(link, token);
            var rows = await offered.Join(forms.NewestOf(offered), row => row.Id, version => version.DefinitionId,
                    (row, version) => new { row.Id, VersionId = version.Id, version.Title, version.Description, row.Icon, row.Position, version.Definition })
                .OrderBy(row => row.Position).ThenBy(row => row.Title).ThenBy(row => row.Id).ToListAsync(token);
            return new GuestPlace(
                organization, [.. paths[place].Select(step => step.Name)],
                [
                    .. rows.Select(row => new GuestServiceItem(
                        row.Id, row.VersionId, row.Title, row.Description, row.Icon, ProcedureJson.Read(row.Definition))),
                ]);
        }, cancellationToken);
    }

    /// <summary>
    /// Keeps a photo for a request that is not sent yet. Only a request with the same code and key can use it. Without a
    /// request it is deleted like every photo of a form that was left.
    /// </summary>
    public async Task<GuestPhoto> AddPhotoAsync(
        string? code, string? sendKey, Upload upload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upload);
        var key = GuestKey.Create(code, sendKey);
        var found = await FindLinkAsync(code, cancellationToken);
        var scope = new TenantScope(found.TenantId, null);
        await session.ExecuteAsync(scope, async token =>
        {
            // Before the image is read and decoded. The count under the lock is the one that holds.
            var link = await ReadOpenLinkAsync(found.LinkId, token);
            await limits.RequireRoomForPhotoAsync(link.Id, token);
            return true;
        }, cancellationToken);
        return await files.KeepForGuestAsync(
            found.TenantId, key.GuestId, upload, (file, outer) => session.ExecuteAsync(scope, async token =>
            {
                await context.LockTenantAsync(found.TenantId, token);
                var link = await ReadOpenLinkAsync(found.LinkId, token);
                await limits.RequireRoomForPhotoAsync(link.Id, token);
                await files.MakeRoomForAnswerAsync(found.TenantId, key.GuestId, MostWaitingPhotos, token);
                context.Add(file);
                events.Audit(
                    GuestLimits.PhotoAdded, GuestLinkService.Subject, link.Id, actorUserId: null, new { fileId = file.Id });
                await context.SaveChangesAsync(token);
                return new GuestPhoto(file.Id, file.Name, file.Size);
            }, outer), cancellationToken);
    }

    /// <summary>
    /// Takes the request once. A repeat gets the answer of the first time, also when the link was closed meanwhile: the
    /// guest did not hear that answer.
    /// </summary>
    public async Task<GuestReceipt> CreateAsync(NewGuestRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var key = GuestKey.Create(input.Code, input.SendKey);
        RequestIntake.Check(input.Title, input.Description, input.Answers);
        var photoIds = CheckPhotos(input);
        var content = HashOf(input);
        var found = await FindLinkAsync(input.Code, cancellationToken);
        return await session.ExecuteAsync(new TenantScope(found.TenantId, null), async token =>
        {
            // Two sends at the same moment, a revocation and the limits all wait here for each other.
            await context.LockTenantAsync(found.TenantId, token);
            if (await FindSentAsync(key, content, token) is { } earlier)
            {
                return earlier;
            }

            var link = await ReadOpenLinkAsync(found.LinkId, token);
            await limits.RequireRoomForRequestAsync(link.Id, token);
            var categoryId = await FindCategoryAsync(link, input.DefinitionVersionId, token);
            await RequirePhotosAsync(key.GuestId, photoIds, token);
            var request = new NewRequest(
                link.FacilityId, link.LocationId, AssetId: null, categoryId, input.Title, input.Description,
                input.DefinitionVersionId, input.Answers);
            var created = await intake.CreateAsync(
                new RequestIntake.Sender(found.TenantId, key.GuestId, AccountId: null), request,
                work => context.Add(new GuestRequest
                {
                    Id = key.GuestId,
                    TenantId = found.TenantId,
                    GuestLinkId = link.Id,
                    WorkOrderId = work.Id,
                    KeyHash = key.Hash,
                    ContentHash = content,
                    Title = work.Title,
                    Description = work.Description,
                    CreatedAt = work.CreatedAt,
                }), token);
            return await context.TieAnswerFilesAsync(created, photoIds, token)
                ? new GuestReceipt(key.Value, RequestService.StatusOf(created.Status))
                : throw FieldChecks.NotSupported("photoIds");
        }, cancellationToken);
    }

    /// <summary>Tells where a request stands. It works as long as the request exists, whatever became of the link.</summary>
    public async Task<GuestRequestStatus> ReadStatusAsync(string? key, CancellationToken cancellationToken)
    {
        var hash = GuestKey.HashOf(key ?? string.Empty);
        var tenantId = await session.LookUpAsync(LookupKey.GuestKeyHash(hash), async token =>
            await context.GuestRequests.IgnoreQueryFilters().Where(row => row.KeyHash == hash)
                .Select(row => (Guid?)row.TenantId).SingleOrDefaultAsync(token), cancellationToken) ?? throw Unknown();
        return await session.ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            var found = await context.GuestRequests.AsNoTracking().Where(row => row.KeyHash == hash)
                .Join(context.WorkOrders, row => row.WorkOrderId, work => work.Id, (row, work) => new
                {
                    work.Status,
                    ServiceTitle = context.RequestAnswerSets.Where(answers => answers.WorkOrderId == work.Id)
                        .Join(context.RequestDefinitionVersions, answers => answers.DefinitionVersionId,
                            version => version.Id, (_, version) => version.Title).First(),
                    row.Title,
                    row.Description,
                    row.CreatedAt,
                }).SingleOrDefaultAsync(token) ?? throw Unknown();
            return new GuestRequestStatus(
                RequestService.StatusOf(found.Status), found.ServiceTitle, found.Title, found.Description, found.CreatedAt);
        }, cancellationToken);
    }

    private static RejectedException Invalid() => new(RejectionKind.Invalid, "guest.invalid");

    private static RejectedException Unknown() => new(RejectionKind.NotFound, "guest.unknown");

    private static byte[] HashOf(NewGuestRequest input) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new { input.DefinitionVersionId, input.Title, input.Description, Answers = input.Answers ?? [], PhotoIds = input.PhotoIds ?? [] }));

    /// <summary>A photo that also answers a field would be used twice.</summary>
    private static List<Guid> CheckPhotos(NewGuestRequest input)
    {
        var ids = (input.PhotoIds ?? []).Distinct().ToList();
        return ids.Count > MostExtraPhotos
            || input.Answers?.Any(answer => answer.FileId is { } id && ids.Contains(id)) == true
            ? throw FieldChecks.NotSupported("photoIds")
            : ids;
    }

    private Task<FoundLink> FindLinkAsync(string? code, CancellationToken cancellationToken)
    {
        var hash = LinkCode.Hash(code ?? string.Empty);
        return session.LookUpAsync(LookupKey.GuestCodeHash(hash), async token =>
            await context.GuestLinks.IgnoreQueryFilters().Where(row => row.CodeHash == hash)
                .Select(row => new FoundLink(row.TenantId, row.Id)).SingleOrDefaultAsync(token)
            ?? throw Invalid(), cancellationToken);
    }

    /// <summary>Checks everything again inside the organization, after the lock when the caller holds one.</summary>
    private async Task<GuestLink> ReadOpenLinkAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var link = await context.GuestLinks.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id && row.RevokedAt == null && (row.ExpiresAt == null || row.ExpiresAt > now)
                && context.Facilities.Any(site => site.Id == row.FacilityId && site.IsActive)
                && (row.LocationId == null
                    || context.Locations.Any(place => place.Id == row.LocationId && place.IsActive)), cancellationToken)
            ?? throw Invalid();
        return await trial.MayWriteAsync(cancellationToken) ? link : throw Invalid();
    }

    private async Task<GuestReceipt?> FindSentAsync(GuestKey key, byte[] content, CancellationToken cancellationToken)
    {
        var sent = await context.GuestRequests.AsNoTracking().Where(row => row.Id == key.GuestId)
            .Join(context.WorkOrders, row => row.WorkOrderId, work => work.Id, (row, work) => new { row.ContentHash, work.Status })
            .SingleOrDefaultAsync(cancellationToken);
        return sent is null ? null
            : sent.ContentHash.AsSpan().SequenceEqual(content)
                ? new GuestReceipt(key.Value, RequestService.StatusOf(sent.Status))
                : throw new RejectedException(RejectionKind.Mismatch, "idempotency.mismatch");
    }

    /// <summary>
    /// The category of the service, when the link offers the service at this moment. The category stays as it is read, so it
    /// cannot become sensitive before the request is stored.
    /// </summary>
    private async Task<Guid> FindCategoryAsync(GuestLink link, Guid versionId, CancellationToken cancellationToken)
    {
        var chosen = link.DefinitionIds;
        var categoryId = await context.RequestDefinitions
            .Where(row => chosen.Contains(row.Id) && context.RequestDefinitionVersions.Any(
                version => version.Id == versionId && version.DefinitionId == row.Id))
            .Select(row => (Guid?)row.CategoryId).SingleOrDefaultAsync(cancellationToken) ?? throw NotOffered();
        await context.ShareCategoryAsync(categoryId, cancellationToken);
        return await (await services.OfferedByAsync(link, cancellationToken)).AnyAsync(
            row => row.CategoryId == categoryId && context.RequestDefinitionVersions.Any(
                version => version.Id == versionId && version.DefinitionId == row.Id), cancellationToken)
            ? categoryId
            : throw NotOffered();
    }

    private static RejectedException NotOffered() => WorkOrderRefusals.WrongTarget("definitionVersionId");

    /// <summary>Only photos of this guest that belong to nothing yet, and that the scanner has not refused.</summary>
    private async Task RequirePhotosAsync(
        Guid guestId, List<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count > 0 && await context.UnusedAnswerFilesOf(guestId).CountAsync(
            row => ids.Contains(row.Id) && row.ScanState != FileScanState.Refused
                && row.ScanState != FileScanState.Uncheckable, cancellationToken) != ids.Count)
        {
            throw FieldChecks.NotSupported("photoIds");
        }
    }

    private sealed record FoundLink(Guid TenantId, Guid LinkId);
}
