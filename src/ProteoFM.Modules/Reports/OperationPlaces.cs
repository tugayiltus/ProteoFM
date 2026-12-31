using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>Where works stand. Without the right to see locations a work stands at its site, as if nobody had said where exactly.</summary>
internal sealed class OperationPlaces(
    OperationQuestion question, IReadOnlyDictionary<Guid, List<(LocationKind Kind, string Name)>> paths)
{
    public Guid PlaceOf(WorkOrder row) => PlaceOf(question, row);

    public static Guid PlaceOf(OperationQuestion question, WorkOrder row) =>
        question.Sites[row.FacilityId].ShowsLocations ? row.LocationId ?? row.FacilityId : row.FacilityId;

    /// <summary>The names from the site down, for the order of the rows.</summary>
    public string PathOf(Guid place) => string.Join('\n', paths[place].Select(step => step.Name));

    public string? BuildingOf(Guid place)
    {
        var name = string.Join(
            " / ", paths[place].Where(step => step.Kind is LocationKind.Building).Select(step => step.Name));
        return name.Length > 0 ? name : null;
    }

    /// <summary>The cells from the site down to the area.</summary>
    public IReadOnlyDictionary<OperationColumnId, OperationFigure> StepsOf(Guid place, Guid siteId)
    {
        var site = question.Sites[siteId];
        OperationFigure StepOf(LocationKind kind)
        {
            var name = string.Join(" / ", paths[place].Where(step => step.Kind == kind).Select(step => step.Name));
            return site.ShowsLocations
                ? OperationFigure.Of(name.Length > 0 ? name : null)
                : OperationFigure.Missing(OperationGap.NoRight);
        }

        return new Dictionary<OperationColumnId, OperationFigure>
        {
            [OperationColumnId.Site] = OperationFigure.Of(site.Name),
            [OperationColumnId.Building] = StepOf(LocationKind.Building),
            [OperationColumnId.Floor] = StepOf(LocationKind.Floor),
            [OperationColumnId.Area] = StepOf(LocationKind.Area),
        };
    }
}

/// <summary>Reads the places of works for the views that show them.</summary>
public sealed class OperationPlaceReader(ProteoDbContext context, LocationReader locations)
{
    internal async Task<OperationPlaces> ReadAsync(
        OperationQuestion question, IReadOnlyCollection<WorkOrder> works, CancellationToken cancellationToken)
    {
        var places = works.Select(work => OperationPlaces.PlaceOf(question, work)).Distinct().ToList();
        var paths = await locations.PathAsync(places, cancellationToken);
        var steps = paths.Values.SelectMany(path => path).Select(step => step.Id).Distinct().ToList();
        var kinds = await context.LocationNodes.Where(row => steps.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Kind, cancellationToken);
        return new OperationPlaces(
            question,
            paths.ToDictionary(path => path.Key, path => path.Value.Select(step => (kinds[step.Id], step.Name)).ToList()));
    }
}
