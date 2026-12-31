using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>What a column shows. The names stay the same in every language.</summary>
public enum OperationColumnId
{
    Site,
    Building,
    Floor,
    Area,
    WorkType,
    Template,

    /// <summary>The number of the published procedure that the work was made with.</summary>
    ProcedureVersion,
    AssetGroup,
    Asset,
    Department,
    Team,
    Person,
    Priority,
    Status,
    MaintenanceStatus,
    Number,
    Title,
    OpenedBy,
    Vendor,
    Reason,
    Day,

    /// <summary>The Monday with which the week begins.</summary>
    Week,

    /// <summary>All the work of the row.</summary>
    Works,
    Opened,
    Completed,
    Cancelled,
    Open,

    /// <summary>What was open when the day or the period ended, or is open now when it has not ended.</summary>
    OpenAtEnd,
    Late,
    Unassigned,

    /// <summary>Completed work for which nobody entered net time.</summary>
    WithoutTime,

    /// <summary>The works behind the medians of the time.</summary>
    Samples,

    /// <summary>The works behind the median of the planned time.</summary>
    EstimateSamples,

    /// <summary>The works behind the median of the promised time.</summary>
    TargetSamples,

    /// <summary>The works that have both a planned and a net time.</summary>
    DeviationSamples,
    Periods,
    Evidence,

    /// <summary>The minutes of everybody added up, only those of the work itself: no way, no preparation, no documents.</summary>
    NetMinutes,
    WorksPerHour,

    /// <summary>The planned time.</summary>
    EstimateMinutes,

    /// <summary>From the first start to the last end of the work itself.</summary>
    ElapsedMinutes,

    /// <summary>The part of the elapsed time in which nobody worked.</summary>
    WaitingMinutes,

    /// <summary>The net minutes less the planned ones.</summary>
    DeviationMinutes,

    /// <summary>What the first promise of the service level allows from its start to the solution.</summary>
    TargetMinutes,

    /// <summary>From the previous target to the new one.</summary>
    MovedMinutes,
    CreatedAt,
    CalledAt,
    PlannedArrivalAt,
    ArrivedAt,
    StartedAt,
    DeliveredAt,
    ClosedAt,
    FirstDueAt,
    PreviousDueAt,
    DueAt,
    ChangedAt,
    Cost,

    /// <summary>The hour of the day at the site.</summary>
    Hour,

    /// <summary>The shifts of the site that are on in this hour.</summary>
    Shift,

    /// <summary>Requests that were entered, also those that still wait for their approval.</summary>
    Requests,

    /// <summary>Works that somebody worked on in this time. It says nothing about when they were entered.</summary>
    Worked,

    /// <summary>The time of the people in their shifts, without their absences.</summary>
    CapacityMinutes,

    /// <summary>Maintenance, measurement, inspection or fault.</summary>
    WorkGroup,

    /// <summary>Works that have a target. The share of the late ones is about them alone.</summary>
    WithTarget,

    /// <summary>From now to the target. Below zero when it has passed.</summary>
    LeftMinutes,

    /// <summary>What an asset did.</summary>
    Condition,
    FromAt,
    UntilAt,
    RunningMinutes,
    PlannedStopMinutes,
    UnplannedStopMinutes,

    /// <summary>Time of which nobody knows what the asset did. It is never counted as running.</summary>
    UnknownMinutes,

    /// <summary>The late works for each hundred with a target.</summary>
    LateRate,

    /// <summary>The works with a target in as many days before the period.</summary>
    PreviousWorks,
    PreviousLateRate,

    /// <summary>In points of a hundred. Above zero when more is late than before.</summary>
    RateDifference,

    /// <summary>What broke: the way it failed if somebody recorded it with the stop, else the category of the request.</summary>
    FaultKind,

    /// <summary>New faults. Neither planned work nor a work that was opened again.</summary>
    Faults,

    /// <summary>New faults with an earlier one of the same kind at the same asset, not longer ago than the organization set.</summary>
    RepeatedFaults,

