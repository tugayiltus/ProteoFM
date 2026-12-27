using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.Vendors;

/// <summary>What a person of a vendor can do with a job. There is no other step from outside.</summary>
public enum VendorPortalStep
{
    Accept,

    /// <summary>Needs a reason and ends the job for the vendor.</summary>
    Decline,

    /// <summary>Needs a time in the future.</summary>
    PlanArrival,

    /// <summary>Needs words about what was done.</summary>
    ReportProgress,

    /// <summary>Hands the job over for the organization to look at.</summary>
    Submit,
}

/// <param name="Version">The version of the job that the person has seen.</param>
public sealed record NewVendorPortalUpdate(
    [property: JsonRequired] VendorPortalStep Step, string? Text, DateTimeOffset? PlannedArrivalAt,
    [property: JsonRequired] int Version);

public sealed record VendorPortalUpdate(
    Guid Id, VendorUpdateKind Kind, string? Text, DateTimeOffset? PlannedArrivalAt, DateTimeOffset RecordedAt);

/// <param name="IsOwn">True for a file that the vendor added. The others were shared by the organization.</param>
public sealed record VendorPortalFile(
    Guid Id, string Name, string ContentType, long Size, bool IsOwn, FileScanState ScanState, DateTimeOffset AddedAt);

/// <summary>
/// A job as the vendor sees it. It has no description of the work, no approval, no internal note, no rating and no note that
/// the organization wrote down about the vendor (ADR-0063). A new field here is a decision about what goes out.
/// </summary>
/// <param name="Place">The names from the site down to the place of the work.</param>
/// <param name="ReturnReason">Why the organization wants the vendor to go on after a submission.</param>
public sealed record VendorPortalJob(
    Guid Id, string Number, string Title, string Instructions, VendorJobStatus Status, IReadOnlyList<string> Place,
    string? AssetName, DateTimeOffset DispatchedAt, DateTimeOffset? ResponseDueAt, DateTimeOffset? ServiceDueAt,
    DateTimeOffset? PlannedArrivalAt, DateTimeOffset? SubmittedAt, string? ReturnReason,
    IReadOnlyList<VendorPortalUpdate> Updates, IReadOnlyList<VendorPortalFile> Files, int Version);

