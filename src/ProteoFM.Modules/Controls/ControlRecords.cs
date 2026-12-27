using System.Text.Json.Serialization;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>What a person decides about a control plan.</summary>
/// <param name="Title">What the control is called.</param>
/// <param name="Type">What it looks at.</param>
/// <param name="InspectorId">The membership of the person who makes it, or null for an outside body.</param>
/// <param name="OutsideBody">The company or authority that makes it, or null for a member.</param>
/// <param name="Standard">The standard or rule that asks for it.</param>
/// <param name="Unit">What the period is counted in.</param>
/// <param name="Every">How many units lie between two controls.</param>
/// <param name="NextDueOn">The day of the next control.</param>
/// <param name="ReminderDays">How many days before that day the people are reminded.</param>
public sealed record ControlPlanTerms(
    string Title, [property: JsonRequired] ControlType Type, Guid? InspectorId, string? OutsideBody, string? Standard,
    [property: JsonRequired] RecurrenceUnit Unit, [property: JsonRequired] int Every,
    [property: JsonRequired] DateOnly NextDueOn, [property: JsonRequired] int ReminderDays)
{
    private const int MostReminderDays = 365;
    private const int DueYears = 30;

    internal void Validate()
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("title", Title, Lengths.Name);
        errors.CheckOptionalText("standard", Standard, Lengths.Name);
        errors.CheckOptionalText("outsideBody", OutsideBody, Lengths.Name);
        if (InspectorId is null == string.IsNullOrWhiteSpace(OutsideBody))
        {
            errors["inspectorId"] = ["control.one_inspector"];
        }

        if (!Enum.IsDefined(Type))
        {
            errors["type"] = ["not_supported"];
        }

        if (!Enum.IsDefined(Unit))
        {
            errors["unit"] = ["not_supported"];
        }

        if (Every is < 1 or > Recurrence.LongestDistance)
        {
            errors["every"] = ["recurrence.every_range"];
        }

        if (ReminderDays is < 0 or > MostReminderDays)
        {
            errors["reminderDays"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <param name="today">The present day at the site of the asset.</param>
    internal void RequireNearDueDay(DateOnly today)
    {
        if (NextDueOn < today.AddYears(-DueYears) || NextDueOn > today.AddYears(DueYears))
        {
            throw FieldChecks.NotSupported("nextDueOn");
        }
    }

    internal void WriteTo(ControlPlan plan)
    {
        plan.Title = Title.Trim();
        plan.Type = Type;
        plan.InspectorId = InspectorId;
        plan.OutsideBody = Trimmed(OutsideBody);
        plan.Standard = Trimmed(Standard);
        plan.Unit = Unit;
        plan.Every = Every;
        plan.NextDueOn = NextDueOn;
        plan.ReminderDays = ReminderDays;
    }

    internal static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <param name="AssetId">The plan stays with this asset.</param>
/// <param name="Terms">What the plan says.</param>
public sealed record NewControlPlan([property: JsonRequired] Guid AssetId, [property: JsonRequired] ControlPlanTerms Terms);

/// <param name="Version">The version that the person saw.</param>
/// <param name="IsActive">False takes the plan out of use. Its records stay.</param>
/// <param name="Terms">What the plan says from now on.</param>
public sealed record ControlPlanChange(
    [property: JsonRequired] int Version, [property: JsonRequired] bool IsActive,
    [property: JsonRequired] ControlPlanTerms Terms);

/// <param name="Version">The version that the person saw.</param>
/// <param name="PerformedOn">The day of the control.</param>
/// <param name="Outcome">What it found.</param>
/// <param name="Note">What else is worth knowing.</param>
public sealed record NewControlRecord(
    [property: JsonRequired] int Version, [property: JsonRequired] DateOnly PerformedOn,
    [property: JsonRequired] ControlOutcome Outcome, string? Note);

/// <summary>Where a plan stands today.</summary>
public enum ControlPlanState
{
    Planned,

    /// <summary>The time of the reminder has come.</summary>
    DueSoon,
    Overdue,
    Inactive,
}

/// <param name="Inspector">The member who makes the control, or null for an outside body.</param>
/// <param name="LastPerformedOn">The day of the latest record.</param>
/// <param name="LastOutcome">What the latest record says.</param>
public sealed record ControlPlanItem(
    Guid Id, int Version, AssetReference Asset, Guid FacilityId, string Title, ControlType Type, PersonItem? Inspector,
    string? OutsideBody, string? Standard, RecurrenceUnit Unit, int Every, DateOnly NextDueOn, int ReminderDays,
    ControlPlanState State, DateOnly? LastPerformedOn, ControlOutcome? LastOutcome)
{
    /// <summary>Always <c>compliance.no_guarantee</c>: the record is no guarantee that a law or a standard is met.</summary>
    public string Notice { get; } = ComplianceNotice.NoGuarantee;
}

/// <param name="RecordedBy">The name of whoever entered it, or null when that person is not a member any more.</param>
public sealed record ControlRecordItem(
    Guid Id, DateOnly DueOn, DateOnly PerformedOn, ControlOutcome Outcome, PersonItem? Inspector, string? OutsideBody,
    string? Note, string? RecordedBy, DateTimeOffset RecordedAt)
{
    /// <summary>Always <c>compliance.no_guarantee</c>: the record is no guarantee that a law or a standard is met.</summary>
    public string Notice { get; } = ComplianceNotice.NoGuarantee;
}
