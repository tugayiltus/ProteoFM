using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.Vendors;

/// <param name="Instructions">What the vendor reads about the job. The description of the work does not go out.</param>
/// <param name="InternalNote">A note of the organization about the outside service. The vendor never gets it.</param>
/// <param name="AccessIds">People of the vendor who work on this job from now on. May be empty.</param>
public sealed record NewVendorJob(
    [property: JsonRequired] Guid VendorId, [property: JsonRequired] Guid ContractId,
    [property: JsonRequired] string Instructions, string? InternalNote,
    [property: JsonRequired] IReadOnlyList<Guid> AccessIds);

public sealed record VendorJobNote(string? Note, [property: JsonRequired] int Version);

public sealed record NewServiceNote([property: JsonRequired] string Text);

public sealed record VendorFileShare([property: JsonRequired] Guid FileId);

public sealed record NewVendorRating([property: JsonRequired] int Score, string? Comment);

/// <param name="Source">Tells a word of the vendor from what the organization wrote down itself.</param>
public sealed record VendorUpdateItem(
    Guid Id, VendorUpdateKind Kind, VendorSource Source, string? Text, DateTimeOffset? PlannedArrivalAt,
    string? RecordedByName, DateTimeOffset RecordedAt);

public sealed record VendorFileItem(Guid FileId, string Name, VendorSource Source, DateTimeOffset AddedAt);

public sealed record VendorRatingItem(int Score, string? Comment, string? RatedByName, DateTimeOffset RatedAt);

/// <summary>A job as the organization sees it.</summary>
/// <param name="InternalNote">Only for people who manage work at the site.</param>
public sealed record VendorJobItem(
    Guid Id, Guid WorkOrderId, NamedReference Vendor, Guid ContractId, VendorJobStatus Status, string Instructions,
    string? InternalNote, DateTimeOffset DispatchedAt, DateTimeOffset? ResponseDueAt, DateTimeOffset? ServiceDueAt,
    DateTimeOffset? RespondedAt, DateTimeOffset? PlannedArrivalAt, DateTimeOffset? SubmittedAt, string? ReturnReason,
    DateTimeOffset? ClosedAt, string? CloseReason, IReadOnlyList<VendorUpdateItem> Updates,
    IReadOnlyList<VendorFileItem> Files, VendorRatingItem? Rating, int Version);