    /// <summary>Works that a rule of repetition or a maintenance plan made.</summary>
    PlannedRepeats,

    /// <summary>Works that were opened again, each of them once.</summary>
    Reopened,

    /// <summary>How often works were opened again.</summary>
    Reopenings,
    Part,
    Unit,

    /// <summary>The first day of the month at the site.</summary>
    Month,

    /// <summary>What arrived from this vendor, less what went back.</summary>
    Received,

    /// <summary>What one unit cost by the order, with carriage and without tax.</summary>
    UnitPrice,

    /// <summary>What the received goods cost by the order, without tax.</summary>
    PaidAmount,

    /// <summary>What went into work, less what came back to the shelf, whoever delivered it.</summary>
    Used,

    /// <summary>How sure it is that the used parts came from the vendor.</summary>
    SupplierLink,

    /// <summary>Equal assets at the site.</summary>
    AssetCount,

    /// <summary>Those of them whose running time is known.</summary>
    AssetsWithHours,

    /// <summary>Works that put the part into one of the assets.</summary>
    Uses,
    UsePerHour,
    CostPerUse,

    /// <summary>How many intervals between two changes there are.</summary>
    Intervals,

    /// <summary>The middle of the days between two changes on the same asset.</summary>
    ChangeDays,
    HandedInAt,
    Score,
    Conformity,

    /// <summary>How many of the questions that applied have an answer.</summary>
    Answered,
    AnsweredRate,
    CriticalFailures,
    FindingCount,

    /// <summary>The findings whose correction somebody checked and accepted.</summary>
    Corrected,

    /// <summary>The middle time from a finding to its accepted correction.</summary>
    CorrectionMinutes,

    /// <summary>How many signatures count. Who signed is read at the inspection itself.</summary>
    Signatures,
    HoldReason,
    PausedAt,

    /// <summary>The age of the pause by the clock on the wall, also while the clock of the service level stands still.</summary>
    PausedMinutes,

    /// <summary>Every pause and postponement of the work so far, this one included.</summary>
    TotalWaitingMinutes,
    LastAction,
    LastActionAt,
}

public enum OperationColumnKind
{
    Text,
    WorkType,
    Status,
    MaintenanceStatus,
    Priority,

    /// <summary>A number of works. It can be followed to the list of them.</summary>
    Works,

    /// <summary>A number of something else.</summary>
    Number,
    Minutes,
    Rate,
    Day,
    Time,
    Money,

    /// <summary>An hour of the day at the site, from 0 to 23.</summary>
    Hour,

    /// <summary>One word of a fixed list.</summary>
    Term,

    /// <summary>A share of a hundred, or the difference between two of them.</summary>
    Percent,

    /// <summary>The unit in which a part is counted.</summary>
    Unit,
}

/// <summary>Why a cell has no value, or not all of it. A missing value is never shown as zero.</summary>
public enum OperationGap
{
    /// <summary>Nobody entered net time.</summary>
    NoTime,
    NoEstimate,

    /// <summary>There is no promise, or no target before this one.</summary>
    NoTarget,
    NoCost,

    /// <summary>It was not written down when it happened.</summary>
    NotKept,

    /// <summary>The reader lacks the right for this value at the site.</summary>
    NoRight,

    /// <summary>So few people worked on it that the value would tell about one of them.</summary>
    FewPersons,

    /// <summary>Labour is left out of the amounts, because the reader may not see it.</summary>
    WithoutLabour,

    /// <summary>The rows are about unlike work, so there is no value for all of them.</summary>
    NotComparable,

    /// <summary>There is nothing in the period that the value could be about.</summary>
    NoSamples,

    /// <summary>Without an asset and a kind of fault nothing can be compared.</summary>
    NoFaultKind,

    /// <summary>No order brought the part to the site.</summary>
    NoPurchase,

    /// <summary>Nobody recorded when the assets ran.</summary>
    HoursUnknown,

    /// <summary>The assets did not run in the period, so nothing can be divided by their hours.</summary>
    NoHours,
}

