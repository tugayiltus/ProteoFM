using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

public enum EnvironmentMedium
{
    Waste,
    Water,
    Air,
    Noise,
}

/// <summary>
/// Something that an organization has to measure at one site, again and again. The rule and its limits are those of the
/// organization; the application knows none.
/// </summary>
public sealed class EnvironmentObligation : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "environment_obligation";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required EnvironmentMedium Medium { get; init; }

    public required string Name { get; set; }

    /// <summary>Where the requirement comes from, as the organization writes it down.</summary>
    public required string Source { get; set; }

    /// <summary>The membership of the person who sees to it. Empty when a team does.</summary>
    public Guid? ResponsibleId { get; set; }

    /// <summary>The team that sees to it. Empty when one person does.</summary>
    public Guid? TeamId { get; set; }

    /// <summary>The form of each record. A record gets the newest published version of it.</summary>
    public required Guid ProcedureId { get; init; }

    /// <summary>The number of the form that is held against the limits.</summary>
    public required Guid FieldId { get; init; }

    /// <summary>The unit of that number. A form that measures in another one does not fit any more.</summary>
    public required string Unit { get; init; }

    public required RecurrenceUnit PeriodUnit { get; init; }

    /// <summary>How many days, weeks or months one period has.</summary>
    public required int PeriodEvery { get; init; }

    /// <summary>The first day of the first period. All others are counted from it.</summary>
    public required DateOnly StartsOn { get; init; }

    /// <summary>The days after the last day of a period in which its record is still in time.</summary>
    public required int GraceDays { get; init; }

    /// <summary>No period begins after this day. The one that has begun is still owed. Empty: without an end.</summary>
    public DateOnly? EndsOn { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the worker looks again. Empty when nothing can become due any more.</summary>
    public DateTimeOffset? NextLookAt { get; set; }

    public int Version { get; set; } = 1;
}

public enum EnvironmentThresholdState
{
    Draft,
    Approved,
    Refused,
}

/// <summary>
/// One version of the limits of an obligation. Another person approves it. It never changes after that, and it judges only
/// the records that are handed in from then on.
/// </summary>
public sealed class EnvironmentThreshold : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "environment_threshold";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ObligationId { get; init; }

    /// <summary>Counts from 1.</summary>
    public required int Number { get; init; }

    /// <summary>The lowest value within the limit. Empty: no lower limit.</summary>
    public decimal? Least { get; init; }

    /// <summary>The highest value within the limit. Empty: no upper limit.</summary>
    public decimal? Most { get; init; }

    /// <summary>Why the organization sets these limits.</summary>
    public required string Basis { get; init; }

    public EnvironmentThresholdState State { get; set; }

    public required Guid WrittenBy { get; init; }

    public required DateTimeOffset WrittenAt { get; init; }

    /// <summary>Never the person who wrote it.</summary>
    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Why it was refused.</summary>
    public string? RefusalReason { get; set; }

    internal bool Holds(decimal value) => !(value < Least) && !(value > Most);
}

public enum EnvironmentOutcome
{
    Within,
    Outside,

    /// <summary>There was a value, but no approved limit at that moment. A later limit does not judge it.</summary>
    Unjudged,
}

/// <summary>One period of an obligation. It has no result until its record is handed in, and then it never changes.</summary>
public sealed class EnvironmentPeriod : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ObligationId { get; init; }

    public required DateOnly FirstDay { get; init; }

    public required DateOnly LastDay { get; init; }

    /// <summary>From this moment on the record is late.</summary>
    public required DateTimeOffset DueAt { get; init; }

    public decimal? Value { get; set; }

    /// <summary>The version of the limits that judged the value.</summary>
    public Guid? ThresholdId { get; set; }

    public EnvironmentOutcome? Outcome { get; set; }

    public DateTimeOffset? RecordedAt { get; set; }

    public Guid? RecordedBy { get; set; }
}

public enum EnvironmentBreachKind
{
    /// <summary>No record was there in time.</summary>
    Late,

    /// <summary>The value is outside the limits.</summary>
    Threshold,

    /// <summary>A document ended without a renewal.</summary>
    RenewalLapsed,
}

/// <summary>Joins one breach with its one case. The case is a finding, with its correction and its verification.</summary>
public sealed class EnvironmentBreach : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ObligationId { get; init; }

    /// <summary>Empty exactly for a document.</summary>
    public Guid? PeriodId { get; init; }

    public Guid? DocumentId { get; init; }

    public required EnvironmentBreachKind Kind { get; init; }

    public required Guid FindingId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>A paper of an obligation, such as a permit. A renewal is a new one that names the one before.</summary>
public sealed class EnvironmentDocument : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ObligationId { get; init; }

    public required string Name { get; init; }

    /// <summary>The number on the paper.</summary>
    public string? DocumentNumber { get; init; }

    /// <summary>The last day. Empty: it does not end.</summary>
    public DateOnly? ValidUntil { get; init; }

    /// <summary>The document that this one takes the place of.</summary>
    public Guid? RenewsId { get; init; }

    /// <summary>The scan of the paper. Null until somebody adds it, and again when it was harmful and is deleted.</summary>
    public Guid? FileId { get; set; }

    /// <summary>When people were told that it ends soon.</summary>
    public DateTimeOffset? RemindedAt { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
