using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Importing;

/// <summary>The limits of an import, and the switch that closes it.</summary>
public sealed class ImportOptions
{
    public const string Section = "Imports";

    /// <summary>False closes new previews and applies. Finished imports can still be read.</summary>
    public bool Enabled { get; set; } = true;

    [Range(1, int.MaxValue)]
    public int LargestFileBytes { get; set; } = 2 * 1024 * 1024;

    /// <summary>The file with the form around it. The gateway has the same limit.</summary>
    [Range(1, int.MaxValue)]
    public int LargestRequestBytes { get; set; } = 3 * 1024 * 1024;

    [Range(1, int.MaxValue)]
    public int MostColumns { get; set; } = 256;

    [Range(1, int.MaxValue)]
    public int MostRows { get; set; } = 5000;

    [Range(1, int.MaxValue)]
    public int MostPeopleInFile { get; set; } = 200;

    /// <summary>In 24 hours, for one organization.</summary>
    [Range(1, int.MaxValue)]
    public int MostPeopleInDay { get; set; } = 200;

    /// <summary>For one account.</summary>
    [Range(1, int.MaxValue)]
    public int FilesPerMinute { get; set; } = 20;

    [Range(1, int.MaxValue)]
    public int MostReportedErrors { get; set; } = 200;

    /// <summary>How long a preview can be confirmed. After that the worker removes its rows.</summary>
    [Range(1, int.MaxValue)]
    public int PreviewHours { get; set; } = 24;

    /// <summary>A preview of this time or before is too old.</summary>
    public DateTimeOffset OldestPreview(DateTimeOffset now) => now - TimeSpan.FromHours(PreviewHours);
}
