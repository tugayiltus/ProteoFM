using System.Collections.Immutable;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;

namespace ProteoFM.Modules.Procedures;

/// <summary>Queries that the library, the files and the work share.</summary>
internal static class ProcedureQueries
{
    /// <summary>
    /// Holds a procedure until the transaction ends. Whoever changes its draft, its versions or its files takes it first, so
    /// that no file goes while a version with it is made.
    /// </summary>
    public static Task LockProcedureAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.procedures WHERE id = {id} FOR UPDATE", cancellationToken);

    /// <summary>Keeps a procedure as it is until the transaction ends, for whoever names it.</summary>
    public static Task KeepProcedureAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.procedures WHERE id = {id} FOR SHARE", cancellationToken);

    /// <summary>The files that a procedure has, those of its draft and of all its versions.</summary>
    public static IQueryable<StoredFile> FilesOfProcedure(this ProteoDbContext context, Guid procedureId) =>
        context.Files.Where(file => context.ProcedureFiles.Any(
            row => row.FileId == file.Id && row.ProcedureId == procedureId));

    /// <summary>Looks up everything that a definition refers to, for the check of <see cref="ProcedurePublishing"/>.</summary>
    public static async Task<KnownReferences> FindReferencesAsync(
        this ProteoDbContext context, Guid procedureId, ProcedureDefinition definition, CancellationToken cancellationToken)
    {
        var fileIds = ProcedureReferences.FileIds(definition);
        var memberIds = ProcedureReferences.MemberIds(definition);
        var assetIds = ProcedureReferences.AssetIds(definition);
        var files = fileIds.IsEmpty
            ? []
            : await context.FilesOfProcedure(procedureId).AsNoTracking().Where(file => fileIds.Contains(file.Id))
                .ToDictionaryAsync(file => file.Id, file => new KnownFile(file.ContentType, file.ScanState), cancellationToken);
        var members = memberIds.IsEmpty
            ? []
            : await context.Memberships
                .Where(member => memberIds.Contains(member.Id) && member.IsActive && member.VendorId == null)
                .Select(member => member.Id).ToHashSetAsync(cancellationToken);
        var assets = assetIds.IsEmpty
            ? []
            : await context.Assets.Where(asset => assetIds.Contains(asset.Id) && asset.IsActive)
                .Select(asset => asset.Id).ToHashSetAsync(cancellationToken);
        var procedures = definition.LastControlProcedureId is not { } controlId
            ? []
            : await context.Procedures.Where(procedure => procedure.Id == controlId && procedure.IsActive
                    && context.PublishedProcedures.Any(version => version.ProcedureId == controlId))
                .Select(procedure => procedure.Id).ToHashSetAsync(cancellationToken);
        return new KnownReferences(files, members, assets) { ProcedureIds = procedures };
    }

    /// <summary>Reads a published version for a person who may see it. The files are those that the version uses.</summary>
    public static async Task<PublishedProcedureDetail> DescribeAsync(
        this ProteoDbContext context, PublishedProcedure version, CancellationToken cancellationToken)
    {
        var files = await context.DescribeFiles(context.Files.Where(file => context.PublishedProcedureFiles.Any(
                row => row.FileId == file.Id && row.VersionId == version.Id))
            .OrderBy(file => file.CreatedAt).ThenBy(file => file.Id)).ToListAsync(cancellationToken);
        return new PublishedProcedureDetail(
            version.Id, version.Number, version.Title, version.Description, version.PublishedAt,
            ProcedureJson.Read(version.Definition), files);
    }
}
