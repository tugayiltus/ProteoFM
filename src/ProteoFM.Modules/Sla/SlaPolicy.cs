using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Sla;

/// <param name="Priority">The priority of the work.</param>
/// <param name="ResponseMinutes">Working minutes until the first response, or empty for no such target.</param>
/// <param name="ResolutionMinutes">Working minutes until the work is closed.</param>
public sealed record SlaTarget(
    [property: JsonRequired] WorkPriority Priority, int? ResponseMinutes,
    [property: JsonRequired] int ResolutionMinutes);

/// <summary>
/// One version of what an organization promises. The versions with the same facility follow each other, and those without
/// a facility hold for every facility that has none of its own.
/// </summary>
public sealed class SlaPolicy : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Empty for the whole organization.</summary>
    public required Guid? FacilityId { get; init; }

    /// <summary>Counts the versions from 1.</summary>
    public required int Number { get; init; }

    /// <summary>The calendar, not a version of it. A period takes the version that is in force at its start.</summary>
    public required Guid CalendarSeriesId { get; set; }

    /// <summary>At most one for each priority. Without any, the policy sets no targets.</summary>
    public required List<SlaTarget> Targets { get; set; }

    /// <summary>The reasons of a hold that stop the clock.</summary>
    public required List<HoldReason> PausingReasons { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Empty while this is a draft. A published version never changes.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    public int Version { get; set; } = 1;
}