/// <summary>The words that a cell can hold. A screen and a file have a text for each of them.</summary>
public enum OperationTerm
{
    /// <summary>Planned maintenance, by time, by use or by condition.</summary>
    WorkOfMaintenance,

    /// <summary>Calibration and the watching of a condition.</summary>
    WorkOfMeasurement,
    WorkOfInspection,

    /// <summary>A repair, an emergency or a standstill.</summary>
    WorkOnFault,

    /// <summary>Every other kind of work.</summary>
    OtherWork,
    AssetRunning,
    AssetPlannedStop,
    AssetUnplannedStop,

    /// <summary>Nobody recorded what the asset did.</summary>
    AssetUnknown,

    /// <summary>No batch leads from the delivery to the use.</summary>
    LinkUncertain,
    InspectionConforming,

    /// <summary>A critical question failed. A finding that was closed later does not change it.</summary>
    InspectionNonconforming,
    HeldForParts,
    HeldForAccess,
    HeldForVendor,
    HeldForApproval,
    HeldForOther,
    ActionPaused,
    ActionAssigned,
    ActionCommented,
    ActionFileAdded,
    ActionTimeAdded,
    ActionRescheduled,
    ActionEscalated,
    ActionOfVendor,
    ActionOther,
}

public sealed record OperationColumn(OperationColumnId Id, OperationColumnKind Kind)
{
    /// <summary>The number of a cell is the length of its list of works.</summary>
    public bool OpensWorks => Kind is OperationColumnKind.Works;
}

public sealed record OperationAmount(string Currency, decimal Amount);

/// <summary>One value. Which field holds it follows from the kind of the column; the others are empty.</summary>
/// <param name="Value">A number, minutes or a rate.</param>
/// <param name="Amounts">One for each currency. They are never added up.</param>
/// <param name="Gap">Why the value is missing. With amounts: what they leave out.</param>
public sealed record OperationCell(
    string? Text = null, WorkTypeReference? WorkType = null, WorkOrderStatus? Status = null,
    MaintenanceStatus? MaintenanceStatus = null, WorkPriority? Priority = null, decimal? Value = null, DateOnly? Day = null,
    DateTimeOffset? At = null, IReadOnlyList<OperationAmount>? Amounts = null, OperationGap? Gap = null,
    OperationTerm? Term = null, PartUnit? Unit = null);

/// <param name="Key">Names the row in the question for its works.</param>
/// <param name="TimeZone">The zone of the site, in which the times are shown. Empty for a row without times.</param>
/// <param name="WorkOrderId">The work that the row opens, when it is about one and the reader sees it.</param>
/// <param name="InspectionId">The inspection that the row opens. Its answers and signatures are read there.</param>
/// <param name="Cells">In the order of the columns.</param>
/// <param name="Actions">What the reader may do in the work that the row opens. Null without such a work.</param>
public sealed record OperationRow(
    string Key, string? TimeZone, Guid? WorkOrderId, Guid? InspectionId, IReadOnlyList<OperationCell> Cells,
    OperationActions? Actions);

/// <summary>
/// What one person may do in one work now. It only says which steps to offer. Each step keeps its own address, and there the
/// right, the state, the reason and the version are checked again.
/// </summary>
/// <param name="Version">The version that a step has to name.</param>
/// <param name="IsCall">The work came in as a request or a call, so it can be given away with a reason and continued there.</param>
/// <param name="CanAssign">Whether this person can give the work to somebody else.</param>
/// <param name="CanResume">Whether this person can go on with it as the one who does the work.</param>
/// <param name="CanContinue">Whether this person can let the technician go on, as whoever takes the calls does.</param>
/// <param name="CanPostpone">Whether this person can put it aside until a later time.</param>
/// <param name="CanCancel">Whether this person can cancel it.</param>
public sealed record OperationActions(
    int Version, bool IsCall, bool CanAssign, bool CanResume, bool CanContinue, bool CanPostpone, bool CanCancel);

/// <summary>Which columns of the same rows make the pivot and its chart. There is no second answer for them.</summary>
public sealed record OperationPivot(
    IReadOnlyList<OperationColumnId> Rows, OperationColumnId Split, IReadOnlyList<OperationColumnId> Values);