/// <summary>
/// The only service that a person of a vendor reaches. Each call checks again whether the job is open for this person, and a
/// write checks it in the transaction that stores it.
/// </summary>
public sealed class VendorPortalService(
    ProteoDbContext context, OrganizationAccess access, FileService files, LocationReader locations, Notifier notifier,
    IdempotencyGuard idempotency, EventRecorder events, PermitGate permits, TimeProvider clock)
{
    public Task<Page<VendorPortalJob>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForVendorAsync(active, async (vendorId, token) =>
        {
            var rows = (await OpenJobsAsync(active, vendorId, token)).AsNoTracking();
            var found = await rows.OrderByDescending(row => row.DispatchedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<VendorPortalJob>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<VendorPortalJob> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForVendorAsync(active, async (vendorId, token) =>
        {
            var row = await (await OpenJobsAsync(active, vendorId, token)).AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == id, token) ?? throw VendorRefusals.NotFound();
            return (await DescribeAsync([row], token))[0];
        }, cancellationToken);
    }

    public Task<VendorPortalJob> UpdateAsync(
        ActiveSession active, Guid id, NewVendorPortalUpdate update, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(update);
        Check(update);
        return access.ExecuteForVendorAsync(active, async (vendorId, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var row = await LockOpenAsync(active, vendorId, id, token);
            VendorRefusals.RequireVersion(row.Version, update.Version);
            var now = clock.GetUtcNow();
            var arrival = update.PlannedArrivalAt?.ToUniversalTime();
            if (update.Step == VendorPortalStep.PlanArrival && arrival <= now)
            {
                throw FieldChecks.NotSupported("plannedArrivalAt");
            }

            var text = string.IsNullOrWhiteSpace(update.Text) ? null : update.Text.Trim();

            // A job that goes back after it was submitted waits as an accepted one, so nobody goes on around this check.
            if (update.Step == VendorPortalStep.ReportProgress
                || (update.Step == VendorPortalStep.Submit && row.Status == VendorJobStatus.Accepted))
            {
                await permits.RequireForVendorAsync(row.WorkOrderId, token);
            }

            var kind = Apply(row, update.Step, text, arrival, now);
            row.Version++;
            context.Add(new VendorUpdate
            {
                Id = Guid.CreateVersion7(),
                TenantId = row.TenantId,
                VendorId = vendorId,
                JobId = id,
                Kind = kind,
                Source = VendorSource.Portal,
                Text = text,
                PlannedArrivalAt = update.Step == VendorPortalStep.PlanArrival ? arrival : null,
                RecordedBy = active.UserId,
                RecordedAt = now,
            });
            if (update.Step is VendorPortalStep.Decline or VendorPortalStep.Submit)
            {
                var work = await context.WorkOrders.AsNoTracking().SingleAsync(order => order.Id == row.WorkOrderId, token);
                notifier.Notify(
                    work, $"vendor_replied:{id}:{row.Version}", active.UserId,
                    (await notifier.PlannersOfAsync(work, token))
                        .Select(user => new NotificationTarget(user, NotificationKind.VendorReplied)));
            }

            events.Audit(
                "work_order.vendor_replied", WorkOrder.Subject, row.WorkOrderId, active.UserId,
                new { vendorJobId = id, kind });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync([row], token))[0];
        }, cancellationToken);
    }

    /// <summary>
    /// Adds evidence to the work. The scanner sees it like every other file, and other vendors never see it.
    /// </summary>
    public async Task<VendorPortalFile> AddFileAsync(
        ActiveSession active, Guid id, Upload upload, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        var workOrderId = await access.ExecuteForVendorAsync(active, async (vendorId, token) =>
        {
            var row = await (await OpenJobsAsync(active, vendorId, token)).AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == id, token) ?? throw VendorRefusals.NotFound();
            await RequireUploadAsync(row, token);
            return row.WorkOrderId;
        }, cancellationToken);
        return await files.StoreAsync(
            active.TenantId, active.UserId, FileService.FileOwner.OfWork(workOrderId), upload,
            (file, token) => access.ExecuteForVendorAsync(active, async (vendorId, inner) =>
            {
                // The upload may have taken long, so everything is checked again here.
                await idempotency.EnterAsync(key, inner);
                var row = await LockOpenAsync(active, vendorId, id, inner);
                await RequireUploadAsync(row, inner);
                var link = new VendorFile
                {
                    TenantId = row.TenantId,
                    VendorId = vendorId,
                    JobId = id,
                    FileId = file.Id,
                    Source = VendorSource.Portal,
                    AddedAt = clock.GetUtcNow(),
                };
                context.Add(file);
                await context.SaveChangesAsync(inner);
                context.Add(link);
                events.Audit(
                    "work_order.vendor_file_added", WorkOrder.Subject, row.WorkOrderId, active.UserId,
                    new { vendorJobId = id, fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return ToItem(link, file);
            }, token),
            cancellationToken);
    }

    /// <summary>Opens a file that was shared for this job or that the vendor added to it.</summary>
    public async Task<FileContent> OpenFileAsync(
        ActiveSession active, Guid id, Guid fileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var file = await access.ExecuteForVendorAsync(active, async (vendorId, token) =>
        {
            var open = await OpenJobsAsync(active, vendorId, token);
            return await context.Files.AsNoTracking().SingleOrDefaultAsync(
                row => row.Id == fileId && context.VendorFiles.Any(
                    link => link.FileId == fileId && link.JobId == id && open.Any(job => job.Id == id)), token)
                ?? throw VendorRefusals.NotFound();
        }, cancellationToken);
        return await files.OpenAsync(file, isThumbnail: false, cancellationToken);
    }

    private async Task<IQueryable<VendorJob>> OpenJobsAsync(
        ActiveSession active, Guid vendorId, CancellationToken cancellationToken) => context.PortalJobs(
            active.UserId, vendorId, clock.GetUtcNow(), await context.TodayAsync(clock, cancellationToken));

    /// <summary>
    /// Shares the organization, which each end of a contract, an access or a membership holds alone, and then holds the work
    /// and the job. Only after these waits it asks whether the job is still open for this person.
    /// </summary>
    private async Task<VendorJob> LockOpenAsync(
        ActiveSession active, Guid vendorId, Guid id, CancellationToken cancellationToken)
    {
        await context.ShareTenantAsync(active.TenantId, cancellationToken);
        var workOrderId = await (await OpenJobsAsync(active, vendorId, cancellationToken))
            .Where(row => row.Id == id).Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(cancellationToken)
            ?? throw VendorRefusals.NotFound();
        await context.LockWorkOrderAsync(workOrderId, cancellationToken);
        await context.ShareCategoryAsync(
            await context.WorkOrders.Where(row => row.Id == workOrderId).Select(row => row.CategoryId)
                .SingleOrDefaultAsync(cancellationToken), cancellationToken);
        var job = await context.LockVendorJobAsync(id, cancellationToken);
        return await (await OpenJobsAsync(active, vendorId, cancellationToken)).AnyAsync(row => row.Id == id, cancellationToken)
            ? job
            : throw VendorRefusals.NotFound();
    }

    private async Task RequireUploadAsync(VendorJob row, CancellationToken cancellationToken)
    {
        if (row.Status is not (VendorJobStatus.Accepted or VendorJobStatus.InProgress))
        {
            throw VendorRefusals.WrongStatus();
        }

        await VendorJobService.RequireRoomAsync(context, row.Id, VendorSource.Portal, cancellationToken);
    }

    private static VendorUpdateKind Apply(
        VendorJob row, VendorPortalStep step, string? text, DateTimeOffset? arrival, DateTimeOffset now)
    {
        var isWorking = row.Status is VendorJobStatus.Accepted or VendorJobStatus.InProgress;
        switch (step)
        {
            case VendorPortalStep.Accept when row.Status == VendorJobStatus.Offered:
                row.Status = VendorJobStatus.Accepted;
                row.RespondedAt = now;
                return VendorUpdateKind.Accepted;
            case VendorPortalStep.Decline when row.Status is VendorJobStatus.Offered or VendorJobStatus.Accepted:
                row.Status = VendorJobStatus.Declined;
                row.RespondedAt ??= now;
                row.ClosedAt = now;
                row.CloseReason = text;
                return VendorUpdateKind.Declined;
            case VendorPortalStep.PlanArrival when isWorking:
                row.PlannedArrivalAt = arrival;
                return VendorUpdateKind.ArrivalPlanned;
            case VendorPortalStep.ReportProgress when isWorking:
                row.Status = VendorJobStatus.InProgress;
                return VendorUpdateKind.Progress;
            case VendorPortalStep.Submit when isWorking:
                row.Status = VendorJobStatus.Submitted;
                row.SubmittedAt = now;
                row.ReturnReason = null;
                return VendorUpdateKind.Submitted;
            default:
                throw VendorRefusals.WrongStatus();
        }
    }

    private async Task<List<VendorPortalJob>> DescribeAsync(List<VendorJob> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var workIds = rows.Select(row => row.WorkOrderId).ToArray();
        var work = await context.WorkOrders.Where(row => workIds.Contains(row.Id))
            .Select(row => new
            {
                row.Id,
                row.Number,
                row.Title,
                PlaceId = row.LocationId ?? row.FacilityId,
                AssetName = context.Assets.Where(asset => asset.Id == row.AssetId).Select(asset => asset.Name)
                    .FirstOrDefault(),
            })
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var updates = (await context.VendorUpdates.AsNoTracking()
            .Where(row => ids.Contains(row.JobId) && row.Source == VendorSource.Portal)
            .OrderBy(row => row.RecordedAt).ThenBy(row => row.Id).ToListAsync(cancellationToken))
            .ToLookup(
                row => row.JobId,
                row => new VendorPortalUpdate(row.Id, row.Kind, row.Text, row.PlannedArrivalAt, row.RecordedAt));
        var shared = (await context.VendorFiles.AsNoTracking().Where(row => ids.Contains(row.JobId))
            .Join(context.Files.AsNoTracking(), row => row.FileId, file => file.Id, (link, file) => new { link, file })
            .OrderBy(row => row.link.AddedAt).ThenBy(row => row.file.Id).ToListAsync(cancellationToken))
            .ToLookup(row => row.link.JobId, row => ToItem(row.link, row.file));
        var paths = await locations.PathAsync([.. work.Values.Select(row => row.PlaceId).Distinct()], cancellationToken);
        List<VendorPortalJob> jobs = [];
        foreach (var row in rows)
        {
            var order = work[row.WorkOrderId];
            jobs.Add(new VendorPortalJob(
                row.Id, order.Number, order.Title, row.Instructions, row.Status, [.. paths[order.PlaceId].Select(step => step.Name)],
                order.AssetName, row.DispatchedAt, row.ResponseDueAt, row.ServiceDueAt, row.PlannedArrivalAt,
                row.SubmittedAt, row.ReturnReason, [.. updates[row.Id]], [.. shared[row.Id]], row.Version));
        }

        return jobs;
    }

    private static VendorPortalFile ToItem(VendorFile link, StoredFile file) => new(
        file.Id, file.Name, file.ContentType, file.Size, link.Source == VendorSource.Portal, file.ScanState, link.AddedAt);

    private static void Check(NewVendorPortalUpdate update)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Enum.IsDefined(update.Step))
        {
            errors["step"] = ["not_supported"];
        }

        // The reason of a refusal is also the reason why the job closed, which is shorter.
        if (update.Step == VendorPortalStep.Decline)
        {
            errors.CheckText("text", update.Text, Lengths.Reason);
        }
        else if (update.Step == VendorPortalStep.ReportProgress)
        {
            errors.CheckText("text", update.Text, Lengths.Comment);
        }
        else
        {
            errors.CheckOptionalText("text", update.Text, Lengths.Comment);
        }

        if (update.Step == VendorPortalStep.PlanArrival && update.PlannedArrivalAt is null)
        {
            errors["plannedArrivalAt"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
    }
}
