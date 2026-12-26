using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Trials;

/// <summary>What changes for an organization when its trial is over. Nothing is ever deleted.</summary>
public enum TrialEnd
{
    /// <summary>People work on as before. The administrator sees that the time is over.</summary>
    KeepOpen,

    /// <summary>People sign in and read, but change nothing.</summary>
    ReadOnly,
}

/// <summary>Whether organizations can try the product for a time. The operator decides about all of it.</summary>
public sealed class TrialOptions
{
    public const string Section = "Trial";

    /// <summary>False offers no trial and ends every limit of a trial that has begun.</summary>
    public bool Enabled { get; set; }

    [Range(1, 3650)]
    public int Days { get; set; } = 30;

    /// <summary>How long the data stays after the end. It is only shown. Null means without a limit.</summary>
    [Range(1, 36500)]
    public int? KeepDataDays { get; set; }

    [EnumDataType(typeof(TrialEnd))]
    public TrialEnd AtEnd { get; set; } = TrialEnd.KeepOpen;

    /// <summary>Where an administrator asks how to go on. Only a secure address.</summary>
    [RegularExpression(@"https://\S+")]
    public string? ContactUrl { get; set; }
}
