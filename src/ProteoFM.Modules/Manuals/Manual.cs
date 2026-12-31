using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Manuals;

/// <summary>
/// One edition of a manual that a person marked as the manual of a manufacturer and a model (ADR-0086). Its manufacturer,
/// model, edition and file never change, so that a source always leads to the words that it was taken from.
/// </summary>
public sealed class Manual : ITenantOwned
{
    internal const string Subject = "manual";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>All editions of one manual share it.</summary>
    public required Guid SeriesId { get; init; }

    public required string Title { get; init; }

    public required string Manufacturer { get; init; }

    public required string Model { get; init; }

    /// <summary>The version as it is printed on the manual.</summary>
    public required string Edition { get; init; }

    /// <summary>The first day on which it is in force.</summary>
    public required DateOnly StartsOn { get; init; }

    /// <summary>The first day on which it is not in force any more. Empty while nobody knows an end.</summary>
    public DateOnly? EndsOn { get; set; }

    /// <summary>As the person counted it. Empty when nobody knows it.</summary>
    public int? PageCount { get; init; }

    /// <summary>The PDF. Without a clean one no step comes from the manual.</summary>
    public Guid? FileId { get; set; }

    /// <summary>The edition that took its place.</summary>
    public Guid? ReplacedById { get; set; }

    public DateTimeOffset? WithdrawnAt { get; set; }

    public string? WithdrawalReason { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    public bool IsInForce(DateOnly today) =>
        WithdrawnAt is null && StartsOn <= today && (EndsOn is not { } end || today < end);

    /// <summary>
    /// Whether steps from it have to be looked at again. A replaced one has ended as soon as the next edition is known, even
    /// when that edition starts later.
    /// </summary>
    public bool HasEnded(DateOnly today) => WithdrawnAt is not null || ReplacedById is not null || EndsOn <= today;
}
