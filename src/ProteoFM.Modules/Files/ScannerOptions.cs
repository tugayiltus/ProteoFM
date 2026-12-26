using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Files;

/// <summary>Where the scanner listens, and how long a refused file is kept.</summary>
public sealed class ScannerOptions
{
    public const string Section = "Scanner";

    /// <summary>The scanner has no password, so it belongs into a network that only the worker reaches.</summary>
    [Required]
    public string Host { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; set; } = 3310;

    /// <summary>Nobody can open the file in this time. After it the content is deleted.</summary>
    [Range(1, 365)]
    public int QuarantineDays { get; set; } = 30;
}
