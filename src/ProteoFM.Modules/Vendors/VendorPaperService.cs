using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Vendors;

/// <param name="ValidUntil">The last valid day. Empty for a paper without an end.</param>
/// <param name="NoticeDays">How many days before the end the organization hears of it.</param>
public sealed record NewVendorDocument(
    [property: JsonRequired] VendorDocumentKind Kind, [property: JsonRequired] string Name, DateOnly? ValidUntil,
    int NoticeDays = VendorPaperService.UsualDays);

/// <summary>The same paper with a later end, for example an insurance that goes on.</summary>
public sealed record VendorDocumentRenewal(
    DateOnly? ValidUntil, [property: JsonRequired] int NoticeDays, [property: JsonRequired] int Version);

public sealed record VendorDocumentItem(
    Guid Id, VendorDocumentKind Kind, string Name, DateOnly? ValidUntil, int NoticeDays, bool IsExpired, FileItem? File,
    int Version);

/// <param name="ResponseMinutes">How long the vendor may take to answer a job. Empty without such a target.</param>
/// <param name="ServiceMinutes">How long the vendor may take to finish it.</param>
public sealed record NewVendorContract(
    [property: JsonRequired] string Name, string? Number, [property: JsonRequired] DateOnly StartsOn,
    [property: JsonRequired] DateOnly EndsOn, int? ResponseMinutes, int? ServiceMinutes,
    int NoticeDays = VendorPaperService.UsualDays);

public sealed record VendorContractChange(
    [property: JsonRequired] NewVendorContract Values, [property: JsonRequired] int Version);

public sealed record VendorEnd([property: JsonRequired] string Reason, [property: JsonRequired] int Version);

/// <param name="IsOpen">True when the vendor may work under it today.</param>
public sealed record VendorContractItem(
    Guid Id, string Name, string? Number, DateOnly StartsOn, DateOnly EndsOn, int? ResponseMinutes, int? ServiceMinutes,
    int NoticeDays, DateTimeOffset? EndedAt, string? EndReason, bool IsOpen, int Version);

