using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Manuals;

/// <param name="FieldId">The field of the draft.</param>
/// <param name="Label">The text of the field as it is now. A person can have changed it since.</param>
/// <param name="IsQuoteChecked">False means that nobody compared the quote with the file yet.</param>
public sealed record ProcedureSourceItem(Guid FieldId, string Label, Guid ManualId, int Page, string Quote, bool IsQuoteChecked);

/// <param name="Version">The version of the procedure.</param>
/// <param name="Manuals">The manuals that the steps come from.</param>
public sealed record ProcedureSources(
    int Version, IReadOnlyList<ManualItem> Manuals, IReadOnlyList<ProcedureSourceItem> Steps);

/// <summary>Says which steps of a draft come from which manual (ADR-0086).</summary>
public sealed class ProcedureSourceService(
    ProteoDbContext context, OrganizationAccess access, ManualService manuals, TimeProvider clock)
{
    public Task<ProcedureSources> ListAsync(ActiveSession active, Guid procedureId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            var row = await context.Procedures.AsNoTracking().SingleOrDefaultAsync(found => found.Id == procedureId, token)
                ?? throw ManualRefusals.NotFound();
            return await DescribeAsync(row, token);
        }, cancellationToken);

    private async Task<ProcedureSources> DescribeAsync(Procedure row, CancellationToken cancellationToken)
    {
        var draft = ProcedureJson.Read(row.Draft);
        var sources = (await context.FindSourcesAsync(row.Id, draft, cancellationToken))
            .ToDictionary(source => source.FieldId);
        var ids = sources.Values.Select(source => source.ManualId).ToHashSet();
        var used = await context.Manuals.AsNoTracking().Where(manual => ids.Contains(manual.Id))
            .OrderBy(manual => manual.Title).ThenBy(manual => manual.Id).ToListAsync(cancellationToken);
        return new ProcedureSources(
            row.Version,
            await manuals.DescribeAsync(used, await context.TodayAsync(clock, cancellationToken), cancellationToken),
            [
                .. ProcedureReferences.FieldsOf(draft).Where(field => sources.ContainsKey(field.Id))
                    .Select(field => (field, source: sources[field.Id]))
                    .Select(one => new ProcedureSourceItem(
                        one.field.Id, one.field.Label, one.source.ManualId, one.source.Page, one.source.Quote,
                        one.source.IsQuoteChecked)),
            ]);
    }
}

internal static class ProcedureSourceQueries
{
    /// <summary>The sources of the steps that a definition has. A field that is gone has no say any more.</summary>
    public static Task<List<ProcedureSource>> FindSourcesAsync(
        this ProteoDbContext context, Guid procedureId, ProcedureDefinition definition, CancellationToken cancellationToken)
    {
        var fieldIds = ProcedureReferences.FieldsOf(definition).Select(field => field.Id).ToList();
        return context.ProcedureSources.AsNoTracking()
            .Where(row => row.ProcedureId == procedureId && fieldIds.Contains(row.FieldId)).ToListAsync(cancellationToken);
    }
}
