using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Prints an inspection with its pictures for whoever can read it. Nothing is stored.</summary>
public sealed class InspectionPdfService(
    ProteoDbContext context, OrganizationAccess access, InspectionReader reader, PrintPictures pictures,
    PrintTurns turns, TimeProvider clock)
{
    private static readonly Dictionary<Guid, PicturePixels> NoPictures = [];

    /// <param name="active">The signed-in person, who also reads the file.</param>
    /// <param name="id">The inspection.</param>
    /// <param name="language">The language that the person has open, or null for that of the session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <exception cref="ProteoFM.Modules.Platform.RejectedException">
    /// The inspection cannot be read, or its pictures cannot be printed now. It is then not printed without them, because
    /// one that is handed in has to look the same each time.
    /// </exception>
    public async Task<PdfFile> CreateAsync(
        ActiveSession active, Guid id, string? language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var locale = active.LanguageFor(language);
        var sheet = await access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
            {
                var row = await reader.FindAsync(grants, active.UserId, id, token);
                return await ReadSheetAsync(row, grants, active.UserId, token);
            },
            cancellationToken);
        return await PrintAsync(active.TenantId, sheet, locale, cancellationToken);
    }

    /// <summary>What stands on the page, without the pictures. The caller has checked who may read it.</summary>
    internal async Task<InspectionSheet> ReadSheetAsync(
        Inspection row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var definition = await context.PublishedProcedures.Where(version => version.Id == row.ProcedureVersionId)
            .Select(version => version.Definition).SingleAsync(cancellationToken);
        return new InspectionSheet(
            row.Heading ?? await reader.ReadHeadingAsync(row, cancellationToken), ProcedureJson.Read(definition),
            await reader.DescribeAsync(row, grants, userId, cancellationToken), NoPictures);
    }

    /// <summary>Runs outside the unit of work, because pictures take time.</summary>
    internal async Task<PdfFile> PrintAsync(
        Guid tenantId, InspectionSheet sheet, string locale, CancellationToken cancellationToken)
    {
        var pictured = InspectionPdf.PicturedFilesOf(sheet);
        if (pictured.Count == 0)
        {
            return Print(sheet);
        }

        using var turn = await turns.TakeAsync(tenantId, cancellationToken);
        return Print(sheet with { Pictures = await pictures.ReadAsync(tenantId, pictured, cancellationToken) });

        PdfFile Print(InspectionSheet ready) =>
            new($"inspection-{sheet.Inspection.Id}.pdf", InspectionPdf.Draw(ready, locale, clock.GetUtcNow()));
    }
}