/// <summary>
/// Gives work to vendors and follows it, for the people of the organization. Everything starts from work that the person
/// sees, so hidden work can neither be given away nor be found through a vendor.
/// </summary>
public sealed class VendorJobService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders, IdempotencyGuard idempotency,
    EventRecorder events, PermitGate permits, TimeProvider clock)
{
    internal const int MostFiles = 20;
    private const int MostAccesses = 50;
    private const string VersionConflict = "version.conflict";

    public Task<IReadOnlyList<VendorJobItem>> ListAsync(
        ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await workOrders.FindAsync(grants, active.UserId, workOrderId, token);
            var rows = await context.VendorJobs.AsNoTracking().Where(row => row.WorkOrderId == workOrderId)
                .OrderByDescending(row => row.DispatchedAt).ThenByDescending(row => row.Id).ToListAsync(token);
            return await DescribeAsync(rows, Manages(grants, work), token);
        }, cancellationToken);
    }

    /// <summary>
    /// Gives a piece of work to a vendor under a contract that holds today. Work of a sensitive category stays inside: its
    /// circle is a team of the organization, and nobody from outside is in one (ADR-0063).
    /// </summary>
    public Task<VendorJobItem> DispatchAsync(
        ActiveSession active, Guid workOrderId, NewVendorJob job, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(job);
        Check(job);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var work = await LockWorkAsync(active, grants, workOrderId, token);
            WorkOrderRefusals.RefuseSample(work);
            await context.ShareCategoryAsync(work.CategoryId, token);
            if (await context.IsSensitiveAsync(work.CategoryId, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "vendor_job.sensitive_work");
            }

            if (!await context.WorkForVendors().AnyAsync(row => row.Id == workOrderId, token))
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            await CheckVendorAsync(job, work, token);
            var today = await context.TodayAsync(clock, token);
            var contract = await context.ContractsOn(today).SingleOrDefaultAsync(
                row => row.Id == job.ContractId && row.VendorId == job.VendorId, token)
                ?? throw new RejectedException(RejectionKind.Conflict, "vendor_contract.not_open");
            var now = clock.GetUtcNow();
            var row = new VendorJob
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = work.FacilityId,
                WorkOrderId = workOrderId,
                VendorId = job.VendorId,
                ContractId = contract.Id,
                Instructions = job.Instructions.Trim(),
                InternalNote = Trim(job.InternalNote),
                DispatchedAt = now,
                ResponseDueAt = DueAfter(now, contract.ResponseMinutes),
                ServiceDueAt = DueAfter(now, contract.ServiceMinutes),
            };
            context.Add(row);
            context.AddRange(job.AccessIds.Select(id => new VendorAccessJob
            {
                TenantId = active.TenantId,
                VendorId = job.VendorId,
                AccessId = id,
                JobId = row.Id,
            }));
            return await SaveAsync(
                active, row, "work_order.vendor_dispatched", key, location, "vendor_job.already_open", token);
        }, cancellationToken);
    }

    /// <summary>Changes the note about the outside service that stays inside the organization.</summary>
    public Task<VendorJobItem> SetInternalNoteAsync(
        ActiveSession active, Guid id, VendorJobNote note, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(note);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", note.Note, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, note.Version, "work_order.vendor_note_changed", key, location, (row, _) =>
        {
            row.InternalNote = Trim(note.Note);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>
    /// Writes down what an outside service did or said without the portal. It names who wrote it, and the vendor does not
    /// see it.
    /// </summary>
    public Task<VendorJobItem> AddServiceNoteAsync(
        ActiveSession active, Guid id, NewServiceNote note, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(note);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("text", note.Text, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, version: null, "work_order.vendor_note_added", key, location, (row, _) =>
        {
            context.Add(new VendorUpdate
            {
                Id = Guid.CreateVersion7(),
                TenantId = row.TenantId,
                VendorId = row.VendorId,
                JobId = row.Id,
                Kind = VendorUpdateKind.ServiceNote,
                Source = VendorSource.Organization,
                Text = note.Text.Trim(),
                RecordedBy = active.UserId,
                RecordedAt = clock.GetUtcNow(),
            });
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Asks the vendor to go on, because what was submitted is not enough yet.</summary>
    public Task<VendorJobItem> ReturnAsync(
        ActiveSession active, Guid id, VendorEnd change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        CheckReason(change);
        return ChangeAsync(active, id, change.Version, "work_order.vendor_returned", key, location, async (row, token) =>
        {
            Require(row.Status == VendorJobStatus.Submitted);
            row.Status = await permits.NeedsPermitAsync(row.WorkOrderId, token)
                ? VendorJobStatus.Accepted
                : VendorJobStatus.InProgress;
            row.ReturnReason = change.Reason.Trim();
            row.SubmittedAt = null;
        }, cancellationToken);
    }

    /// <summary>
    /// Accepts what the vendor did. A vendor without the portal submits nothing, so every open job can be completed. The work
    /// itself goes on its own way.
    /// </summary>
    public Task<VendorJobItem> CompleteAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken) =>
        ChangeAsync(active, id, version, "work_order.vendor_completed", key, location, (row, _) =>
        {
            Require(row.ClosedAt is null);
            row.Status = VendorJobStatus.Completed;
            row.ClosedAt = clock.GetUtcNow();
            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>Takes the job back. Reading, writing and files end for the vendor with this transaction.</summary>
    public Task<VendorJobItem> CancelAsync(
        ActiveSession active, Guid id, VendorEnd change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        CheckReason(change);
        return ChangeAsync(active, id, change.Version, "work_order.vendor_cancelled", key, location, (row, _) =>
        {
            Require(row.ClosedAt is null);
            row.Status = VendorJobStatus.Cancelled;
            row.ClosedAt = clock.GetUtcNow();
            row.CloseReason = change.Reason.Trim();
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Shows one file of the work to the vendor. No file goes out without this step.</summary>
    public Task<VendorJobItem> ShareFileAsync(
        ActiveSession active, Guid id, VendorFileShare share, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(share);
        return ChangeAsync(active, id, version: null, "work_order.vendor_file_shared", key, location, async (row, token) =>
        {
            Require(row.ClosedAt is null);
            if (!await context.Files.AnyAsync(
                file => file.Id == share.FileId && file.WorkOrderId == row.WorkOrderId, token))
            {
                throw FieldChecks.NotSupported("fileId");
            }

            if (await context.VendorFiles.AnyAsync(link => link.JobId == id && link.FileId == share.FileId, token))
            {
                return;
            }

            await RequireRoomAsync(context, id, VendorSource.Organization, token);
            context.Add(new VendorFile
            {
                TenantId = row.TenantId,
                VendorId = row.VendorId,
                JobId = id,
                FileId = share.FileId,
                Source = VendorSource.Organization,
                AddedAt = clock.GetUtcNow(),
            });
        }, cancellationToken);
    }

    /// <summary>Hides a shared file again. What the vendor added itself stays with the job.</summary>
    public Task<VendorJobItem> StopSharingAsync(
        ActiveSession active, Guid id, Guid fileId, CancellationToken cancellationToken) =>
        ChangeAsync(
            active, id, version: null, "work_order.vendor_file_hidden", key: null, string.Empty, async (_, token) =>
            {
                if (await context.VendorFiles
                    .Where(link => link.JobId == id && link.FileId == fileId && link.Source == VendorSource.Organization)
                    .ExecuteDeleteAsync(token) == 0)
                {
                    throw VendorRefusals.NotFound();
                }
            }, cancellationToken);

    /// <summary>Rates a finished job once. The vendor neither writes nor reads it.</summary>
    public Task<VendorJobItem> RateAsync(
        ActiveSession active, Guid id, NewVendorRating rating, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(rating);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("comment", rating.Comment, Lengths.Comment);
        if (rating.Score is < VendorRating.Worst or > VendorRating.Best)
        {
            errors["score"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, version: null, "work_order.vendor_rated", key, location, async (row, token) =>
        {
            if (row.Status != VendorJobStatus.Completed)
            {
                throw new RejectedException(RejectionKind.Conflict, "vendor_job.not_finished");
            }

            if (await context.VendorRatings.AnyAsync(known => known.JobId == id, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "vendor_job.already_rated");
            }

            context.Add(new VendorRating
            {
                Id = Guid.CreateVersion7(),
                TenantId = row.TenantId,
                VendorId = row.VendorId,
                JobId = id,
                Score = rating.Score,
                Comment = Trim(rating.Comment),
                RatedBy = active.UserId,
                RatedAt = clock.GetUtcNow(),
            });
        }, cancellationToken);
    }

    /// <summary>Runs under the lock of the work, so two files at once cannot pass the limit.</summary>
    internal static async Task RequireRoomAsync(
        ProteoDbContext context, Guid jobId, VendorSource source, CancellationToken cancellationToken)
    {
        if (await context.VendorFiles.CountAsync(
            link => link.JobId == jobId && link.Source == source, cancellationToken) >= MostFiles)
        {
            throw new RejectedException(RejectionKind.Conflict, "vendor_job.too_many_files");
        }
    }

    /// <param name="version">What the person saw. Null for a step that only adds something.</param>
    private Task<VendorJobItem> ChangeAsync(
        ActiveSession active, Guid id, int? version, string action, WriteKey? key, string location,
        Func<VendorJob, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var workId = await context.VendorJobs.Where(row => row.Id == id).Select(row => (Guid?)row.WorkOrderId)
                .SingleOrDefaultAsync(token) ?? throw VendorRefusals.NotFound();
            await LockWorkAsync(active, grants, workId, token);
            var row = await context.LockVendorJobAsync(id, token);
            VendorRefusals.RequireVersion(row.Version, version ?? row.Version);
            await change(row, token);
            row.Version++;
            return await SaveAsync(active, row, action, key, location, VersionConflict, token);
        }, cancellationToken);
    }

    private async Task<WorkOrder> LockWorkAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid id, CancellationToken cancellationToken)
    {
        await context.LockWorkOrderAsync(id, cancellationToken);
        var work = await workOrders.FindAsync(grants, active.UserId, id, cancellationToken);
        return Manages(grants, work) ? work : throw VendorRefusals.Forbidden();
    }

    private static bool Manages(IReadOnlyCollection<AccessGrant> grants, WorkOrder work) =>
        AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId);

    /// <summary>The vendor is in use and works at this site and in this service, and the people belong to it.</summary>
    private async Task CheckVendorAsync(NewVendorJob job, WorkOrder work, CancellationToken cancellationToken)
    {
        var vendor = await context.Vendors.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == job.VendorId && context.VendorSites.Any(
                site => site.VendorId == row.Id && site.FacilityId == work.FacilityId), cancellationToken)
            ?? throw FieldChecks.NotSupported("vendorId");
        if (!vendor.IsActive)
        {
            throw new RejectedException(RejectionKind.Conflict, "vendor.inactive");
        }

        if (await context.VendorCategories.AnyAsync(row => row.VendorId == vendor.Id, cancellationToken)
            && !await context.VendorCategories.AnyAsync(
                row => row.VendorId == vendor.Id && row.CategoryId == work.CategoryId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "vendor.other_service");
        }

        var people = job.AccessIds.ToArray();
        var now = clock.GetUtcNow();
        if (await context.VendorAccesses.CountAsync(
            row => people.Contains(row.Id) && row.VendorId == vendor.Id && row.EndedAt == null && row.ValidUntil > now,
            cancellationToken) != people.Length)
        {
            throw FieldChecks.NotSupported("accessIds");
        }
    }

    private async Task<VendorJobItem> SaveAsync(
        ActiveSession active, VendorJob row, string action, WriteKey? key, string location, string conflict,
        CancellationToken cancellationToken)
    {
        events.Audit(action, WorkOrder.Subject, row.WorkOrderId, active.UserId, new { vendorJobId = row.Id });
        idempotency.Complete(key, location);
        await context.SaveOrRejectAsync(conflict, cancellationToken);
        return (await DescribeAsync([row], isManager: true, cancellationToken))[0];
    }

    private async Task<IReadOnlyList<VendorJobItem>> DescribeAsync(
        List<VendorJob> rows, bool isManager, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var vendorIds = rows.Select(row => row.VendorId).ToArray();
        var vendors = await context.Vendors.Where(row => vendorIds.Contains(row.Id))
            .Select(row => new NamedReference(row.Id, row.Name)).ToDictionaryAsync(row => row.Id, cancellationToken);
        var updates = (await context.VendorUpdates.Where(row => ids.Contains(row.JobId))
            .OrderBy(row => row.RecordedAt).ThenBy(row => row.Id)
            .Select(row => new
            {
                row.JobId,
                Item = new VendorUpdateItem(
                    row.Id, row.Kind, row.Source, row.Text, row.PlannedArrivalAt,
                    context.MemberProfiles.Where(profile => profile.UserId == row.RecordedBy)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                    row.RecordedAt),
            })
            .ToListAsync(cancellationToken)).ToLookup(row => row.JobId, row => row.Item);
        var files = (await context.VendorFiles.Where(row => ids.Contains(row.JobId))
            .OrderBy(row => row.AddedAt).ThenBy(row => row.FileId)
            .Select(row => new
            {
                row.JobId,
                Item = new VendorFileItem(
                    row.FileId, context.Files.Where(file => file.Id == row.FileId).Select(file => file.Name).Single(),
                    row.Source, row.AddedAt),
            })
            .ToListAsync(cancellationToken)).ToLookup(row => row.JobId, row => row.Item);
        var ratings = await context.VendorRatings.Where(row => ids.Contains(row.JobId))
            .Select(row => new
            {
                row.JobId,
                Item = new VendorRatingItem(
                    row.Score, row.Comment,
                    context.MemberProfiles.Where(profile => profile.UserId == row.RatedBy)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                    row.RatedAt),
            })
            .ToDictionaryAsync(row => row.JobId, row => row.Item, cancellationToken);
        return
        [
            .. rows.Select(row => new VendorJobItem(
                row.Id, row.WorkOrderId, vendors[row.VendorId], row.ContractId, row.Status, row.Instructions,
                isManager ? row.InternalNote : null, row.DispatchedAt, row.ResponseDueAt, row.ServiceDueAt,
                row.RespondedAt, row.PlannedArrivalAt, row.SubmittedAt, row.ReturnReason, row.ClosedAt, row.CloseReason,
                [.. updates[row.Id]], [.. files[row.Id]], ratings.GetValueOrDefault(row.Id), row.Version)),
        ];
    }

    private static DateTimeOffset? DueAfter(DateTimeOffset start, int? minutes) =>
        minutes is { } length ? start.AddMinutes(length) : null;

    private static string? Trim(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static void Require(bool fits)
    {
        if (!fits)
        {
            throw VendorRefusals.WrongStatus();
        }
    }

    private static void CheckReason(VendorEnd change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", change.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private static void Check(NewVendorJob job)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("instructions", job.Instructions, Lengths.Description);
        errors.CheckOptionalText("internalNote", job.InternalNote, Lengths.Comment);
        if (job.AccessIds is null)
        {
            errors["accessIds"] = ["required"];
        }
        else if (job.AccessIds.Count > MostAccesses || job.AccessIds.Distinct().Count() != job.AccessIds.Count)
        {
            errors["accessIds"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }
}
