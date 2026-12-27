using System.Text.Json.Serialization;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Controls;

/// <summary>What a person measured. Whether it lies inside the tolerance, only the server says.</summary>
/// <param name="AssetId">The device.</param>
/// <param name="Name">What was measured.</param>
/// <param name="ReferenceValue">What the device should show.</param>
/// <param name="Tolerance">How far it may be away from that, in both directions.</param>
/// <param name="MeasuredValue">What it shows.</param>
/// <param name="Unit">The unit of all three values.</param>
/// <param name="MeasuredAt">When it was measured.</param>
/// <param name="Note">What else is worth knowing.</param>
public sealed record NewCalibration(
    [property: JsonRequired] Guid AssetId, string Name, [property: JsonRequired] decimal ReferenceValue,
    [property: JsonRequired] decimal Tolerance, [property: JsonRequired] decimal MeasuredValue, string Unit,
    [property: JsonRequired] DateTimeOffset MeasuredAt, string? Note)
{
    /// <summary>How many digits of a value the database keeps, and how many of them after the point.</summary>
    internal const int Digits = 18;
    internal const int Decimals = 6;

    private const decimal Limit = 1_000_000_000_000m;

    internal void Validate(DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", Name, Lengths.Name);
        errors.CheckText("unit", Unit, Lengths.Code);
        errors.CheckOptionalText("note", Note, Lengths.Description);
        CheckValue(errors, "referenceValue", ReferenceValue);
        CheckValue(errors, "tolerance", Tolerance);
        CheckValue(errors, "measuredValue", MeasuredValue);
        if (Tolerance < 0)
        {
            errors["tolerance"] = ["calibration.negative_tolerance"];
        }

        if (MeasuredAt > now)
        {
            errors["measuredAt"] = ["control.in_the_future"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>A value that the database would round could change sides at the edge of the tolerance.</summary>
    private static void CheckValue(Dictionary<string, string[]> errors, string field, decimal value)
    {
        if (Math.Abs(value) >= Limit || decimal.Round(value, Decimals) != value)
        {
            errors[field] = ["calibration.too_exact"];
        }
    }
}

/// <param name="FindingId">The finding that a value outside opened.</param>
/// <param name="CreatedBy">The name of whoever entered it, or null when that person is not a member any more.</param>
public sealed record CalibrationItem(
    Guid Id, AssetReference Asset, Guid FacilityId, string Name, decimal ReferenceValue, decimal Tolerance,
    decimal MeasuredValue, string Unit, bool IsWithinTolerance, DateTimeOffset MeasuredAt, string? Note, Guid? FindingId,
    string? CreatedBy, DateTimeOffset CreatedAt)
{
    /// <summary>Always <c>compliance.no_guarantee</c>: the record is no guarantee that a law or a standard is met.</summary>
    public string Notice { get; } = ComplianceNotice.NoGuarantee;
}