/// <summary>Keeps the documents and contracts of vendors. Each has an end and a notice of its own.</summary>
public sealed class VendorPaperService(
    ProteoDbContext context, OrganizationAccess access, FileService files, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    internal const int UsualDays = 30;
    private const int MostDays = 365;
    private const int MostMinutes = 366 * 24 * 60;
    private const string VersionConflict = "version.conflict";

    public Task<Page<VendorDocumentItem>> ListDocumentsAsync(
        ActiveSession active, Guid vendorId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return ReadAsync(active, vendorId, async token =>
        {
            var rows = context.VendorDocuments.AsNoTracking()
                .Where(row => row.VendorId == vendorId && row.WithdrawnAt == null);
            var found = await rows.OrderBy(row => row.ValidUntil == null).ThenBy(row => row.ValidUntil).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<VendorDocumentItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<VendorDocumentItem> AddDocumentAsync(
        ActiveSession active, Guid vendorId, NewVendorDocument document, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(document);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", document.Name, Lengths.Name);
        CheckDays(errors, document.NoticeDays);
        if (!Enum.IsDefined(document.Kind))
        {
            errors["kind"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, vendorId, key, async token =>
        {
            var row = new VendorDocument
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                VendorId = vendorId,
                Kind = document.Kind,
                Name = document.Name.Trim(),
                ValidUntil = document.ValidUntil,
                NoticeDays = document.NoticeDays,
                NextNoticeAt = await NoticeAsync(document.ValidUntil, document.NoticeDays, token),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            return await SaveAsync(active, row, "vendor.document_added", key, collection, token);
        }, cancellationToken);
    }

    public Task<VendorDocumentItem> RenewDocumentAsync(
        ActiveSession active, Guid vendorId, Guid id, VendorDocumentRenewal renewal, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(renewal);
        var errors = new Dictionary<string, string[]>();
        CheckDays(errors, renewal.NoticeDays);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, vendorId, key, async token =>
        {
            var row = await LockDocumentAsync(vendorId, id, renewal.Version, token);
            row.ValidUntil = renewal.ValidUntil;
            row.NoticeDays = renewal.NoticeDays;
            row.NextNoticeAt = await NoticeAsync(renewal.ValidUntil, renewal.NoticeDays, token);
            row.Version++;
            return await SaveAsync(active, row, "vendor.document_renewed", key, collection, token);
        }, cancellationToken);
    }

    /// <summary>The paper leaves the list and is not watched any more. The record of it stays.</summary>
    public Task<VendorDocumentItem> WithdrawDocumentAsync(
        ActiveSession active, Guid vendorId, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, vendorId, key, async token =>
        {
            var row = await LockDocumentAsync(vendorId, id, version, token);
            row.WithdrawnAt = clock.GetUtcNow();
            row.NextNoticeAt = null;
            row.Version++;
            return await SaveAsync(active, row, "vendor.document_withdrawn", key, collection, token);
        }, cancellationToken);
    }

    /// <summary>Adds the scan of a document. A newer scan takes the place of the one before.</summary>
    public async Task<FileItem> AddFileAsync(
        ActiveSession active, Guid vendorId, Guid id, Upload upload, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(active, Permission.ManageVendors, async (scope, token) =>
        {
            if (!await context.ManagesVendorAsync(scope, vendorId, token)
                || !await context.VendorDocuments.AnyAsync(
                    row => row.Id == id && row.VendorId == vendorId && row.WithdrawnAt == null, token))
            {
                throw VendorRefusals.NotFound();
            }

            return FileService.CheckType(upload, FilePurpose.Vendor);
        }, cancellationToken);
        return await files.StoreAsync(
            active.TenantId, active.UserId, new FileService.FileOwner(FilePurpose.Vendor), upload,
            (file, token) => WriteAsync(active, vendorId, key, async inner =>
            {
                var row = await LockDocumentAsync(vendorId, id, version: null, inner);
                var before = row.FileId;
                context.Add(file);
                row.FileId = file.Id;
                await context.SaveChangesAsync(inner);
                if (before is { } old)
                {
                    await files.RemoveVendorFileAsync(old, inner);
                }

                events.Audit(
                    "vendor.document_file_added", Vendor.Subject, vendorId, active.UserId,
                    new { documentId = id, fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return await files.DescribeAsync(file, inner);
            }, token),
            cancellationToken);
    }

    public Task<Page<VendorContractItem>> ListContractsAsync(
        ActiveSession active, Guid vendorId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return ReadAsync(active, vendorId, async token =>
        {
            var rows = context.VendorContracts.AsNoTracking().Where(row => row.VendorId == vendorId);
            var found = await rows.OrderByDescending(row => row.EndsOn).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var today = await context.TodayAsync(clock, token);
            return new Page<VendorContractItem>([.. found.Select(row => ToItem(row, today))], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<VendorContractItem> AddContractAsync(
        ActiveSession active, Guid vendorId, NewVendorContract contract, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(contract);
        Check(contract);
        return WriteAsync(active, vendorId, key, async token =>
        {
            var row = new VendorContract
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                VendorId = vendorId,
                Name = contract.Name,
                StartsOn = contract.StartsOn,
                EndsOn = contract.EndsOn,
                NoticeDays = contract.NoticeDays,
                CreatedAt = clock.GetUtcNow(),
            };
            await ApplyAsync(row, contract, token);
            context.Add(row);
            return await SaveAsync(active, row, "vendor.contract_added", key, collection, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Changes a contract that nobody ended. A later last day is a renewal and starts a new notice. The targets of jobs that
    /// were given already stay as they were promised.
    /// </summary>
    public Task<VendorContractItem> UpdateContractAsync(
        ActiveSession active, Guid vendorId, Guid id, VendorContractChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(change.Values);
        Check(change.Values);
        return WriteAsync(active, vendorId, key, async token =>
        {
            var row = await LockContractAsync(vendorId, id, change.Version, token);
            await ApplyAsync(row, change.Values, token);
            row.Version++;
            return await SaveAsync(active, row, "vendor.contract_changed", key, collection, token);
        }, cancellationToken);
    }

    /// <summary>Ends a contract now, before its last day. All jobs under it close for the vendor at once.</summary>
    public Task<VendorContractItem> EndContractAsync(
        ActiveSession active, Guid vendorId, Guid id, VendorEnd end, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(end);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", end.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, vendorId, key, async token =>
        {
            var row = await LockContractAsync(vendorId, id, end.Version, token);
            row.EndedAt = clock.GetUtcNow();
            row.EndReason = end.Reason.Trim();
            row.NextNoticeAt = null;
            row.Version++;
            return await SaveAsync(active, row, "vendor.contract_ended", key, collection, token);
        }, cancellationToken);
    }

    /// <summary>Whether this file is the scan of a document that the person may read.</summary>
    internal static Task<bool> HasFileAsync(
        ProteoDbContext context, AccessScope scope, Guid fileId, CancellationToken cancellationToken) =>
        context.VendorDocuments.AnyAsync(
            row => row.FileId == fileId && row.WithdrawnAt == null
                && context.VendorsIn(scope).Any(vendor => vendor.Id == row.VendorId), cancellationToken);

    private Task<T> ReadAsync<T>(
        ActiveSession active, Guid vendorId, Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewVendors, async (scope, token) =>
            await context.VendorsIn(scope).AnyAsync(row => row.Id == vendorId, token)
                ? await read(token)
                : throw VendorRefusals.NotFound(), cancellationToken);

    /// <summary>
    /// Holds the organization alone. A person of the vendor shares it for each write, so an end and a write from outside
    /// never pass each other (ADR-0063).
    /// </summary>
    private Task<T> WriteAsync<T>(
        ActiveSession active, Guid vendorId, WriteKey? key, Func<CancellationToken, Task<T>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageVendors, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageVendors, token);
            await context.LockVendorAsync(scope, vendorId, token);
            return await change(token);
        }, cancellationToken);

    /// <param name="version">What the person saw. Null for a step that does not depend on it.</param>
    private async Task<VendorDocument> LockDocumentAsync(
        Guid vendorId, Guid id, int? version, CancellationToken cancellationToken)
    {
        var row = await context.VendorDocuments
            .FromSql($"SELECT * FROM org.vendor_documents WHERE id = {id} AND vendor_id = {vendorId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken) ?? throw VendorRefusals.NotFound();
        VendorRefusals.RequireVersion(row.Version, version ?? row.Version);
        return row.WithdrawnAt is null ? row : throw VendorRefusals.NotFound();
    }

    private async Task<VendorContract> LockContractAsync(
        Guid vendorId, Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await context.VendorContracts
            .FromSql($"SELECT * FROM org.vendor_contracts WHERE id = {id} AND vendor_id = {vendorId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken) ?? throw VendorRefusals.NotFound();
        VendorRefusals.RequireVersion(row.Version, version);
        return row.EndedAt is null ? row : throw new RejectedException(RejectionKind.Conflict, "vendor_contract.ended");
    }

    /// <summary>One that is over already needs no notice before its end: the list shows it as expired.</summary>
    private async Task<DateTimeOffset?> NoticeAsync(DateOnly? lastDay, int days, CancellationToken cancellationToken)
    {
        if (lastDay is not { } day)
        {
            return null;
        }

        var zone = await context.FindOrganizationZoneAsync(cancellationToken);
        return day < zone.DayOf(clock.GetUtcNow()) ? null : zone.NoticeOn(day.AddDays(-days));
    }

    private async Task ApplyAsync(VendorContract row, NewVendorContract values, CancellationToken cancellationToken)
    {
        row.Name = values.Name.Trim();
        row.Number = string.IsNullOrWhiteSpace(values.Number) ? null : values.Number.Trim();
        row.StartsOn = values.StartsOn;
        row.EndsOn = values.EndsOn;
        row.ResponseMinutes = values.ResponseMinutes;
        row.ServiceMinutes = values.ServiceMinutes;
        row.NoticeDays = values.NoticeDays;
        row.NextNoticeAt = await NoticeAsync(values.EndsOn, values.NoticeDays, cancellationToken);
    }

    private async Task<VendorDocumentItem> SaveAsync(
        ActiveSession active, VendorDocument row, string action, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        events.Audit(action, Vendor.Subject, row.VendorId, active.UserId, new { documentId = row.Id });
        idempotency.Complete(key, $"{collection}/{row.Id}");
        await context.SaveOrRejectAsync(VersionConflict, cancellationToken);
        return (await DescribeAsync([row], cancellationToken))[0];
    }

    private async Task<VendorContractItem> SaveAsync(
        ActiveSession active, VendorContract row, string action, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        events.Audit(action, Vendor.Subject, row.VendorId, active.UserId, new { contractId = row.Id });
        idempotency.Complete(key, $"{collection}/{row.Id}");
        await context.SaveOrRejectAsync(VersionConflict, cancellationToken);
        return ToItem(row, await context.TodayAsync(clock, cancellationToken));
    }

    private async Task<List<VendorDocumentItem>> DescribeAsync(
        List<VendorDocument> rows, CancellationToken cancellationToken)
    {
        var today = await context.TodayAsync(clock, cancellationToken);
        var ids = rows.Select(row => row.FileId).OfType<Guid>().ToArray();
        var found = await context.Files.AsNoTracking().Where(file => ids.Contains(file.Id)).ToListAsync(cancellationToken);
        var scans = new Dictionary<Guid, FileItem>();
        foreach (var file in found)
        {
            scans[file.Id] = await files.DescribeAsync(file, cancellationToken);
        }

        return
        [
            .. rows.Select(row => new VendorDocumentItem(
                row.Id, row.Kind, row.Name, row.ValidUntil, row.NoticeDays, row.ValidUntil < today,
                row.FileId is { } fileId ? scans.GetValueOrDefault(fileId) : null, row.Version)),
        ];
    }

    private static VendorContractItem ToItem(VendorContract row, DateOnly today) => new(
        row.Id, row.Name, row.Number, row.StartsOn, row.EndsOn, row.ResponseMinutes, row.ServiceMinutes, row.NoticeDays,
        row.EndedAt, row.EndReason, row.EndedAt is null && row.StartsOn <= today && row.EndsOn >= today, row.Version);

    private static void Check(NewVendorContract values)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", values.Name, Lengths.Name);
        errors.CheckOptionalText("number", values.Number, Lengths.Code);
        CheckDays(errors, values.NoticeDays);
        if (values.EndsOn < values.StartsOn)
        {
            errors["endsOn"] = ["not_supported"];
        }

        if (values.ResponseMinutes is < 1 or > MostMinutes)
        {
            errors["responseMinutes"] = ["not_supported"];
        }

        if (values.ServiceMinutes is < 1 or > MostMinutes)
        {
            errors["serviceMinutes"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static void CheckDays(Dictionary<string, string[]> errors, int days)
    {
        if (days is < 0 or > MostDays)
        {
            errors["noticeDays"] = ["not_supported"];
        }
    }
}
