using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Importing;

/// <param name="Row">The number of the row in the file. The first one below the headers is 1.</param>
/// <param name="Column">The field, or null when the reason is about the whole row.</param>
/// <param name="Code">The reason.</param>
/// <param name="IsSkipped">True when the record exists already and stays as it is, false for an error.</param>
public sealed record ImportIssue(int Row, string? Column, string Code, bool IsSkipped);

/// <param name="ValidCount">The rows that become a record.</param>
/// <param name="ErrorCount">All errors, also those that are not listed.</param>
/// <param name="Issues">The first errors and the first skipped rows, never a value of the file.</param>
public sealed record ImportDetails(
    Guid Id, ImportKind Kind, Guid FacilityId, ImportStatus Status, int RowCount, int ValidCount, int InvalidCount,
    int SkippedCount, int ErrorCount, DateTimeOffset CreatedAt, DateTimeOffset? AppliedAt, int Version,
    Page<ImportIssue> Issues);

/// <param name="Content">The bytes of the file.</param>
/// <param name="Choices">What a person decided about the columns.</param>
public sealed record ImportFile(
    ImportKind Kind, Guid FacilityId, ReadOnlyMemory<byte> Content, IReadOnlyList<ColumnChoice> Choices);

/// <summary>Checks a file, shows the result and creates all of its records at once after a confirmation.</summary>
public sealed class ImportService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock, IOptions<ImportOptions> settings, InvitationService invitations, LocationService locations,
    AssetService assets)
{
    private static readonly TimeSpan QuotaPeriod = TimeSpan.FromHours(24);
    private static readonly PageRequest FirstPage = new(null, null);
    private readonly ImportOptions options = settings.Value;
    private readonly Dictionary<ImportKind, IImportRules> rules = new()
    {
        [ImportKind.People] = new PeopleImport(context, invitations),
        [ImportKind.Locations] = new LocationImport(context, locations),
        [ImportKind.Assets] = new AssetImport(context, assets),
        [ImportKind.Offers] = new OfferImport(context, events, clock),
    };

    /// <summary>Refuses a preview that is not possible, before anybody reads the file.</summary>
    public Task RequirePreviewAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ImportData, _ =>
        {
            RequireOpen();
            return Task.FromResult(true);
        }, cancellationToken);

    /// <summary>A file with nothing but the headers. Assets get a column for each attribute as well.</summary>
    public Task<byte[]> WriteTemplateAsync(ActiveSession active, ImportKind kind, CancellationToken cancellationToken)
    {
        // An address can hold a number that is no kind.
        if (!Enum.IsDefined(kind))
        {
            throw FieldChecks.NotSupported("kind");
        }

        return access.ExecuteAsync(active, Permission.ImportData, async token =>
        {
            var headers = ImportFields.Of(kind).ToList();
            if (kind == ImportKind.Assets)
            {
                headers.AddRange(await context.AttributeDefinitions
                    .Where(row => row.IsActive
                        && context.AssetCategories.Any(category => category.Id == row.CategoryId && category.IsActive))
                    .Select(row => ImportFields.AttributePrefix + row.Key).Distinct().Order()
                    .Take(options.MostColumns - headers.Count).ToListAsync(token));
            }

            return CsvOutput.Write([headers]);
        }, cancellationToken);
    }

    /// <summary>Checks a file and keeps the result for the confirmation. It creates no record of the file.</summary>
    /// <returns>The result, and false when the same content was imported before.</returns>
    public Task<(ImportDetails Details, bool IsNew)> PreviewAsync(
        ActiveSession active, ImportFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(file);
        return access.ExecuteAsync(active, Permission.ImportData, async token =>
        {
            RequireOpen();
            var site = await FindSiteAsync(file.FacilityId, token) ?? throw FieldChecks.NotSupported("facilityId");
            var content = CsvFile.Read(
                file.Content.Span, options.MostColumns,
                file.Kind == ImportKind.People ? Math.Min(options.MostPeopleInFile, options.MostRows) : options.MostRows);
            var mapping = ImportMapping.Create(file.Kind, content, file.Choices);
            var fileHash = SHA256.HashData(file.Content.Span);
            if (await FindAppliedAsync(site.Id, file.Kind, fileHash, mapping.Hash, token) is { } earlier)
            {
                return (await DescribeAsync(earlier, FirstPage, token), false);
            }

            var rows = content.Lines.Select(line => Read(line, content.Header.Count, mapping)).ToList();
            var plan = await rules[file.Kind].CheckAsync(active, site, Readable(rows), token);
            var isBlocked = rows.Exists(row => row.Status == ImportRowStatus.Invalid);
            var batch = new ImportBatch
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = site.Id,
                CreatedByMembershipId = await context.Memberships.Where(row => row.UserId == active.UserId)
                    .Select(row => row.Id).SingleAsync(token),
                Kind = file.Kind,
                FileHash = fileHash,
                MappingHash = mapping.Hash,
                SourceHash = plan.Hash(rows),
                Status = isBlocked ? ImportStatus.Blocked : ImportStatus.Ready,
                RowCount = rows.Count,
                ValidCount = rows.Count(row => row.Status == ImportRowStatus.New),
                InvalidCount = rows.Count(row => row.Status == ImportRowStatus.Invalid),
                SkippedCount = rows.Count(row => row.Status == ImportRowStatus.Skipped),
                ErrorCount = rows.Where(row => row.Status == ImportRowStatus.Invalid).Sum(row => row.Issues.Count),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(batch);
            context.AddRange((isBlocked ? Reported(rows) : rows.Select(row => (Row: row, row.Issues))).Select(
                kept => new ImportRow
                {
                    TenantId = batch.TenantId,
                    BatchId = batch.Id,
                    Position = kept.Row.Position,
                    Status = kept.Row.Status,
                    Data = isBlocked ? [] : NeededLater(kept.Row, batch.Kind),
                    Issues = [.. kept.Issues],
                }));
            await context.SaveChangesAsync(token);
            return (await DescribeAsync(batch, FirstPage, token), true);
        }, cancellationToken);
    }

    public Task<ImportDetails> ReadAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(
            active, Permission.ImportData,
            async token => await DescribeAsync(await FindAsync(id, token), page, token), cancellationToken);
    }

    /// <summary>The errors as a file. A cleared preview has none any more, and says so.</summary>
    /// <param name="active">The signed-in person.</param>
    /// <param name="id">The preview.</param>
    /// <param name="language">The language that the person has open, or null for that of the session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    public Task<byte[]> WriteErrorsAsync(
        ActiveSession active, Guid id, string? language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var texts = ImportTexts.All[active.LanguageFor(language)];
        return access.ExecuteAsync(active, Permission.ImportData, async token =>
        {
            var batch = await FindAsync(id, token);
            if (batch.Status == ImportStatus.Expired)
            {
                throw Expired();
            }

            var issues = await ReadIssuesAsync(id, token);
            return texts.WriteReport([.. issues.Where(issue => !issue.IsSkipped)], batch.ErrorCount);
        }, cancellationToken);
    }

    /// <summary>
    /// Checks everything again and creates all records in one transaction. A repeat, also with another key or from
    /// another preview of the same content, gets the first result.
    /// </summary>
    /// <returns>The result, and false when it is the one of an earlier confirmation.</returns>
    public Task<(ImportDetails Details, bool IsNew)> ApplyAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ImportData, async token =>
        {
            RequireOpen();
            await idempotency.EnterAsync(key, token);
            if (!(await access.LockAsync(active, Permission.ImportData, token)).IsWholeOrganization)
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            // The worker, which ends old previews, does not wait for the organization.
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM org.import_batches WHERE id = {id} FOR UPDATE", token);
            var batch = await FindAsync(id, token);
            var earlier = batch.Status == ImportStatus.Applied
                ? batch
                : await FindAppliedAsync(batch.FacilityId, batch.Kind, batch.FileHash, batch.MappingHash, token);
            if (earlier is null)
            {
                await CreateRecordsAsync(active, batch, version, token);
            }

            var result = earlier ?? batch;
            idempotency.Complete(key, $"{collection}/{result.Id}");
            await context.SaveOrRejectAsync("import.outdated", token);
            return (await DescribeAsync(result, FirstPage, token), earlier is null);
        }, cancellationToken);
    }

    private async Task CreateRecordsAsync(
        ActiveSession active, ImportBatch batch, int version, CancellationToken cancellationToken)
    {
        // The worker can be late, and the values must not wait longer than was promised.
        if (batch.Status == ImportStatus.Expired || batch.CreatedAt <= options.OldestPreview(clock.GetUtcNow()))
        {
            throw Expired();
        }

        if (batch.Version != version)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }

        if (batch.Status == ImportStatus.Blocked)
        {
            throw new RejectedException(RejectionKind.Conflict, "import.has_errors");
        }

        await RequireQuotaAsync(batch, cancellationToken);

        // Changes of the locations of the site wait, so that the check stays true until the end.
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.facilities WHERE id = {batch.FacilityId} FOR NO KEY UPDATE", cancellationToken);
        var site = await FindSiteAsync(batch.FacilityId, cancellationToken) ?? throw Outdated();
        var stored = await context.ImportRows.Where(row => row.BatchId == batch.Id).OrderBy(row => row.Position)
            .ToListAsync(cancellationToken);
        var rows = stored.ConvertAll(row => new CheckedRow(row.Position, row.Data));
        var plan = await rules[batch.Kind].CheckAsync(active, site, rows, cancellationToken);
        if (!plan.Hash(rows).AsSpan().SequenceEqual(batch.SourceHash))
        {
            throw Outdated();
        }

        var ids = await plan.CreateAsync(cancellationToken);
        foreach (var row in stored)
        {
            row.Data = [];
            row.CreatedId = ids.TryGetValue(row.Position, out var id) ? id : null;
        }

        await EmptyOtherPreviewsAsync(batch, cancellationToken);

        batch.Status = ImportStatus.Applied;
        batch.AppliedAt = clock.GetUtcNow();
        batch.Version++;
        events.Audit(
            "import.applied", ImportBatch.Subject, batch.Id, active.UserId,
            new { batch.Kind, batch.FacilityId, Created = ids.Count, Skipped = batch.SkippedCount });
    }

    /// <summary>Other previews of the same content only lead to this result now, so nobody needs their values.</summary>
    private async Task EmptyOtherPreviewsAsync(ImportBatch batch, CancellationToken cancellationToken)
    {
        // The worker takes the batch before its rows as well, so neither waits for the other without an end.
        var others = await context.Database.SqlQuery<Guid>(
            $"""
            SELECT id AS "Value" FROM org.import_batches
            WHERE tenant_id = {batch.TenantId} AND facility_id = {batch.FacilityId} AND kind = {batch.Kind.ToString()}
                AND file_hash = {batch.FileHash} AND mapping_hash = {batch.MappingHash}
                AND status = 'Ready' AND id <> {batch.Id}
            ORDER BY id FOR UPDATE
            """).ToListAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE org.import_rows SET data = '[]' WHERE tenant_id = {batch.TenantId} AND batch_id = ANY({others.ToArray()})
            """, cancellationToken);
    }

    /// <summary>Counts applied files and not open invitations, so taking one back returns nothing.</summary>
    private async Task RequireQuotaAsync(ImportBatch batch, CancellationToken cancellationToken)
    {
        if (batch.Kind != ImportKind.People)
        {
            return;
        }

        var since = clock.GetUtcNow() - QuotaPeriod;
        var used = await context.ImportBatches
            .Where(row => row.Kind == ImportKind.People && row.AppliedAt > since)
            .SumAsync(row => row.ValidCount, cancellationToken);
        if (used + batch.ValidCount > options.MostPeopleInDay)
        {
            throw new RejectedException(RejectionKind.Conflict, "import.people_quota");
        }
    }

    private void RequireOpen()
    {
        if (!options.Enabled)
        {
            throw new RejectedException(RejectionKind.Unavailable, "import.closed");
        }
    }

    private static RejectedException Expired() => new(RejectionKind.Conflict, "import.expired");

    private static RejectedException Outdated() => new(RejectionKind.Conflict, "import.outdated");

    private static CheckedRow Read(CsvLine line, int columns, ImportMapping mapping)
    {
        if (line.Cells.Count == columns)
        {
            return new CheckedRow(line.Position, mapping.Apply(line.Cells));
        }

        var row = new CheckedRow(line.Position, []);
        row.Refuse(null, "import.column_count");
        return row;
    }

    /// <summary>Nobody knows which value of the other rows belongs to which column.</summary>
    private static List<CheckedRow> Readable(List<CheckedRow> rows) =>
        rows.FindAll(row => row.Status != ImportRowStatus.Invalid);

    /// <summary>The first reasons with their rows, errors before skipped rows, up to the limit for all rows.</summary>
    private IEnumerable<(CheckedRow Row, IReadOnlyList<RowIssue> Issues)> Reported(List<CheckedRow> rows)
    {
        var left = options.MostReportedErrors;
        foreach (var row in rows.Where(row => row.Status != ImportRowStatus.New)
            .OrderBy(row => row.Status != ImportRowStatus.Invalid).ThenBy(row => row.Position))
        {
            if (left == 0)
            {
                yield break;
            }

            RowIssue[] issues = [.. row.Issues.Take(left)];
            left -= issues.Length;
            yield return (row, issues);
        }
    }

    /// <summary>
    /// What the second check and the record need. A name of a person is needed by neither, and of a skipped row only
    /// the field that finds the record.
    /// </summary>
    private static List<ImportCell> NeededLater(CheckedRow row, ImportKind kind) => row.Data.FindAll(
        cell => row.Status == ImportRowStatus.Skipped
            ? cell.Field == ImportFields.KeyOf(kind)
            : cell.Field != ImportFields.DisplayName);

    private Task<Facility?> FindSiteAsync(Guid id, CancellationToken cancellationToken) =>
        context.Facilities.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.IsActive, cancellationToken);

    private async Task<ImportBatch> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await context.ImportBatches.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "import.not_found");

    private Task<ImportBatch?> FindAppliedAsync(
        Guid facilityId, ImportKind kind, byte[] fileHash, byte[] mappingHash, CancellationToken cancellationToken) =>
        context.ImportBatches.SingleOrDefaultAsync(
            row => row.FacilityId == facilityId && row.Kind == kind && row.FileHash == fileHash
                && row.MappingHash == mappingHash && row.Status == ImportStatus.Applied,
            cancellationToken);

    private async Task<List<ImportIssue>> ReadIssuesAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var rows = await context.ImportRows.AsNoTracking()
            .Where(row => row.BatchId == batchId && row.Status != ImportRowStatus.New)
            .OrderBy(row => row.Status != ImportRowStatus.Invalid).ThenBy(row => row.Position)
            .Take(options.MostReportedErrors)
            .Select(row => new { row.Position, row.Status, row.Issues }).ToListAsync(cancellationToken);
        return [.. rows
            .SelectMany(row => row.Issues.Select(issue => new ImportIssue(
                row.Position, issue.Column, issue.Code, row.Status == ImportRowStatus.Skipped)))
            .Take(options.MostReportedErrors)];
    }

    private async Task<ImportDetails> DescribeAsync(
        ImportBatch batch, PageRequest page, CancellationToken cancellationToken)
    {
        var issues = await ReadIssuesAsync(batch.Id, cancellationToken);
        return new ImportDetails(
            batch.Id, batch.Kind, batch.FacilityId, batch.Status, batch.RowCount, batch.ValidCount, batch.InvalidCount,
            batch.SkippedCount, batch.ErrorCount, batch.CreatedAt, batch.AppliedAt, batch.Version,
            new Page<ImportIssue>([.. issues.Skip(page.Offset).Take(page.Size)], issues.Count));
    }
}
