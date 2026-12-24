namespace ProteoFM.Modules.Organizations;

/// <summary>An organization. One organization is one tenant.</summary>
public sealed class Tenant
{
    public required Guid Id { get; init; }

    public required string Slug { get; init; }

    public required string Name { get; set; }

    public string DefaultLocale { get; set; } = "en";

    public string TimeZone { get; set; } = "UTC";

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
