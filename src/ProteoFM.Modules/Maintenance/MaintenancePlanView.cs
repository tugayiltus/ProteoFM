using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>Where a plan stands.</summary>
public enum MaintenancePlanState
{
    /// <summary>Nothing is published yet.</summary>
    Draft,
    Active,
    Suspended,

    /// <summary>Its last period has its work.</summary>
    Finished,
}

/// <summary>How a period looks in the calendar, in the lists and at the asset.</summary>
public enum MaintenanceStatus
{
    Coming,

    /// <summary>The target passed and the work is not closed.</summary>
    Late,
    Done,

    /// <summary>Its target passed without work.</summary>
    Missed,

    /// <summary>It gets no work, because the plan is suspended or was at that time.</summary>
    Suspended,

    /// <summary>Its work was cancelled.</summary>
    Cancelled,
}

/// <summary>Who does the maintenance.</summary>
public sealed record MaintenanceMaintainer(PersonItem? Assignee, NamedReference? Team, NamedReference? Department);

/// <param name="Id">The plan.</param>
/// <param name="FacilityId">The present site of the asset.</param>
/// <param name="HasDraft">Whether a change waits for its publication.</param>
/// <param name="NextDueAt">The next target without work, or null.</param>
public sealed record MaintenancePlanItem(
    Guid Id, string Title, AssetReference Asset, Guid FacilityId, MaintenancePlanState State, bool HasDraft,
    RecurrenceUnit Unit, int Every, DateOnly StartsOn, DateOnly? EndsOn, int LocalMinute, string TimeZone,
    int EstimateMinutes, MaintenanceMaintainer Maintainer, DateTimeOffset? NextDueAt);

/// <summary>What a plan shows of its procedure. The questions stay in the library.</summary>
public sealed record ProcedureReference(Guid Id, string Code, string Title);

/// <param name="Number">Counts the revisions of one plan from 1.</param>
/// <param name="Reason">Why the plan was changed.</param>
/// <param name="PublishedAt">Null for the draft.</param>
public sealed record MaintenanceRevisionDetails(
    int Number, MaintenanceTerms Terms, NamedReference Category, WorkTypeReference WorkType,
    MaintenanceMaintainer Maintainer, ProcedureReference? Procedure, string? Reason, DateTimeOffset? PublishedAt,
    string? CreatedBy, DateTimeOffset CreatedAt);

/// <param name="Current">What counts now, or null before the first publication.</param>
/// <param name="Draft">What counts after the next publication, or null.</param>
/// <param name="Revisions">All of them, the newest first.</param>
/// <param name="SuspendedBy">Null when the server suspended the plan, because its asset or place is out of use.</param>
public sealed record MaintenancePlanDetails(
    Guid Id, int Version, AssetReference Asset, Guid FacilityId, MaintenancePlanState State, DateTimeOffset? NextDueAt,
    DateTimeOffset? SuspendedAt, string? SuspendedBy, string? SuspensionReason, MaintenanceRevisionDetails? Current,
    MaintenanceRevisionDetails? Draft, IReadOnlyList<MaintenanceRevisionDetails> Revisions);

/// <param name="Facility">The site.</param>
/// <param name="Location">The names from the site down to the place of the asset.</param>
/// <param name="Periods">The next periods, at most twelve. The worker makes work for the same ones.</param>
public sealed record MaintenancePreview(
    AssetReference Asset, NamedReference Facility, IReadOnlyList<string> Location, string TimeZone, int EstimateMinutes,
    MaintenanceMaintainer Maintainer, IReadOnlyList<MaintenancePreviewPeriod> Periods);

/// <param name="WorkAt">When the work is made.</param>
public sealed record MaintenancePreviewPeriod(
    DateOnly PeriodOn, DateTimeOffset StartsAt, DateTimeOffset EndsAt, DateTimeOffset WorkAt);

/// <param name="PeriodOn">The day of the schedule. It names the period, also after it moved.</param>
/// <param name="FirstDueAt">The first target. It never changes.</param>
/// <param name="DueAt">The target that counts now.</param>
/// <param name="IsFirstDueBroken">Whether the first target passed before the work was closed, also when the period moved.</param>
/// <param name="WorkOrderId">Null without work, and when the person does not see the site of the work.</param>
public sealed record MaintenanceOccurrenceItem(
    Guid PlanId, DateOnly PeriodOn, string Title, AssetReference Asset, Guid FacilityId, NamedReference Category,
    MaintenanceStatus Status, DateTimeOffset FirstDueAt, DateTimeOffset DueAt, DateTimeOffset EndsAt, string TimeZone,
    bool IsFirstDueBroken, MaintenanceMaintainer Maintainer, Guid? WorkOrderId, string? WorkOrderNumber);

/// <summary>One change of a target.</summary>
public sealed record MaintenanceMoveItem(
    DateTimeOffset FromDueAt, DateTimeOffset ToDueAt, string Reason, string? MovedBy, DateTimeOffset MovedAt);

/// <param name="Moves">The changes of its target, the oldest first.</param>
public sealed record MaintenanceOccurrenceDetails(
    MaintenanceOccurrenceItem Occurrence, IReadOnlyList<MaintenanceMoveItem> Moves);

/// <summary>How many periods of a category have a status.</summary>
public sealed record MaintenanceCount(NamedReference Category, MaintenanceStatus Status, int Count);

/// <summary>Which periods a person asks for. The days count in the time zone of each plan.</summary>
/// <param name="From">The first day.</param>
/// <param name="To">The last day, at most 366 days in all and five years from now.</param>
public sealed record MaintenanceOccurrenceFilter(
    DateOnly From, DateOnly To, Guid? FacilityId, Guid? AssetId, Guid? PlanId, Guid? CategoryId,
    MaintenanceStatus? Status);

/// <param name="LastDoneAt">When planned maintenance was last closed.</param>
/// <param name="NextDueAt">The earliest target that is open. It lies in the past when the maintenance is late.</param>
/// <param name="Plans">Each published plan.</param>
public sealed record AssetMaintenance(
    DateTimeOffset? LastDoneAt, DateTimeOffset? NextDueAt, IReadOnlyList<AssetMaintenancePlan> Plans);

/// <summary>One plan as people who see the asset may see it.</summary>
public sealed record AssetMaintenancePlan(
    Guid Id, string Title, MaintenancePlanState State, string TimeZone, DateTimeOffset? LastDoneAt,
    DateTimeOffset? NextDueAt);
