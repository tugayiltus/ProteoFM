using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Where a request stands, in the words of the person who asked.</summary>
public enum PortalStatus
{
    Waiting,
    Accepted,
    InProgress,
    Done,
    Rejected,
    Cancelled,
}

/// <param name="FacilityId">Where the person may ask for something.</param>
/// <param name="LocationId">A place in the facility. Without it, the place of the asset counts.</param>
/// <param name="AssetId">An active asset of the facility.</param>
/// <param name="CategoryId">An active category. It gives the priority.</param>
/// <param name="Title">What is wrong, in a few words.</param>
/// <param name="Description">What the planner has to know.</param>
/// <param name="DefinitionVersionId">
/// The version of a service of the catalog. Needed in a category that has an open service, and refused when it is not the
/// newest one.
/// </param>
/// <param name="Answers">The answers to the fields of that version. One to a hidden field is refused.</param>
public sealed record NewRequest(
    [property: JsonRequired] Guid FacilityId, Guid? LocationId, Guid? AssetId,
    [property: JsonRequired] Guid CategoryId, string Title, string Description,
    Guid? DefinitionVersionId = null, IReadOnlyList<RequestAnswer>? Answers = null);

/// <summary>A place that a person can choose for a request.</summary>
public sealed record RequestLocation(Guid Id, Guid FacilityId, LocationKind Kind, IReadOnlyList<string> Path);

/// <summary>What a person learns about a scanned asset before asking for something.</summary>
public sealed record RequestAsset(
    Guid Id, string Code, string Name, Guid FacilityId, Guid? LocationId, IReadOnlyList<string> Path);

public sealed record PortalRequestItem(
    Guid Id, string Number, PortalStatus Status, string Title, IReadOnlyList<string> Place, DateTimeOffset CreatedAt);

/// <param name="ScanState">The photo and its preview are given only when it is clean.</param>
public sealed record PortalFile(Guid Id, string Name, long Size, FileScanState ScanState);

/// <summary>All that the portal tells about a request. It never carries internal notes or the people who work on it.</summary>
/// <param name="Id">The request.</param>
/// <param name="Number">The number for people.</param>
/// <param name="Status">Where it stands.</param>
/// <param name="Title">What is wrong, in a few words.</param>
/// <param name="Description">What the person wrote.</param>
/// <param name="CategoryName">The name of the category.</param>
/// <param name="Place">The names from the facility down to the place.</param>
/// <param name="Asset">The asset, when one was named.</param>
/// <param name="Message">What the planner wrote for this person.</param>
/// <param name="CreatedAt">When it was sent.</param>
/// <param name="DecidedAt">When it was approved or rejected.</param>
/// <param name="Files">The photos of the person.</param>
/// <param name="Form">What the person entered in the form of the service. Empty without one.</param>
/// <param name="CanChange">True while it waits: photos can be added and it can be cancelled.</param>
/// <param name="Version">Has to come back with the cancellation.</param>
public sealed record PortalRequest(
    Guid Id, string Number, PortalStatus Status, string Title, string Description, string CategoryName,
    IReadOnlyList<string> Place, AssetReference? Asset, string? Message, DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt, IReadOnlyList<PortalFile> Files, RequestForm? Form, bool CanChange, int Version);

