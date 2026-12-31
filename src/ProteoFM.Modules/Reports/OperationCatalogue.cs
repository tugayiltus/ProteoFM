using ProteoFM.Modules.Identity;
using static ProteoFM.Modules.Reports.OperationColumnId;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// The operation views. Each is a saved view of reports that the catalogue already has, with its own columns, and no report
/// of its own (ADR-0077).
/// </summary>
internal static class OperationCatalogue
{
    private static readonly Permission[] Work = [Permission.ViewWorkOrders];
    private static readonly Permission[] Assets = [Permission.ViewAssets];
    private static readonly Permission[] Planning = [Permission.ViewWorkOrders, Permission.ManageWorkOrders];

    /// <summary>What a period of a plan can be asked by. It may have no work yet, so nobody entered it at some hour.</summary>
    private static readonly OperationFilterField[] OfPlans =
        [OperationFilterField.WorkType, OperationFilterField.Department, OperationFilterField.Team];

    public static IReadOnlyList<OperationDefinition> All { get; } =
    [
        new("OP01", ["R02"], Work,
            Columns(Site, WorkType, Department, Team, Completed, NetMinutes, WorksPerHour, WithoutTime),
            (all, question, token) => all.Times.ProductivityAsync(question, token))
        {
            Pivot = new OperationPivot([Site, Department, Team], WorkType, [Completed, NetMinutes, WorksPerHour]),
        },
        new("OP02", ["R01", "R32"], Work,
            Columns(
                Number, Title, Site, WorkType, Status, CalledAt, PlannedArrivalAt, ArrivedAt, StartedAt, DeliveredAt, ClosedAt,
                Vendor, Evidence, Works),
            (all, question, token) => all.Works.ServiceAsync(question, token)),
        new("OP03", ["R07", "R11"], Work,
            Columns(
                WorkType, Template, ProcedureVersion, AssetGroup, Person, Completed, Samples, NetMinutes, ElapsedMinutes,
                WaitingMinutes, EstimateSamples, EstimateMinutes, DeviationSamples, DeviationMinutes, TargetSamples,
                TargetMinutes),
            (all, question, token) => all.Times.PerformanceAsync(question, token))
        {
            HasPersonSplit = true,
        },
        new("OP04", ["R01", "R02", "R03"], Work, Columns(Day, Opened, Completed, Cancelled, OpenAtEnd),
            (all, question, token) => all.Works.TrendAsync(question, token)),
        new("OP05", ["R13", "R14"], Planning,
            Columns(Title, Asset, Site, MaintenanceStatus, FirstDueAt, DueAt, Department, Team, Person, Number, Periods),
            (all, question, token) => all.Plans.WaitingAsync(question, token))
        {
            Filters = OfPlans,
            LooksBothWays = true,
        },
        new("OP06", ["R09"], Planning,
            Columns(
                Number, Title, Site, WorkType, ChangedAt, PreviousDueAt, DueAt, MovedMinutes, Reason, Department, Team, Works),
            (all, question, token) => all.Plans.PostponedAsync(question, token))
        {
            Filters = [.. OfPlans, OperationFilterField.Status],
        },
        new("OP07", ["R02", "R03", "R04"], Work, Columns(Department, Week, Works, Completed, Late),
            (all, question, token) => all.Works.DepartmentsAsync(question, token)),
        new("OP08", ["R01", "R03"], Work, Columns(Site, Building, Floor, Area, Works, Open, Completed),
            (all, question, token) => all.Works.LocationsAsync(question, token)),
        new("OP09", ["R01"], Work, Columns(WorkType, Priority, Status, Works),
            (all, question, token) => all.Works.KindsAsync(question, token)),
        new("OP10", ["R03", "R05"], Work, Columns(Site, Department, Team, Works, Open, Unassigned, Late),
            (all, question, token) => all.Works.QueuesAsync(question, token)),
        new("OP11", ["R01", "R42"], Work,
            Columns(
                Number, Title, Site, WorkType, Priority, Status, Department, Team, OpenedBy, CreatedAt, ClosedAt, NetMinutes,
                Cost, Works),
            (all, question, token) => all.Works.TasksAsync(question, token)),
        new("V01", ["R01", "R07", "R10"], Work,
            Columns(Site, Hour, Shift, Requests, Opened, Worked, NetMinutes, CapacityMinutes),
            (all, question, token) => all.Interventions.HoursAsync(question, token))
        {
            Pivot = new OperationPivot([Hour], Site, [Requests, Opened, Worked, NetMinutes, CapacityMinutes]),
        },
        new("V02", ["R01", "R02"], Work,
            Columns(WorkGroup, WorkType, Site, Building, Floor, Area, Works, Open, Completed),
            (all, question, token) => all.Interventions.GroupsAsync(question, token))
        {
            Pivot = new OperationPivot([Site, Building], WorkGroup, [Works, Open, Completed]),
        },
        new("V03", ["R20", "R42"], [Permission.ViewWorkOrders, Permission.ViewAssets],
            Columns(Site, Asset, FaultKind, Faults, RepeatedFaults, PlannedRepeats, Reopened, Reopenings),
            (all, question, token) => all.Interventions.FaultsAsync(question, token)),
        new("V04", ["R03", "R05", "R42"], Work,
            Columns(
                Number, Title, Site, WorkType, Priority, Status, FirstDueAt, DueAt, LeftMinutes, Person, Late, Unassigned, Works),
            (all, question, token) => all.Interventions.AgeingAsync(question, token)),
        new("V05", ["R19"], Assets,
            Columns(
                Asset, Site, Condition, FromAt, UntilAt, RunningMinutes, PlannedStopMinutes, UnplannedStopMinutes,
                UnknownMinutes),
            (all, question, token) => all.Assets.ConditionsAsync(question, token))
        {
            Filters = [],
        },
        new("V06", ["R03", "R05"], Work,
            Columns(
                Site, Building, Department, Works, WithTarget, Late, LateRate, PreviousWorks, PreviousLateRate, RateDifference),
            (all, question, token) => all.Interventions.TrendAsync(question, token)),
        new("V07", ["R20", "R37", "R40"], [Permission.ViewWorkOrders, Permission.ViewStock, Permission.ViewVendors],
            Columns(
                Site, Vendor, Part, Unit, Month, Received, UnitPrice, PaidAmount, Used, Faults, SupplierLink),
            (all, question, token) => all.Supply.SuppliersAsync(question, token))
        {
            Filters = [],
        },
        new("V08", ["R24", "R25", "R26", "R28"], Work,
            Columns(
                HandedInAt, Title, Site, Asset, Number, Conformity, Score, Answered, AnsweredRate, CriticalFailures, FindingCount,
                Corrected, CorrectionMinutes, Signatures, Works),
            (all, question, token) => all.Inspections.AnswersAsync(question, token))
        {
            Filters = [],
        },
        new("A13", ["R09"], Work,
            Columns(
                Number, Title, Site, WorkType, Priority, HoldReason, Reason, PausedAt, PausedMinutes, TotalWaitingMinutes,
                LastAction, LastActionAt, Team, Person, DueAt, Works),
            (all, question, token) => all.Pauses.PausedAsync(question, token))
        {
            Filters = [.. Enum.GetValues<OperationFilterField>().Where(field => field is not OperationFilterField.Status)],
        },
        new("A21", ["R19", "R37"], [Permission.ViewWorkOrders, Permission.ViewStock, Permission.ViewAssets],
            Columns(
                Site, AssetGroup, AssetCount, Part, Unit, Vendor, SupplierLink, Uses, Used, AssetsWithHours, RunningMinutes,
                UsePerHour, CostPerUse, Intervals, ChangeDays),
            (all, question, token) => all.Supply.EqualAssetsAsync(question, token))
        {
            Filters = [],
        },
    ];

