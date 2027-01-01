using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Translations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assistance;

public enum SuggestionGroundKind
{
    /// <summary>How finished work on the same asset was solved.</summary>
    Work,

    /// <summary>A published procedure that work on the same asset follows.</summary>
    Procedure,
}

/// <param name="Number">The number of the work, or the version of the procedure.</param>
/// <param name="ProcedureId">The procedure of the version, for the check whether it is sensitive.</param>
internal sealed record Ground(
    SuggestionGroundKind Kind, Guid Id, string Number, string Title, string Text, Guid? ProcedureId = null);

/// <summary>
/// Finds what is known about one asset: the procedures of its work, and how earlier work on it was solved. It never looks at
/// another asset, so nothing of another site can come in.
/// </summary>
public sealed class SuggestionGrounds(ProteoDbContext context, TranslationSources sources)
{
    private const int MostOfAKind = 5;
    private const int LongestText = 2000;

    /// <param name="visible">The work that the reader may see. A ground comes only from there.</param>
    /// <param name="facilityId">The site of the suggestion.</param>
    /// <param name="assetId">The asset.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    internal Task<IReadOnlyList<Ground>> FindAsync(
        IQueryable<WorkOrder> visible, Guid facilityId, Guid assetId, CancellationToken cancellationToken)
    {
        var works = visible.Where(
            work => work.AssetId == assetId && work.FacilityId == facilityId && work.SampleSetId == null);
        return ReadAsync(
            works.Where(work => work.Status == WorkOrderStatus.Closed && work.Solution != null),
            context.PublishedProcedures.Where(version => works.Any(work => work.ProcedureVersionId == version.Id)),
            cancellationToken);
    }

    /// <summary>Reads grounds again that were found before. It asks for no right.</summary>
    internal Task<IReadOnlyList<Ground>> LoadAsync(
        Guid[] ids, Guid facilityId, CancellationToken cancellationToken) => ReadAsync(
        context.WorkOrders.Where(work => ids.Contains(work.Id) && work.FacilityId == facilityId && work.Solution != null),
        context.PublishedProcedures.Where(version => ids.Contains(version.Id)), cancellationToken);

    /// <summary>
    /// Leaves out what no draft may lean on: work of sensitive categories, incidents and limited types.
    /// </summary>
    internal async Task<IReadOnlyList<Ground>> OnlyOpenAsync(
        IReadOnlyList<Ground> grounds, CancellationToken cancellationToken)
    {
        List<Ground> open = [];
        foreach (var ground in grounds)
        {
            var isSensitive = ground.ProcedureId is { } procedureId
                ? await sources.IsProcedureSensitiveAsync(procedureId, cancellationToken)
                : await sources.IsAnySensitiveAsync(
                    context.WorkOrders.Where(work => work.Id == ground.Id), cancellationToken);
            if (!isSensitive)
            {
                open.Add(ground);
            }
        }

        return open;
    }

    private static async Task<IReadOnlyList<Ground>> ReadAsync(
        IQueryable<WorkOrder> solved, IQueryable<PublishedProcedure> procedures, CancellationToken cancellationToken)
    {
        var works = await solved
            .OrderByDescending(work => work.Year).ThenByDescending(work => work.Sequence).Take(MostOfAKind)
            .Select(work => new { work.Id, work.Year, work.Sequence, work.Title, work.Solution })
            .ToListAsync(cancellationToken);
        var versions = await procedures
            .OrderByDescending(version => version.PublishedAt).ThenBy(version => version.Id).Take(MostOfAKind)
            .Select(version => new
            {
                version.Id,
                version.ProcedureId,
                version.Number,
                version.Title,
                version.Description,
                version.Definition,
            })
            .ToListAsync(cancellationToken);
        return
        [
            .. works.Select(work => new Ground(
                SuggestionGroundKind.Work, work.Id, WorkOrder.NumberOf(work.Year, work.Sequence), work.Title,
                FieldChecks.Cut(work.Solution!, LongestText))),
            .. versions.Select(version => new Ground(
                SuggestionGroundKind.Procedure, version.Id, version.Number.ToString(CultureInfo.InvariantCulture),
                version.Title, TextOf(version.Description, version.Definition), version.ProcedureId)),
        ];
    }

    private static string TextOf(string? description, string definition)
    {
        var lines = ProcedureJson.Read(definition).Sections.SelectMany(section =>
            section.Fields.SelectMany(field => new[] { field.Label, field.Instructions, field.Note }).Prepend(section.Title));
        return FieldChecks.Cut(
            string.Join('\n', lines.Prepend(description).Where(line => !string.IsNullOrWhiteSpace(line))), LongestText);
    }
}
