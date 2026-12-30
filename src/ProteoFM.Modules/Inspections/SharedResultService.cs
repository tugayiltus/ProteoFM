using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Trials;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>
/// Reads a result with the code of a link and without an account. Every code that opens nothing gets the same answer, so
/// nobody learns here what else exists.
/// </summary>
public sealed class SharedResultService(
    ProteoDbContext context, ITenantSession session, InspectionPdfService sheets, InspectionForms forms, TrialGate trial,
    TimeProvider clock)
{
    public Task<SharedResult> OpenAsync(ResultCode input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return UseAsync(input.Code, ResultOpeningKind.View, async (link, inspection, token) =>
        {
            var sheet = await sheets.ReadSheetAsync(inspection, [], Guid.Empty, token);
            var form = await forms.ReadAsync(inspection, token);
            var found = await context.Findings.WithoutForeignSensitive(context, Guid.Empty).AsNoTracking()
                .Where(row => row.InspectionId == inspection.Id).OrderBy(row => row.Id)
                .Select(row => new SharedFinding(row.Title, row.Severity, row.State)).ToListAsync(token);
            return Describe(link, sheet, form, found);
        }, cancellationToken);
    }

    /// <summary>The same page that the organization prints.</summary>
    public async Task<PdfFile> PrintAsync(ResultPrint input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Languages.IsSupported(input.Language))
        {
            throw FieldChecks.NotSupported("language");
        }

        var (tenantId, sheet) = await UseAsync(
            input.Code, ResultOpeningKind.Print,
            async (link, inspection, token) =>
                (link.TenantId, await sheets.ReadSheetAsync(inspection, [], Guid.Empty, token)),
            cancellationToken);
        return await sheets.PrintAsync(tenantId, sheet, input.Language, cancellationToken);
    }

    private static SharedResult Describe(
        ResultLink link, InspectionSheet sheet, InspectionForm form, IReadOnlyList<SharedFinding> found)
    {
        var inspection = sheet.Inspection;
        return new SharedResult(
            sheet.Heading, inspection.Item.Procedure.Title, inspection.Item.Procedure.Number, ForOutsiders(sheet.Procedure),
            [.. inspection.Answers.Select(entry => entry.Answer).OfType<ProcedureAnswer>()],
            [
                .. inspection.Evidence.Where(piece => piece.IsShown).Select(piece =>
                    new SharedEvidence(piece.FieldId, piece.Category, piece.Note, piece.CreatedAt, piece.Signature)),
            ],
            InspectionSummary.Of(form), form.Result.Score, form.Result.IsNonconforming, found, inspection.HandedInByName,
            inspection.Item.HandedInAt, link.ExpiresAt);
    }

    /// <summary>Takes out what a question says only to the people who do the work.</summary>
    private static ProcedureDefinition ForOutsiders(ProcedureDefinition definition) => definition with
    {
        LastControlProcedureId = null,
        Sections =
        [
            .. definition.Sections.Select(section => section with
            {
                Fields =
                [
                    .. section.Fields.Where(field => field is not PictureField).Select(field => field with
                    {
                        Instructions = null,
                        ResponsibleId = null,
                        ResponsibleRole = null,
                        Note = null,
                        WebAddress = null,
                        DocumentId = null,
                        VideoId = null,
                        MustReview = null,
                        AssetId = null,
                    }),
                ],
            }),
        ],
    };

    /// <summary>Writes the opening down before anything is read. When the reading fails, the attempt is not kept.</summary>
    private async Task<T> UseAsync<T>(
        string? code, ResultOpeningKind kind, Func<ResultLink, Inspection, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        var found = await FindLinkAsync(code, cancellationToken);
        return await session.ExecuteAsync(new TenantScope(found.TenantId, null), async token =>
        {
            // A withdrawal waits for the end of this, and what comes after it finds the link closed.
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM org.result_links WHERE id = {found.LinkId} FOR SHARE", token);
            var link = await context.ResultLinks.AsNoTracking().SingleOrDefaultAsync(row => row.Id == found.LinkId, token);
            if (link is null || link.RevokedAt is not null || link.ExpiresAt <= clock.GetUtcNow()
                || !await context.Facilities.AnyAsync(row => row.Id == link.FacilityId && row.IsActive, token)
                || !await trial.MayWriteAsync(token))
            {
                throw ResultLinkRefusals.Invalid();
            }

            var inspection = await context.Inspections.AsNoTracking().SingleAsync(row => row.Id == link.InspectionId, token);
            if (!await context.IsForOutsidersAsync(inspection, token))
            {
                throw ResultLinkRefusals.Invalid();
            }

            context.Add(new ResultLinkOpening
            {
                Id = Guid.CreateVersion7(),
                TenantId = link.TenantId,
                LinkId = link.Id,
                Kind = kind,
                OpenedAt = clock.GetUtcNow(),
            });
            await context.SaveChangesAsync(token);
            return await read(link, inspection, token);
        }, cancellationToken);
    }

    private Task<FoundLink> FindLinkAsync(string? code, CancellationToken cancellationToken)
    {
        var hash = LinkCode.Hash(code ?? string.Empty);
        return session.LookUpAsync(LookupKey.ResultCodeHash(hash), async token =>
            await context.ResultLinks.IgnoreQueryFilters().Where(row => row.CodeHash == hash)
                .Select(row => new FoundLink(row.TenantId, row.Id)).SingleOrDefaultAsync(token)
            ?? throw ResultLinkRefusals.Invalid(), cancellationToken);
    }

    private sealed record FoundLink(Guid TenantId, Guid LinkId);
}

internal static class SharedResults
{
    /// <summary>
    /// Whether people outside may read the inspection. Work of a sensitive category stays with its teams, also when the
    /// category became sensitive only after the link was made.
    /// </summary>
    public static async Task<bool> IsForOutsidersAsync(
        this ProteoDbContext context, Inspection inspection, CancellationToken cancellationToken) =>
        (inspection.WorkOrderId is not { } workId
            || await context.WorkOrders.WithoutForeignSensitive(context, Guid.Empty)
                .AnyAsync(work => work.Id == workId, cancellationToken))
        && (inspection.LastControlId is not { } controlId
            || await context.LastControlsKnownTo(Guid.Empty)
                .AnyAsync(control => control.Id == controlId, cancellationToken));
}
