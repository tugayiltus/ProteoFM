using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Identity;

/// <summary>How long a person stays signed in. The server checks both limits with every request.</summary>
public sealed class SessionOptions : IValidatableObject
{
    public const string Section = "Session";
    private const int Shortest = 5;
    private const int Longest = 24 * 60;

    /// <summary>The end of a session that nobody uses.</summary>
    [Range(Shortest, Longest)]
    public int IdleMinutes { get; set; } = 8 * 60;

    /// <summary>The end of every session, counted from the sign-in. A provider can only shorten it.</summary>
    [Range(Shortest, Longest)]
    public int AbsoluteMinutes { get; set; } = 10 * 60;

    internal TimeSpan Idle => TimeSpan.FromMinutes(IdleMinutes);

    internal TimeSpan Absolute => TimeSpan.FromMinutes(AbsoluteMinutes);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (IdleMinutes > AbsoluteMinutes)
        {
            yield return new ValidationResult(
                $"{Section}:{nameof(IdleMinutes)} must not be longer than {Section}:{nameof(AbsoluteMinutes)}.",
                [nameof(IdleMinutes)]);
        }
    }
}
