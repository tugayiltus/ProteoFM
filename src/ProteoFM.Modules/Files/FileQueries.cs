using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Files;

/// <summary>Queries that show files in more than one place.</summary>
internal static class FileQueries
{
    /// <summary>Keeps the order of the rows.</summary>
    public static IQueryable<FileItem> DescribeFiles(this ProteoDbContext context, IQueryable<StoredFile> rows) =>
        rows.Select(row => new FileItem(
            row.Id, row.Name, row.ContentType, row.Size, FileKinds.Images.Contains(row.ContentType),
            context.MemberProfiles.Where(profile => profile.UserId == row.CreatedBy)
                .Select(profile => profile.DisplayName).FirstOrDefault(),
            row.CreatedAt, row.ScanState));
}