/// <param name="Id">OP01 to OP11, V01 to V08, A13 or A21. It stays the same for ever.</param>
/// <param name="Reports">The reports of the catalogue that the view is a saved view of.</param>
/// <param name="Filters">The filters that the view takes, besides the period and the site. It refuses every other one.</param>
/// <param name="CanSplitByPerson">Whether the view has this split and the reader may see persons at every site of it.</param>
/// <param name="Obstacle">Null when this person can open the view.</param>
public sealed record OperationViewItem(
    string Id, IReadOnlyList<string> Reports, IReadOnlyList<OperationColumn> Columns, OperationPivot? Pivot,
    IReadOnlyList<OperationFilterField> Filters, bool CanSplitByPerson, ReportObstacle? Obstacle)
{
    /// <summary>Whether the state of the work can be a filter.</summary>
    public bool HasStatus => Filters.Contains(OperationFilterField.Status);
}

/// <param name="From">The first day that counts, also when the question named none.</param>
/// <param name="FromTime">When the first day begins to count, at each site by its own clock. Empty for the whole day.</param>
/// <param name="ToTime">The first moment of the last day that does not count.</param>
/// <param name="HidesPersons">At one site at least the reader sees neither names nor times of a few people.</param>
/// <param name="Totals">One cell for each column, for all rows and not only for this page.</param>
/// <param name="RepeatDays">The days in which a second fault counts as a repeated one. Only the view of the faults has it.</param>
public sealed record OperationView(
    string Id, DateTimeOffset AsOf, DateOnly From, TimeOnly? FromTime, DateOnly To, TimeOnly? ToTime, bool HidesPersons,
    IReadOnlyList<OperationColumn> Columns, IReadOnlyList<OperationCell> Totals, OperationPivot? Pivot,
    Page<OperationRow> Rows, int? RepeatDays = null);

/// <summary>One work behind a count.</summary>
/// <param name="WorkMinutes">All the time that was entered, or null when the reader may not see persons.</param>
/// <param name="HidesPerson">Whether the name and the time are left out for that reason.</param>
/// <param name="Actions">What the reader may do in it now.</param>
public sealed record OperationWork(
    Guid Id, string Number, WorkOrderStatus Status, WorkPriority Priority, WorkTypeReference WorkType, string Title,
    string FacilityName, string? QueueName, string? AssigneeName, string TimeZone, DateTimeOffset CreatedAt,
    DateTimeOffset? DueAt, DateTimeOffset? SubmittedAt, DateTimeOffset? ClosedAt, DateTimeOffset? CancelledAt,
    int? WorkMinutes, bool HidesPerson, OperationActions? Actions);

/// <summary>The filters that not every view has. A view about assets or parts is not about the state of a work.</summary>
public enum OperationFilterField
{
    WorkType,
    Status,
    Priority,
    Department,
    Team,

    /// <summary>The person who is assigned.</summary>
    Assignee,

    /// <summary>The shift in which the work was entered.</summary>
    Shift,

    /// <summary>The hour in which the work was entered, by the clock of its site.</summary>
    Hour,
}

/// <summary>The one set of filters of all operation views, of the works behind their counts and of their files.</summary>
/// <param name="Period">The days with the time of day, at each site by its own clock.</param>
/// <param name="ByPerson">Splits the view by person, where it has this split.</param>
/// <param name="AssigneeId">The membership of the person who is assigned.</param>
/// <param name="ShiftId">Only work that was entered while this shift of its site was on.</param>
/// <param name="Hour">Only work that was entered in this hour of the day, from 0 to 23, by the clock of its site.</param>
public sealed record OperationFilter(
    WorkPeriod? Period = null, Guid? FacilityId = null, Guid? WorkTypeId = null, WorkOrderStatus? Status = null,
    Guid? DepartmentId = null, Guid? TeamId = null, bool ByPerson = false, WorkPriority? Priority = null,
    Guid? AssigneeId = null, Guid? ShiftId = null, int? Hour = null);