/// <summary>Takes requests in the portal and shows people their own ones.</summary>
public sealed class RequestService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, LocationReader locations,
    PlaceRules places, WorkOrderNumbers numbers, IdempotencyGuard idempotency, EventRecorder events, SlaClock slaClock,
    RequestForms forms, RequestRouter router, ApprovalSteps steps, TimeProvider clock)
{
    public Task<Page<RequestLocation>> ListLocationsAsync(
        ActiveSession active, string? search, Guid? facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (scope, token) =>
        {
            var rows = context.LocationNodes.AsNoTracking()
                .Where(row => row.IsActive && (facilityId == null || row.FacilityId == facilityId));
            if (scope.FacilityIds is { } ids)
            {
                rows = rows.Where(row => ids.Contains(row.FacilityId));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(row.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var paths = await PathsAsync(found.Select(row => row.Id), token);
            return new Page<RequestLocation>(
                [.. found.Select(row => new RequestLocation(row.Id, row.FacilityId, row.Kind, paths[row.Id]))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Tells the name and the place of an active asset, for a form that starts from its label.</summary>
    public Task<RequestAsset> ReadAssetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.CreateRequests, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, id, token);
            if (!asset.IsActive)
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            var place = asset.LocationId ?? asset.FacilityId;
            var paths = await PathsAsync([place], token);
            return new RequestAsset(asset.Id, asset.Code, asset.Name, asset.FacilityId, asset.LocationId, paths[place]);
        }, cancellationToken);

    /// <summary>Tells the place of an active location, for a form that starts from its label.</summary>
    public Task<RequestLocation> ReadLocationAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.CreateRequests, async (scope, token) =>
        {
            var node = await locations.FindAsync(scope, id, token);
            if (!node.IsActive)
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            var paths = await PathsAsync([node.Id], token);
            return new RequestLocation(node.Id, node.FacilityId, node.Kind, paths[node.Id]);
        }, cancellationToken);

    public Task<PortalRequest> CreateAsync(
        ActiveSession active, NewRequest request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("title", request.Title, Lengths.Name);
        errors.CheckText("description", request.Description, Lengths.Description);
        RejectedException.ThrowIfAny(errors);
        RequestAnswers.CheckCount(request.Answers);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            if (!scope.Includes(request.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            await context.ShareCategoryAsync(request.CategoryId, token);
            var category = await context.RequestCategories.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == request.CategoryId && row.IsActive, token)
                ?? throw WorkOrderRefusals.WrongTarget("categoryId");
            if (category.IsSensitive && !await context.HandlingTeams().AnyAsync(
                link => link.CategoryId == category.Id && link.FacilityId == request.FacilityId, token))
            {
                // Nobody in this facility could read it.
                throw WorkOrderRefusals.WrongTarget("categoryId");
            }

            var form = await forms.CheckAsync(active.UserId, request, token);
            var place = await places.FindAsync(request.FacilityId, request.LocationId, request.AssetId, token);
            var route = await router.DecideAsync(active.UserId, request, form, token);
            var type = await context.WorkTypes.Where(row => row.Key == WorkType.ServiceRequest)
                .Select(row => row.Id).SingleAsync(token);

            // Last, because everybody else who needs a number waits from here on.
            var (year, sequence) = await numbers.TakeAsync(active.TenantId, token);
            var created = new WorkOrder
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Year = year,
                Sequence = sequence,
                IsRequest = true,
                Status = WorkOrderStatus.PendingApproval,
                FacilityId = request.FacilityId,
                LocationId = place,
                AssetId = request.AssetId,
                CategoryId = category.Id,
                WorkTypeId = type,
                Priority = category.Priority,
                Title = request.Title.Trim(),
                Description = request.Description.Trim(),
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(created);
            if (form is not null)
            {
                forms.Add(created, form);
            }

            if (route is not null)
            {
                await router.AddAsync(created, route, token);
            }

            await slaClock.StartAsync(created, isReopened: false, token);
            events.Audit("request.created", WorkOrder.Subject, created.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{created.Id}");
            await context.SaveChangesAsync(token);
            if (form is not null)
            {
                await forms.TieFilesAsync(created, form, token);
            }

            return await DescribeAsync(created, token);
        }, cancellationToken);
    }

    public Task<Page<PortalRequestItem>> ListMineAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (_, token) =>
        {
            var rows = context.RequestsOf(active.UserId).AsNoTracking();
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var paths = await PathsAsync(found.Select(PlaceOf), token);
            return new Page<PortalRequestItem>(
                [
                    .. found.Select(row => new PortalRequestItem(
                        row.Id, row.Number, StatusOf(row.Status), row.Title, paths[PlaceOf(row)], row.CreatedAt)),
                ],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PortalRequest> ReadMineAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(
            active, Permission.CreateRequests,
            async (_, token) => await DescribeAsync(await context.FindRequestOfAsync(active.UserId, id, token), token),
            cancellationToken);
    }

    /// <summary>Takes a request back before somebody has decided about it.</summary>
    public Task<PortalRequest> CancelMineAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var request = await context.FindRequestOfAsync(active.UserId, id, token);
            if (!WorkOrderRules.Allows(request.Status, WorkOrderAction.CancelRequest))
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            if (request.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (await steps.FindOpenAsync(id, token) is { } open)
            {
                await steps.CloseAsync(request, open, ApprovalDecision.Ended, reason: null, active.UserId, token);
            }

            request.Status = WorkOrderStatus.Cancelled;
            await slaClock.FollowAsync(request, token);
            request.Version++;
            events.Audit("request.cancelled", WorkOrder.Subject, id, active.UserId);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return await DescribeAsync(request, token);
        }, cancellationToken);
    }

    private static PortalStatus StatusOf(WorkOrderStatus status) => status switch
    {
        WorkOrderStatus.PendingApproval => PortalStatus.Waiting,
        WorkOrderStatus.Open or WorkOrderStatus.Assigned or WorkOrderStatus.Viewed or WorkOrderStatus.Postponed =>
            PortalStatus.Accepted,
        WorkOrderStatus.InProgress or WorkOrderStatus.OnHold or WorkOrderStatus.PendingReview => PortalStatus.InProgress,
        WorkOrderStatus.Closed => PortalStatus.Done,
        WorkOrderStatus.Rejected => PortalStatus.Rejected,
        WorkOrderStatus.Cancelled => PortalStatus.Cancelled,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    private static Guid PlaceOf(WorkOrder row) => row.LocationId ?? row.FacilityId;

    private async Task<PortalRequest> DescribeAsync(WorkOrder row, CancellationToken cancellationToken)
    {
        var category = await context.RequestCategories.Where(category => category.Id == row.CategoryId)
            .Select(category => category.Name).SingleAsync(cancellationToken);
        var asset = await context.Assets.Where(asset => asset.Id == row.AssetId)
            .Select(asset => new AssetReference(asset.Id, asset.Code, asset.Name, asset.SampleSetId != null))
            .SingleOrDefaultAsync(cancellationToken);
        var files = await context.Files.Where(file => file.Purpose == FilePurpose.Request && file.WorkOrderId == row.Id)
            .OrderBy(file => file.CreatedAt).ThenBy(file => file.Id)
            .Select(file => new PortalFile(file.Id, file.Name, file.Size, file.ScanState)).ToListAsync(cancellationToken);
        var paths = await PathsAsync([PlaceOf(row)], cancellationToken);
        return new PortalRequest(
            row.Id, row.Number, StatusOf(row.Status), row.Title, row.Description, category, paths[PlaceOf(row)], asset,
            row.RequesterMessage, row.CreatedAt, row.DecidedAt, files,
            await forms.ReadAsync(row.Id, files, cancellationToken),
            WorkOrderRules.Allows(row.Status, WorkOrderAction.CancelRequest), row.Version);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> PathsAsync(
        IEnumerable<Guid> places, CancellationToken cancellationToken) =>
        (await locations.PathAsync([.. places.Distinct()], cancellationToken)).ToDictionary(
            path => path.Key, IReadOnlyList<string> (path) => [.. path.Value.Select(step => step.Name)]);
}
