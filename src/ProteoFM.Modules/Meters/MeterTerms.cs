using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

/// <summary>What people may change on a meter.</summary>
/// <param name="Name">What is measured, for example the operating hours.</param>
/// <param name="IntervalDays">1 to 365. So many days after a reading the next one is due.</param>
/// <param name="NextReadingAt">When the next reading is due, at most ten years from now.</param>
/// <param name="ReadingTitle">The title of the work that asks for a reading.</param>
/// <param name="ReadingWorkTypeId">The type of this work.</param>
/// <param name="ReadingTeamId">The team that reads the meter.</param>
public sealed record MeterTerms(
    string Name, [property: JsonRequired] int IntervalDays, [property: JsonRequired] DateTimeOffset NextReadingAt,
    string ReadingTitle, [property: JsonRequired] Guid ReadingWorkTypeId, [property: JsonRequired] Guid ReadingTeamId)
{
    private const int LongestInterval = 365;
    private const int NextReadingYears = 10;

    internal Dictionary<string, string[]> Check(DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", Name, Lengths.Name);
        errors.CheckText("readingTitle", ReadingTitle, Lengths.Name);
        if (IntervalDays is < 1 or > LongestInterval)
        {
            errors["intervalDays"] = ["meter.interval_range"];
        }

        if (NextReadingAt > now.AddYears(NextReadingYears) || NextReadingAt < now.AddYears(-NextReadingYears))
        {
            errors["nextReadingAt"] = ["meter.next_reading_range"];
        }

        return errors;
    }

    /// <summary>The work type and the team are written only after they were checked.</summary>
    internal void WriteTo(Meter meter, bool isActive, Guid userId)
    {
        if (isActive)
        {
            meter.ReadingWorkTypeId = ReadingWorkTypeId;
            meter.ReadingTeamId = ReadingTeamId;
        }

        meter.Name = Name.Trim();
        meter.IntervalDays = IntervalDays;
        meter.ReadingTitle = ReadingTitle.Trim();
        meter.NextReadingAt = NextReadingAt.ToUniversalTime();
        meter.IsActive = isActive;
        meter.ChangedBy = userId;
        meter.AskAt = isActive ? meter.NextReadingAt : null;
    }
}

/// <param name="AssetId">The meter stays with this asset.</param>
/// <param name="Unit">At most 20 characters, for example h, km or °C. It never changes.</param>
/// <param name="Kind">A counter only rises. A gauge shows a value of the moment. It never changes.</param>
/// <param name="Terms">What can change later.</param>
public sealed record NewMeter(
    [property: JsonRequired] Guid AssetId, string Unit, [property: JsonRequired] MeterKind Kind,
    [property: JsonRequired] MeterTerms Terms);

/// <param name="Version">The version that the person saw. Each reading makes a new one.</param>
/// <param name="IsActive">False takes the meter out of use. Its history stays.</param>
/// <param name="Terms">What the meter says from now on.</param>
public sealed record MeterChange(
    [property: JsonRequired] int Version, [property: JsonRequired] bool IsActive, [property: JsonRequired] MeterTerms Terms);

/// <param name="Value">At most four decimals.</param>
/// <param name="Unit">The unit in which it was read. Another one than that of the meter is refused.</param>
/// <param name="ObservedAt">When the meter was read. Null means now.</param>
/// <param name="WorkOrderId">Open work of this meter during which it was read. Null for none.</param>
/// <param name="Origin">The system that sends it, at most 50 characters. Null for a person who types it in.</param>
/// <param name="ExternalId">
/// The identifier of that system, at most 200 characters. The same reading counts once, also when it was sent to a measurement.
/// </param>
public sealed record NewMeterReading(
    [property: JsonRequired] decimal Value, string Unit, DateTimeOffset? ObservedAt, Guid? WorkOrderId,
    string? Origin = null, string? ExternalId = null);

/// <param name="Value">The right value. The time stays.</param>
/// <param name="Reason">Why the first value was wrong.</param>
public sealed record MeterCorrection([property: JsonRequired] decimal Value, string Reason);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Value">What the counter shows after it was replaced or set back.</param>
/// <param name="ObservedAt">When it happened, not before the present reading. Null means now.</param>
/// <param name="Reason">Why.</param>
public sealed record MeterReset(
    [property: JsonRequired] int Version, [property: JsonRequired] decimal Value, DateTimeOffset? ObservedAt, string Reason);

/// <summary>What a rule says: the value, and the work that it makes.</summary>
/// <param name="Threshold">The limit, or the units of use between two maintenances.</param>
/// <param name="StartValue">
/// The counter at the last maintenance, only for a rule by use. A new rule needs it. In a change it replaces what the finished
/// work says, and null keeps that.
/// </param>
/// <param name="Title">The title of the work.</param>
/// <param name="Description">What has to be done.</param>
/// <param name="WorkTypeId">An active type.</param>
/// <param name="CategoryId">An active category that is not sensitive, or null.</param>
/// <param name="Priority">How urgent the work is.</param>
/// <param name="TeamId">The team whose queue gets the work.</param>
public sealed record MeterRuleTerms(
    [property: JsonRequired] decimal Threshold, decimal? StartValue, string Title, string Description,
    [property: JsonRequired] Guid WorkTypeId, Guid? CategoryId, [property: JsonRequired] WorkPriority Priority,
    [property: JsonRequired] Guid TeamId)
{
    internal Dictionary<string, string[]> Check(MeterCondition condition, bool isNew)
    {
        var errors = WorkOrderService.ErrorsOf(Title, Description, estimate: null);
        if (!MeterValues.CanBeStored(Threshold) || (condition is MeterCondition.EveryUse && Threshold <= 0))
        {
            errors["threshold"] = ["meter.value_range"];
        }

        if (isNew && condition is MeterCondition.EveryUse && StartValue is null)
        {
            errors["startValue"] = ["required"];
        }
        else if (condition is not MeterCondition.EveryUse && StartValue is not null)
        {
            errors["startValue"] = ["not_supported"];
        }
        else if (StartValue is { } start && (start < 0 || !MeterValues.CanBeStored(start)))
        {
            errors["startValue"] = ["meter.value_range"];
        }

        return errors;
    }

    internal void WriteTo(MeterRule row)
    {
        row.Threshold = Threshold;
        row.Title = Title.Trim();
        row.Description = Description.Trim();
        row.Priority = Priority;
    }

    /// <summary>Only after the targets were checked.</summary>
    internal void WriteTargetsTo(MeterRule row)
    {
        row.WorkTypeId = WorkTypeId;
        row.CategoryId = CategoryId;
        row.TeamId = TeamId;
    }
}

/// <param name="Condition">Above, below, equal, or every so many units of use. It never changes.</param>
/// <param name="Terms">What can change later.</param>
public sealed record NewMeterRule(
    [property: JsonRequired] MeterCondition Condition, [property: JsonRequired] MeterRuleTerms Terms);

/// <param name="Version">The version that the person saw.</param>
/// <param name="IsActive">
/// False stops new work. The work that exists stays, and the rule keeps the work type, the category and the team that it had.
/// </param>
/// <param name="Terms">What the rule says from now on.</param>
public sealed record MeterRuleChange(
    [property: JsonRequired] int Version, [property: JsonRequired] bool IsActive,
    [property: JsonRequired] MeterRuleTerms Terms);

internal static class MeterValues
{
    internal const int Digits = 18;
    internal const int Decimals = 4;
    private const decimal Largest = 99_999_999_999_999m;

    public static bool CanBeStored(decimal value) =>
        Math.Abs(value) <= Largest && decimal.Round(value, Decimals) == value;
}
