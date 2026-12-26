using System.Text.Json.Serialization;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>One stop of a program. It needs a location or an asset.</summary>
/// <param name="LocationId">A place in the facility of the program.</param>
/// <param name="AssetId">An asset of the facility.</param>
/// <param name="ProcedureId">A procedure with a published version. It must not be archived, except when the program has it already.</param>
/// <param name="AssigneeId">The membership of the technician who is responsible.</param>
/// <param name="Hint">What the person should know there.</param>
public sealed record ProgramCheckpoint(
    Guid? LocationId, Guid? AssetId, [property: JsonRequired] Guid ProcedureId, [property: JsonRequired] Guid AssigneeId,
    string? Hint);

/// <summary>What a program says. The dates follow the rules of the maintenance plans.</summary>
/// <param name="TeamId">A team of the facility, in whose history the rounds count.</param>
/// <param name="Unit">Days, weeks or months.</param>
/// <param name="Every">1 to 365 units.</param>
/// <param name="StartsOn">The first period. All others count from it, at most ten years from now.</param>
/// <param name="EndsOn">The last day that can be a period.</param>
/// <param name="LocalMinute">0 to 1439, the minute of the day in the time zone at which a round begins.</param>
/// <param name="TimeZone">An IANA name.</param>
/// <param name="Months">The months of the season, 1 to 12. Empty means the whole year.</param>
/// <param name="SkippedDays">At most 100 days that are left out, such as holidays.</param>
/// <param name="WindowMinutes">How long a round can be begun. At most the shortest distance between two periods.</param>
/// <param name="IsActive">An inactive program makes no rounds. A person can still start one.</param>
/// <param name="Checkpoints">1 to 100, in the order of the round.</param>
public sealed record InspectionProgramTerms(
    string Name, Guid? TeamId, [property: JsonRequired] RecurrenceUnit Unit, [property: JsonRequired] int Every,
    [property: JsonRequired] DateOnly StartsOn, DateOnly? EndsOn, [property: JsonRequired] int LocalMinute, string TimeZone,
    IReadOnlyList<int> Months, IReadOnlyList<DateOnly> SkippedDays, [property: JsonRequired] int WindowMinutes,
    [property: JsonRequired] bool IsActive, IReadOnlyList<ProgramCheckpoint> Checkpoints)
{
    private const int MostCheckpoints = 100;
    private const int MinutesOfDay = 24 * 60;

    internal void Validate(DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", Name, Lengths.Name);
        new RepeatTerms(Unit, Every, StartsOn, EndsOn, LocalMinute, TimeZone, Months, SkippedDays).Check(errors, now);
        if (!errors.ContainsKey("every") && (WindowMinutes < 1 || WindowMinutes > Unit.ShortestDays(Every) * MinutesOfDay))
        {
            errors["windowMinutes"] = ["inspection_program.window_range"];
        }

        if (Checkpoints is not { Count: > 0 and <= MostCheckpoints })
        {
            errors["checkpoints"] = ["inspection_program.checkpoints_range"];
        }
        else
        {
            foreach (var (checkpoint, index) in Checkpoints.Select((checkpoint, index) => (checkpoint, index)))
            {
                if (checkpoint is null or { LocationId: null, AssetId: null })
                {
                    errors[$"{NameOf(index)}.locationId"] = ["required"];
                }
                else
                {
                    errors.CheckOptionalText($"{NameOf(index)}.hint", checkpoint.Hint, Lengths.Reason);
                }
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>What the errors call a checkpoint.</summary>
    internal static string NameOf(int index) => $"checkpoints[{index}]";

    internal void WriteTo(InspectionProgram row)
    {
        row.Name = Name.Trim();
        row.TeamId = TeamId;
        row.Unit = Unit;
        row.Every = Every;
        row.StartsOn = StartsOn;
        row.EndsOn = EndsOn;
        row.LocalMinute = LocalMinute;
        row.TimeZone = TimeZone;
        row.Months = [.. Months.Distinct().Order()];
        row.SkippedDays = [.. SkippedDays.Distinct().Order()];
        row.WindowMinutes = WindowMinutes;
        row.IsActive = IsActive;
    }
}

/// <param name="FacilityId">The program stays with this facility.</param>
/// <param name="Terms">What the program says.</param>
public sealed record NewInspectionProgram(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] InspectionProgramTerms Terms);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Terms">What the program says from now on. Rounds that are made stay as they are.</param>
public sealed record InspectionProgramChange(
    [property: JsonRequired] int Version, [property: JsonRequired] InspectionProgramTerms Terms);

/// <param name="Checkpoints">How many there are.</param>
/// <param name="NextAt">When the next round is made. Empty for an inactive program and after its last period.</param>
public sealed record InspectionProgramItem(
    Guid Id, string Name, Guid FacilityId, string FacilityName, string? TeamName, RecurrenceUnit Unit, int Every,
    DateOnly StartsOn, DateOnly? EndsOn, int LocalMinute, string TimeZone, int WindowMinutes, bool IsActive,
    int Checkpoints, DateTimeOffset? NextAt);

/// <summary>What a person reads about a stop of a program, in the order of the terms.</summary>
/// <param name="Path">The names from the facility down to the place.</param>
/// <param name="ProcedureTitle">The title of the newest version.</param>
/// <param name="AssigneeName">Null when the person is not a member any more.</param>
public sealed record ProgramCheckpointLabel(
    IReadOnlyList<string> Path, AssetReference? Asset, string? ProcedureTitle, string? AssigneeName);

/// <param name="Labels">One for each checkpoint of the terms.</param>
/// <param name="CanChange">Whether the reader plans work in the facility.</param>
/// <param name="CanStart">Whether the reader can start a round by hand.</param>
public sealed record InspectionProgramDetails(
    Guid Id, int Version, InspectionProgramItem Item, InspectionProgramTerms Terms,
    IReadOnlyList<ProgramCheckpointLabel> Labels, DateTimeOffset CreatedAt, bool CanChange, bool CanStart);
