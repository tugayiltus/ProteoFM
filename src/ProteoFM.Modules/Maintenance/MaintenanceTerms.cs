using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>What a plan says: the work, who does it, and when.</summary>
/// <param name="EstimateMinutes">1 to 10,080. How long the maintenance takes.</param>
/// <param name="AssigneeId">The membership of the technician. A person or a queue is required.</param>
/// <param name="TeamId">The team whose queue gets the work. Not together with a department.</param>
/// <param name="DepartmentId">The department whose queue gets the work.</param>
/// <param name="Unit">Days, weeks or months.</param>
/// <param name="Every">1 to 365 units.</param>
/// <param name="StartsOn">The first period. All others count from it, at most ten years from now.</param>
/// <param name="EndsOn">The last day that can be a period.</param>
/// <param name="LocalMinute">0 to 1439, the minute of the day in the time zone.</param>
/// <param name="TimeZone">An IANA name.</param>
/// <param name="Months">The months of the season, 1 to 12. Empty means the whole year.</param>
/// <param name="SkippedDays">At most 100 days that are left out.</param>
/// <param name="WarningDays">0 to 90. The work is made this many days before its target, at most one distance.</param>
/// <param name="ProcedureId">
/// A procedure with a published version, or null for none. It must not be archived, except when the published revision of the
/// plan has it already. The field has to be there, so that a client that does not know it cannot take the procedure away.
/// </param>
public sealed record MaintenanceTerms(
    string Title, string Description, [property: JsonRequired] Guid WorkTypeId, [property: JsonRequired] Guid CategoryId,
    [property: JsonRequired] WorkPriority Priority, [property: JsonRequired] int EstimateMinutes, Guid? AssigneeId,
    Guid? TeamId, Guid? DepartmentId, [property: JsonRequired] RecurrenceUnit Unit, [property: JsonRequired] int Every,
    [property: JsonRequired] DateOnly StartsOn, DateOnly? EndsOn, [property: JsonRequired] int LocalMinute,
    string TimeZone, IReadOnlyList<int> Months, IReadOnlyList<DateOnly> SkippedDays,
    [property: JsonRequired] int WarningDays, [property: JsonRequired] Guid? ProcedureId)
{
    private const int LongestWarning = 90;
    private const int MostSkippedDays = 100;
    private const int StartYears = 10;
    private const int LastMonth = 12;

    internal Assignment Maintainer => new(AssigneeId, TeamId, DepartmentId);

    internal static MaintenanceTerms Of(MaintenancePlanRevision row) => new(
        row.Title, row.Description, row.WorkTypeId, row.CategoryId, row.Priority, row.EstimateMinutes, row.AssigneeId,
        row.TeamId, row.DepartmentId, row.Unit, row.Every, row.StartsOn, row.EndsOn, row.LocalMinute, row.TimeZone,
        row.Months, row.SkippedDays, row.WarningDays, row.ProcedureId);

    internal void WriteTo(MaintenancePlanRevision row)
    {
        row.Title = Title.Trim();
        row.Description = Description.Trim();
        row.WorkTypeId = WorkTypeId;
        row.CategoryId = CategoryId;
        row.Priority = Priority;
        row.EstimateMinutes = EstimateMinutes;
        row.AssigneeId = AssigneeId;
        row.TeamId = TeamId;
        row.DepartmentId = DepartmentId;
        row.Unit = Unit;
        row.Every = Every;
        row.StartsOn = StartsOn;
        row.EndsOn = EndsOn;
        row.LocalMinute = LocalMinute;
        row.TimeZone = TimeZone;
        row.Months = [.. Months.Distinct().Order()];
        row.SkippedDays = [.. SkippedDays.Distinct().Order()];
        row.WarningDays = WarningDays;
        row.ProcedureId = ProcedureId;
    }

    /// <summary>Whether the periods stay the same.</summary>
    internal bool HasDatesOf(MaintenancePlanRevision row) =>
        (Unit, Every, StartsOn, EndsOn, LocalMinute, TimeZone)
            == (row.Unit, row.Every, row.StartsOn, row.EndsOn, row.LocalMinute, row.TimeZone)
        && row.Months.SequenceEqual(Months.Distinct().Order())
        && row.SkippedDays.SequenceEqual(SkippedDays.Distinct().Order());

    internal void Validate(DateTimeOffset now)
    {
        var errors = WorkOrderService.ErrorsOf(Title, Description, EstimateMinutes);
        if (Maintainer is { AssigneeId: null, TeamId: null, DepartmentId: null })
        {
            errors["assigneeId"] = ["maintenance.maintainer_required"];
        }

        if (Every is < 1 or > Recurrence.LongestDistance)
        {
            errors["every"] = ["recurrence.every_range"];
        }
        else if (WarningDays is < 0 or > LongestWarning || WarningDays > Unit.ShortestDays(Every))
        {
            // An earlier warning would make the work of several periods at once.
            errors["warningDays"] = ["maintenance.warning_range"];
        }

        if (LocalMinute is < 0 or > Recurrence.LastMinute)
        {
            errors["localMinute"] = ["recurrence.local_minute"];
        }

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (StartsOn < today.AddYears(-StartYears) || StartsOn > today.AddYears(StartYears))
        {
            errors["startsOn"] = ["maintenance.starts_range"];
        }

        if (EndsOn < StartsOn)
        {
            errors["endsOn"] = ["recurrence.ends_too_early"];
        }

        if (TimeZone is null || !TimeZoneNames.IsSupported(TimeZone))
        {
            errors["timeZone"] = ["not_supported"];
        }

        if (Months is null || Months.Any(month => month is < 1 or > LastMonth))
        {
            errors["months"] = ["maintenance.months_range"];
        }

        if (SkippedDays is null || SkippedDays.Count > MostSkippedDays)
        {
            errors["skippedDays"] = ["maintenance.skipped_days_range"];
        }

        RejectedException.ThrowIfAny(errors);
    }
}
