namespace ProteoFM.Modules.Organizations;

/// <summary>An organization. One organization is one tenant.</summary>
public sealed class Tenant
{
    public const int DefaultRepeatDays = 30;
    public const int MostRepeatDays = 365;

    public required Guid Id { get; init; }

    public required string Slug { get; init; }

    public required string Name { get; set; }

    public string DefaultLocale { get; set; } = "en";

    public string TimeZone { get; set; } = "UTC";

    /// <summary>Null for an organization of the operator, who is not asked for it.</summary>
    public BusinessSector? Sector { get; set; }

    /// <summary>Whether the start page shows the next steps of a new organization.</summary>
    public bool IsTourOpen { get; set; }

    /// <summary>What the organization tells people about keeping and deleting their data. Its own words.</summary>
    public string? PersonalDataNote { get; set; }

    /// <summary>
    /// The days in which a fault of the same kind at the same asset counts as a repeated one. Only the view of the faults reads it.
    /// </summary>
    public int RepeatDays { get; set; } = DefaultRepeatDays;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
