using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Inspections;

/// <summary>Where a checkpoint is, and who is responsible for it.</summary>
internal sealed record InspectionStop(Guid? LocationId, Guid? AssetId, Guid AssigneeId);

/// <summary>What a person reads about it.</summary>
internal sealed record InspectionStopLabel(IReadOnlyList<string> Path, AssetReference? Asset, string? AssigneeName);

/// <summary>Finds the names of the checkpoints of a program or a round.</summary>
public sealed class InspectionStops(ProteoDbContext context, LocationReader locations, PersonDirectory people)
{
    /// <returns>One label for each stop, in the same order.</returns>
    internal async Task<IReadOnlyList<InspectionStopLabel>> DescribeAsync(
        Guid facilityId, IReadOnlyCollection<InspectionStop> stops, CancellationToken cancellationToken)
    {
        var assetIds = stops.Select(stop => stop.AssetId).OfType<Guid>().Distinct().ToList();
        var assets = await context.Assets.Where(asset => assetIds.Contains(asset.Id))
            .Select(asset => new { asset.LocationId, Reference = new AssetReference(asset.Id, asset.Code, asset.Name, asset.SampleSetId != null) })
            .ToDictionaryAsync(asset => asset.Reference.Id, cancellationToken);
        var names = (await people.ReadAsync([.. stops.Select(stop => stop.AssigneeId).Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        var placed = stops.Select(stop =>
        {
            var asset = stop.AssetId is { } assetId ? assets[assetId] : null;
            return (Stop: stop, asset?.Reference, Place: stop.LocationId ?? asset?.LocationId ?? facilityId);
        }).ToList();
        var paths = await locations.PathAsync([.. placed.Select(entry => entry.Place).Distinct()], cancellationToken);
        return
        [
            .. placed.Select(entry => new InspectionStopLabel(
                [.. paths[entry.Place].Select(step => step.Name)], entry.Reference,
                names.GetValueOrDefault(entry.Stop.AssigneeId))),
        ];
    }
}
