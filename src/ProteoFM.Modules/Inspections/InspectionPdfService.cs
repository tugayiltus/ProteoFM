using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Prints an inspection for whoever can read it. Nothing is stored.</summary>
public sealed class InspectionPdfService(
    ProteoDbContext context, OrganizationAccess access, InspectionReader reader, TimeProvider clock)
{
    /// <param name="active">The signed-in person, who also reads the file.</param>
    /// <param name="id">The inspection.</param>
    /// <param name="language">The language that the person has open, or null for that of the session.</param>
    /// <param name="cancellationToken">Stops the request.</param>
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
                var definition = await context.PublishedProcedures.Where(version => version.Id == row.ProcedureVersionId)
                    .Select(version => version.Definition).SingleAsync(token);
                return new InspectionSheet(
                    row.Heading ?? await reader.ReadHeadingAsync(row, token), ProcedureJson.Read(definition),
                    await reader.DescribeAsync(row, grants, active.UserId, token));
            },
            cancellationToken);
        return new PdfFile($"inspection-{id}.pdf", InspectionPdf.Draw(sheet, locale, clock.GetUtcNow()));
    }
}