    public static OperationDefinition? Find(string id) =>
        All.SingleOrDefault(view => string.Equals(view.Id, id, StringComparison.Ordinal));

    private static OperationColumn[] Columns(params OperationColumnId[] ids) =>
        [.. ids.Select(id => new OperationColumn(id, KindOf(id)))];

    private static OperationColumnKind KindOf(OperationColumnId id) => id switch
    {
        WorkType => OperationColumnKind.WorkType,
        Priority => OperationColumnKind.Priority,
        Status => OperationColumnKind.Status,
        MaintenanceStatus => OperationColumnKind.MaintenanceStatus,
        Day or Week or Month => OperationColumnKind.Day,
        Works or Opened or Completed or Cancelled or Open or OpenAtEnd or Late or Unassigned or WithoutTime or Samples
            or EstimateSamples or TargetSamples or DeviationSamples or Requests or Worked or WithTarget or PreviousWorks
            or Faults or RepeatedFaults or PlannedRepeats or Reopened or Uses => OperationColumnKind.Works,
        Periods or Evidence or Reopenings or Received or Used or AssetCount or AssetsWithHours or Intervals or ChangeDays
            or Score or Answered or CriticalFailures or FindingCount or Corrected
            or Signatures => OperationColumnKind.Number,
        NetMinutes or EstimateMinutes or ElapsedMinutes or WaitingMinutes or DeviationMinutes or TargetMinutes
            or MovedMinutes or CapacityMinutes or LeftMinutes or RunningMinutes or PlannedStopMinutes
            or UnplannedStopMinutes or UnknownMinutes or CorrectionMinutes or PausedMinutes
            or TotalWaitingMinutes => OperationColumnKind.Minutes,
        WorksPerHour or UsePerHour => OperationColumnKind.Rate,
        CreatedAt or CalledAt or PlannedArrivalAt or ArrivedAt or StartedAt or DeliveredAt or ClosedAt or FirstDueAt
            or PreviousDueAt or DueAt or ChangedAt or FromAt or UntilAt or HandedInAt or PausedAt
            or LastActionAt => OperationColumnKind.Time,
        Cost or UnitPrice or PaidAmount or CostPerUse => OperationColumnKind.Money,
        Hour => OperationColumnKind.Hour,
        WorkGroup or Condition or SupplierLink or Conformity or HoldReason or LastAction => OperationColumnKind.Term,
        LateRate or PreviousLateRate or RateDifference or AnsweredRate => OperationColumnKind.Percent,
        Unit => OperationColumnKind.Unit,
        _ => OperationColumnKind.Text,
    };
}
