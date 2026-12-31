using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>What a patrol route says besides its order, its frequency and its people.</summary>
/// <param name="Shift">What the people call the time of the round. It is not a shift of a person.</param>
public sealed record PatrolTerms(string Shift)
{
    /// <summary>Checks what needs no look into the database, also about the points of the route.</summary>
    internal void Validate(InspectionProgramTerms terms)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("shift", Shift, Lengths.Name);
        foreach (var (checkpoint, index) in terms.Checkpoints.Select((checkpoint, index) => (checkpoint, index)))
        {
            // The label that proves the visit is the one of a place. A route may pass the same place twice.
            if (checkpoint is not { LocationId: { }, AssetId: null })
            {
                errors[$"{InspectionProgramTerms.NameOf(index)}.locationId"] = ["patrol.place_only"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }
}

/// <param name="FacilityId">The route stays with this facility.</param>
/// <param name="Terms">The order, the frequency and the people, as in a program of inspections.</param>
/// <param name="Patrol">The time of the round.</param>
public sealed record NewPatrolProgram(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] InspectionProgramTerms Terms,
    [property: JsonRequired] PatrolTerms Patrol);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Terms">What the route says from now on. Rounds that are made stay as they are.</param>
/// <param name="Patrol">The time of the round from now on.</param>
public sealed record PatrolProgramChange(
    [property: JsonRequired] int Version, [property: JsonRequired] InspectionProgramTerms Terms,
    [property: JsonRequired] PatrolTerms Patrol);

/// <param name="Program">What every program shows.</param>
public sealed record PatrolProgramItem(Guid Id, InspectionProgramItem Program, string Shift);

/// <param name="Program">What every program shows.</param>
public sealed record PatrolProgramDetails(Guid Id, InspectionProgramDetails Program, PatrolTerms Patrol);
