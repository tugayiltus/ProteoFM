using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Cleaning;

/// <summary>What a program of cleaning says besides its order, its frequency and its people.</summary>
/// <param name="ZoneId">A location of the facility. Each checkpoint is this place or one below it, and stands there once.</param>
/// <param name="Shift">What the people call the time of the round. It is not a shift of a person.</param>
/// <param name="Products">At most 50 names of products that the round needs.</param>
/// <param name="Equipment">At most 50 names of machines and tools that the round needs.</param>
public sealed record CleaningTerms(
    [property: JsonRequired] Guid ZoneId, string Shift, IReadOnlyList<string> Products, IReadOnlyList<string> Equipment)
{
    private const int MostItems = 50;

    /// <summary>Checks what needs no look into the database, also about the checkpoints of the program.</summary>
    internal void Validate(InspectionProgramTerms terms)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("shift", Shift, Lengths.Name);
        CheckItems(errors, "products", Products);
        CheckItems(errors, "equipment", Equipment);
        var places = new HashSet<Guid>();
        foreach (var (checkpoint, index) in terms.Checkpoints.Select((checkpoint, index) => (checkpoint, index)))
        {
            var field = $"{InspectionProgramTerms.NameOf(index)}.locationId";
            if (checkpoint is not { LocationId: { } placeId, AssetId: null })
            {
                errors[field] = ["cleaning.place_only"];
            }
            else if (!places.Add(placeId))
            {
                errors[field] = ["cleaning.place_twice"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    internal static List<string> Clean(IReadOnlyList<string> items) => [.. items.Select(item => item.Trim())];

    private static void CheckItems(Dictionary<string, string[]> errors, string field, IReadOnlyList<string>? items)
    {
        if (items is not { Count: <= MostItems }
            || items.Any(item => string.IsNullOrWhiteSpace(item) || item.Trim().Length > Lengths.Name))
        {
            errors[field] = ["cleaning.items_range"];
        }
    }
}

/// <param name="FacilityId">The program stays with this facility.</param>
/// <param name="Terms">The order, the frequency and the people, as in a program of inspections.</param>
/// <param name="Cleaning">The zone, the shift, the products and the equipment.</param>
public sealed record NewCleaningProgram(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] InspectionProgramTerms Terms,
    [property: JsonRequired] CleaningTerms Cleaning);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Terms">What the program says from now on. Rounds that are made stay as they are.</param>
/// <param name="Cleaning">The zone, the shift, the products and the equipment from now on.</param>
public sealed record CleaningProgramChange(
    [property: JsonRequired] int Version, [property: JsonRequired] InspectionProgramTerms Terms,
    [property: JsonRequired] CleaningTerms Cleaning);

/// <param name="Program">What every program shows.</param>
public sealed record CleaningProgramItem(
    Guid Id, InspectionProgramItem Program, Guid ZoneId, string ZoneName, string Shift);

/// <param name="Program">What every program shows.</param>
public sealed record CleaningProgramDetails(
    Guid Id, InspectionProgramDetails Program, CleaningTerms Cleaning, string ZoneName);
