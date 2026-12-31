using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Telemetry;

/// <summary>What the operator sets for the values of sensors.</summary>
public sealed class TelemetryOptions : IValidatableObject
{
    public const string Section = "Telemetry";

    /// <summary>After so many days the samples of a channel become sums of a quarter of an hour.</summary>
    [Range(2, 3650)]
    public int KeepSamplesDays { get; set; } = 90;

    /// <summary>After so many days the sums go too.</summary>
    [Range(2, 36500)]
    public int KeepSumsDays { get; set; } = 1826;

    /// <summary>A sample that is older than this when it comes is refused.</summary>
    [Range(1, 3650)]
    public int OldestSampleDays { get; set; } = 30;

    /// <summary>A sum is never made again, so no sample may come for a time that has one already.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (OldestSampleDays >= KeepSamplesDays)
        {
            yield return new ValidationResult(
                "Samples have to be kept longer than they may be late.", [nameof(OldestSampleDays)]);
        }

        if (KeepSamplesDays >= KeepSumsDays)
        {
            yield return new ValidationResult(
                "Sums have to be kept longer than samples.", [nameof(KeepSumsDays)]);
        }
    }
}
