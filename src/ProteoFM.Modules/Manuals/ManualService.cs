using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Manuals;

/// <param name="Edition">The version as it is printed on the manual.</param>
/// <param name="StartsOn">The first day on which it is in force.</param>
/// <param name="EndsOn">The first day on which it is not in force any more.</param>
/// <param name="PageCount">How many pages the file has, when the person knows it.</param>
public sealed record NewManual(
    [property: JsonRequired] string Title, [property: JsonRequired] string Manufacturer,
    [property: JsonRequired] string Model, [property: JsonRequired] string Edition,
    [property: JsonRequired] DateOnly StartsOn, DateOnly? EndsOn = null, int? PageCount = null);

/// <summary>The next edition of the same manual. It ends the one before on the day on which it starts.</summary>
/// <param name="Version">Of the edition that it replaces.</param>
/// <param name="Title">Empty keeps the title.</param>
public sealed record NewManualEdition(
    [property: JsonRequired] int Version, [property: JsonRequired] string Edition,
    [property: JsonRequired] DateOnly StartsOn, DateOnly? EndsOn = null, int? PageCount = null, string? Title = null);

public sealed record ManualWithdrawal([property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <param name="IsInForce">Whether it is in force today in the time zone of the organization.</param>
/// <param name="File">Empty until somebody adds the PDF.</param>
/// <param name="ReplacedById">The edition that took its place.</param>
public sealed record ManualItem(
    Guid Id, Guid SeriesId, string Title, string Manufacturer, string Model, string Edition, DateOnly StartsOn,
    DateOnly? EndsOn, int? PageCount, bool IsInForce, FileItem? File, Guid? ReplacedById, DateTimeOffset? WithdrawnAt,
    string? WithdrawalReason, int Version);

/// <param name="Reason">The error code that says why no step can come from a manual. Empty when one can be used.</param>
/// <param name="Manuals">Those of exactly this manufacturer and model that are in force.</param>
public sealed record AssetManuals(
    string? Manufacturer, string? Model, string? Reason, IReadOnlyList<ManualItem> Manuals);

/// <param name="Manufacturer">Exactly this one.</param>
/// <param name="Model">Exactly this one.</param>
/// <param name="SeriesId">All editions of one manual.</param>
public sealed record ManualFilter(
    string? Search, string? Manufacturer, string? Model, Guid? SeriesId, bool? IsInForce);

/// <summary>
/// Keeps the manuals of the manufacturers with their editions. Whoever writes the procedures of the organization keeps them,
/// and whoever sees assets reads them (ADR-0086). Nothing here needs the assistance to be on.
/// </summary>
public sealed class ManualService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, FileService files,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    internal const int MostPages = 10_000;
    private const string EditionTaken = "manual.edition_taken";
    private const string Withdrawn = "manual.withdrawn";
    private const string HasFile = "manual.has_file";

    public Task<Page<ManualItem>> ListAsync(
        ActiveSession active, ManualFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (_, token) =>
        {
            var today = await context.TodayAsync(clock, token);
            var rows = Narrow(context.Manuals.AsNoTracking(), filter, today);
            var found = await rows.OrderBy(row => row.Manufacturer).ThenBy(row => row.Model).ThenBy(row => row.Title)
                .ThenByDescending(row => row.StartsOn).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ManualItem>(await DescribeAsync(found, today, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ManualItem> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (_, token) => await DescribeAsync(
            await context.Manuals.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token)
            ?? throw ManualRefusals.NotFound(), token), cancellationToken);

    /// <summary>The manuals that fit an asset, or the reason why there is none.</summary>
    public Task<AssetManuals> ListForAssetAsync(ActiveSession active, Guid assetId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var today = await context.TodayAsync(clock, token);
            var match = await context.MatchManualsAsync(asset, today, token);
            return new AssetManuals(
                asset.Brand, asset.Model, match.Reason, await DescribeAsync(match.InForce, today, token));
        }, cancellationToken);

    public Task<ManualItem> CreateAsync(
        ActiveSession active, NewManual manual, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(manual);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("title", manual.Title, Lengths.Name);
        errors.CheckText("manufacturer", manual.Manufacturer, Lengths.Name);
        errors.CheckText("model", manual.Model, Lengths.Name);
        Check(errors, manual.Edition, manual.StartsOn, manual.EndsOn, manual.PageCount);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, collection, _ =>
        {
            var id = Guid.CreateVersion7();
            var row = new Manual
            {
                Id = id,
                TenantId = active.TenantId,
                SeriesId = id,
                Title = manual.Title.Trim(),
                Manufacturer = manual.Manufacturer.Trim(),
                Model = manual.Model.Trim(),
                Edition = manual.Edition.Trim(),
                StartsOn = manual.StartsOn,
                EndsOn = manual.EndsOn,
                PageCount = manual.PageCount,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("manual.created", Manual.Subject, id, active.UserId);
            return Task.FromResult(row);
        }, cancellationToken);
    }

    /// <summary>
    /// Adds the next edition and ends the one before. A withdrawn edition can have one too, for example after a wrong file.
    /// </summary>
    public Task<ManualItem> AddEditionAsync(
        ActiveSession active, Guid id, NewManualEdition edition, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(edition);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("title", edition.Title, Lengths.Name);
        Check(errors, edition.Edition, edition.StartsOn, edition.EndsOn, edition.PageCount);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, collection, async token =>
        {
            var before = await LockAsync(id, edition.Version, token);
            if (before.ReplacedById is not null)
            {
                throw ManualRefusals.Conflict("manual.replaced");
            }

            if (edition.StartsOn < before.StartsOn)
            {
                throw FieldChecks.NotSupported("startsOn");
            }

            var row = new Manual
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                SeriesId = before.SeriesId,
                Title = string.IsNullOrWhiteSpace(edition.Title) ? before.Title : edition.Title.Trim(),
                Manufacturer = before.Manufacturer,
                Model = before.Model,
                Edition = edition.Edition.Trim(),
                StartsOn = edition.StartsOn,
                EndsOn = edition.EndsOn,
                PageCount = edition.PageCount,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            before.ReplacedById = row.Id;
            EndOn(before, edition.StartsOn);
            before.Version++;
            await ForgetReviewsAsync(id, token);
            events.Audit("manual.replaced", Manual.Subject, id, active.UserId, new { replacedById = row.Id });
            return row;
        }, cancellationToken);
    }

    /// <summary>Takes a manual out of force at once. It stays readable, because steps can lead to it.</summary>
    public Task<ManualItem> WithdrawAsync(
        ActiveSession active, Guid id, ManualWithdrawal withdrawal, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(withdrawal);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", withdrawal.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, collection, async token =>
        {
            var row = await LockAsync(id, withdrawal.Version, token);
            if (row.WithdrawnAt is not null)
            {
                throw ManualRefusals.Conflict(Withdrawn);
            }

            row.WithdrawnAt = clock.GetUtcNow();
            row.WithdrawalReason = withdrawal.Reason.Trim();
            EndOn(row, await context.TodayAsync(clock, token));
            row.Version++;
            await ForgetReviewsAsync(id, token);
            events.Audit("manual.withdrawn", Manual.Subject, id, active.UserId);
            return row;
        }, cancellationToken);
    }

    /// <summary>Adds the PDF. An edition takes one, because a source has to lead to the same words for ever.</summary>
    public async Task<FileItem> AddFileAsync(
        ActiveSession active, Guid id, Upload upload, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        await access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            CheckFree(await context.Manuals.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token));
            return FileService.CheckType(upload, FilePurpose.Manual);
        }, cancellationToken);
        return await files.StoreAsync(
            active.TenantId, active.UserId, new FileService.FileOwner(FilePurpose.Manual), upload,
            (file, token) => access.ExecuteAsync(active, Permission.ManageCategories, async inner =>
            {
                await idempotency.EnterAsync(key, inner);
                var row = CheckFree(await FindLockedAsync(id, inner));
                context.Add(file);
                row.FileId = file.Id;
                events.Audit("manual.file_added", Manual.Subject, id, active.UserId, new { fileId = file.Id });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(inner);
                return await files.DescribeAsync(file, inner);
            }, token),
            cancellationToken);
    }

    /// <summary>Whoever reads manuals opens their files, also of an edition that is not in force any more.</summary>
    internal static Task<bool> HasFileAsync(ProteoDbContext context, Guid fileId, CancellationToken cancellationToken) =>
        context.Manuals.AnyAsync(row => row.FileId == fileId, cancellationToken);

    internal async Task<IReadOnlyList<ManualItem>> DescribeAsync(
        IReadOnlyList<Manual> rows, DateOnly today, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.FileId).OfType<Guid>().ToList();
        var stored = await context.Files.AsNoTracking().Where(file => ids.Contains(file.Id)).ToListAsync(cancellationToken);
        var described = new Dictionary<Guid, FileItem>();
        foreach (var file in stored)
        {
            described[file.Id] = await files.DescribeAsync(file, cancellationToken);
        }

        return
        [
            .. rows.Select(row => new ManualItem(
                row.Id, row.SeriesId, row.Title, row.Manufacturer, row.Model, row.Edition, row.StartsOn, row.EndsOn,
                row.PageCount, row.IsInForce(today), row.FileId is { } fileId ? described[fileId] : null, row.ReplacedById,
                row.WithdrawnAt, row.WithdrawalReason, row.Version)),
        ];
    }

    private async Task<ManualItem> DescribeAsync(Manual row, CancellationToken cancellationToken) =>
        (await DescribeAsync([row], await context.TodayAsync(clock, cancellationToken), cancellationToken))[0];

    private Task<ManualItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<Manual>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var row = await change(token);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync(EditionTaken, token);
            return await DescribeAsync(row, token);
        }, cancellationToken);

    /// <summary>Whoever confirmed the steps did not know of this change, so somebody has to look at them again.</summary>
    private Task<int> ForgetReviewsAsync(Guid id, CancellationToken cancellationToken) =>
        context.ProcedureSources.Where(source => source.ManualId == id && source.ReviewedAt != null).ExecuteUpdateAsync(
            source => source.SetProperty(row => row.ReviewedAt, (DateTimeOffset?)null)
                .SetProperty(row => row.ReviewedBy, (Guid?)null),
            cancellationToken);

    private Task<Manual?> FindLockedAsync(Guid id, CancellationToken cancellationToken) =>
        context.Manuals.FromSql($"SELECT * FROM org.manuals WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<Manual> LockAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await FindLockedAsync(id, cancellationToken) ?? throw ManualRefusals.NotFound();
        return row.Version == version ? row : throw ManualRefusals.Conflict("version.conflict");
    }

    private static Manual CheckFree(Manual? row) => row switch
    {
        null => throw ManualRefusals.NotFound(),
        { WithdrawnAt: not null } => throw ManualRefusals.Conflict(Withdrawn),
        { FileId: not null } => throw ManualRefusals.Conflict(HasFile),
        _ => row,
    };

    /// <summary>Never moves an end to a later day, and never before the start.</summary>
    private static void EndOn(Manual row, DateOnly day)
    {
        var end = day < row.StartsOn ? row.StartsOn : day;
        row.EndsOn = row.EndsOn is { } known && known < end ? known : end;
    }

    private static void Check(
        Dictionary<string, string[]> errors, string? edition, DateOnly startsOn, DateOnly? endsOn, int? pageCount)
    {
        errors.CheckText("edition", edition, Lengths.Name);
        if (endsOn <= startsOn)
        {
            errors["endsOn"] = ["invalid"];
        }

        if (pageCount is < 1 or > MostPages)
        {
            errors["pageCount"] = ["not_supported"];
        }
    }

    private static IQueryable<Manual> Narrow(IQueryable<Manual> rows, ManualFilter filter, DateOnly today)
    {
        foreach (var (name, text) in new[] { ("manufacturer", filter.Manufacturer), ("model", filter.Model) })
        {
            if (!FieldChecks.CanBeStored(text))
            {
                throw FieldChecks.NotSupported(name);
            }
        }

        rows = rows.Where(row =>
            (filter.Manufacturer == null || row.Manufacturer == filter.Manufacturer)
            && (filter.Model == null || row.Model == filter.Model)
            && (filter.SeriesId == null || row.SeriesId == filter.SeriesId)
            && (filter.IsInForce == null || filter.IsInForce == (row.WithdrawnAt == null && row.StartsOn <= today
                && (row.EndsOn == null || row.EndsOn > today))));
        if (string.IsNullOrWhiteSpace(filter.Search))
        {
            return rows;
        }

        var pattern = SearchPattern.Containing(filter.Search);
        return rows.Where(row =>
            EF.Functions.ILike(row.Title.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Manufacturer.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Model.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
    }
}
