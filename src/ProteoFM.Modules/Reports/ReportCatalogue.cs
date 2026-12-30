using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Reports;

public enum ReportGroup
{
    Operations,
    Maintenance,
    Inspection,
    MaterialAndCost,
}

/// <summary>What the days of a question mean for a report.</summary>
public enum ReportTime
{
    /// <summary>The report shows how things are now and takes no days.</summary>
    Now,

    /// <summary>The report is about all the days together, so a row has no day of its own.</summary>
    Range,

    /// <summary>Every row belongs to one day.</summary>
    Days,
}

/// <summary>What the rows of a report can be added up by.</summary>
public enum ReportDimension
{
    Site,
    Team,
    Asset,
    Kind,
    Day,
    Month,
}

/// <summary>The services that read the facts.</summary>
public sealed record ReportSources(
    OperationsReports Operations, MaintenanceReports Maintenance, InspectionReports Inspection, MaterialReports Material);

internal delegate Task<List<ReportFact>> ReadReport(
    ReportSources sources, ReportQuestion question, CancellationToken cancellationToken);

/// <summary>Everything that tells one report from another.</summary>
/// <param name="Id">Stays the same for ever. Saved cards and schedules name it.</param>
/// <param name="Source">The record that the rows come from.</param>
/// <param name="TimeField">The time that puts a row on a day, or null when the report takes no days.</param>
/// <param name="Subject">What a row opens.</param>
/// <param name="Needs">The rights that the reader needs at a site, besides the one to see reports.</param>
internal sealed record ReportDefinition(
    string Id, ReportGroup Group, ReportFold Fold, ReportUnit Unit, string Source, string? TimeField, ReportSubject Subject,
    Permission[] Needs, ReadReport? Read)
{
    /// <summary>A year with its last day, in a year with a leap day.</summary>
    private const int Year = 366;

    /// <summary>One of these is enough, when it is not empty.</summary>
    public Permission[] NeedsOneOf { get; init; } = [];

    public ReportTime Time { get; init; } = TimeField is null ? ReportTime.Now : ReportTime.Days;

    public bool HasTeam { get; init; }

    public bool HasAsset { get; init; }

    public bool HasKind { get; init; } = true;

    /// <summary>Without days the report shows the next ones, not the last ones.</summary>
    public bool LooksAhead { get; init; }

    public int LongestRange { get; init; } = Year;

    public IReadOnlyList<ReportDimension> Dimensions =>
    [
        ReportDimension.Site,
        .. HasTeam ? [ReportDimension.Team] : Array.Empty<ReportDimension>(),
        .. HasAsset ? [ReportDimension.Asset] : Array.Empty<ReportDimension>(),
        .. HasKind ? [ReportDimension.Kind] : Array.Empty<ReportDimension>(),
        .. Time is ReportTime.Days ? [ReportDimension.Day, ReportDimension.Month] : Array.Empty<ReportDimension>(),
    ];

    /// <summary>The sites at which these grants give every right that the report needs.</summary>
    public bool IsOpenAt(IReadOnlyCollection<AccessGrant> grants, Guid facilityId) =>
        Read is not null && AccessRules.IsAllowed(grants, Permission.ViewReports, facilityId)
        && Needs.All(right => AccessRules.IsAllowed(grants, right, facilityId))
        && (NeedsOneOf.Length == 0 || NeedsOneOf.Any(right => AccessRules.IsAllowed(grants, right, facilityId)));
}

/// <summary>
/// Every report that there is. A report is a line here and one method that reads its facts; filters, totals, groups, rows and
/// files are the same for all of them (ADR-0073).
/// </summary>
internal static class ReportCatalogue
{
    /// <summary>Waits for the health score of assets. It stands here so that nobody looks for it in vain.</summary>
    public const string HealthAndRisk = "health_risk";

    private static readonly Permission[] Work = [Permission.ViewWorkOrders];
    private static readonly Permission[] Planning = [Permission.ManageWorkOrders];
    private static readonly Permission[] Assets = [Permission.ViewAssets];
    private static readonly Permission[] Stock = [Permission.ViewStock];
    private static readonly Permission[] Vendors = [Permission.ViewVendors, Permission.ViewWorkOrders];
    private static readonly Permission[] Costs = [Permission.ViewStockCosts];
    private static readonly Permission[] Buying = [Permission.ManagePurchases, Permission.ApprovePurchases];

    public static IReadOnlyList<ReportDefinition> All { get; } =
    [
        Operation("R01", ReportFold.Sum, ReportUnit.Count, "work_orders", "created_at", (all, question, token) =>
            all.Operations.OpenedAsync(question, token)),
        Operation("R02", ReportFold.Sum, ReportUnit.Count, "work_orders", "closed_at", (all, question, token) =>
            all.Operations.CompletedAsync(question, token)),
        Operation("R03", ReportFold.Sum, ReportUnit.Count, "work_orders", null, (all, question, token) =>
            all.Operations.LoadAsync(question, token)),
        Operation("R04", ReportFold.Sum, ReportUnit.Count, "work_orders", null, (all, question, token) =>
            all.Operations.LateAsync(question, token)),
        Operation("R05", ReportFold.Mean, ReportUnit.Minutes, "work_orders", "created_at", (all, question, token) =>
            all.Operations.FirstAssignmentAsync(question, token)),
        Operation("R06", ReportFold.Mean, ReportUnit.Minutes, "sla_periods", "ended_at", (all, question, token) =>
            all.Operations.ResponseAsync(question, token)),
        Operation("R07", ReportFold.Share, ReportUnit.Percent, "sla_periods", "ended_at", (all, question, token) =>
            all.Operations.ResolutionAsync(question, token)),
        Operation("R08", ReportFold.Sum, ReportUnit.Count, "escalations", "created_at", (all, question, token) =>
            all.Operations.EscalatedAsync(question, token)),
        Operation("R09", ReportFold.Sum, ReportUnit.Hours, "work_orders", "occurred_at", (all, question, token) =>
            all.Operations.StopsAsync(question, token)),
        new ReportDefinition(
            "R10", ReportGroup.Operations, ReportFold.Share, ReportUnit.Percent, "shifts", "starts_at", ReportSubject.Person,
            Planning, (all, question, token) => all.Operations.CapacityAsync(question, token))
        {
            HasTeam = true,
            LongestRange = OperationsReports.LongestCapacity,
        },
        Operation("R11", ReportFold.Sum, ReportUnit.Minutes, "work_orders", "closed_at", (all, question, token) =>
            all.Operations.EstimateAsync(question, token)),

        Period("R12", ReportFold.Share, ReportUnit.Percent, false, (all, question, token) =>
            all.Maintenance.ComplianceAsync(question, token)),
        Period("R13", ReportFold.Sum, ReportUnit.Count, true, (all, question, token) =>
            all.Maintenance.ComingAsync(question, token)),
        Period("R14", ReportFold.Sum, ReportUnit.Count, false, (all, question, token) =>
            all.Maintenance.MissedAsync(question, token)),
        Operation("R15", ReportFold.Share, ReportUnit.Percent, "work_orders", "created_at", (all, question, token) =>
            all.Operations.PreventiveAsync(question, token)) with { Group = ReportGroup.Maintenance },
        Operation("R16", ReportFold.Mean, ReportUnit.Hours, "work_orders", "closed_at", (all, question, token) =>
            all.Operations.RepairTimeAsync(question, token)) with { Group = ReportGroup.Maintenance },
        Reliability("R17", ReportFold.Mean, ReportUnit.Hours, (all, question, token) =>
            all.Maintenance.BetweenFailuresAsync(question, token)),
        Reliability("R18", ReportFold.Share, ReportUnit.Percent, (all, question, token) =>
            all.Maintenance.AvailabilityAsync(question, token)),
        Reliability("R19", ReportFold.Sum, ReportUnit.Hours, (all, question, token) =>
            all.Maintenance.DowntimeAsync(question, token)),
        Reliability("R20", ReportFold.Sum, ReportUnit.Count, (all, question, token) =>
            all.Maintenance.FailuresAsync(question, token)) with { Time = ReportTime.Days, HasKind = true },
        new ReportDefinition(
            "R21", ReportGroup.Maintenance, ReportFold.Sum, ReportUnit.Quantity, "meter_readings", "observed_at",
            ReportSubject.Meter, Assets, (all, question, token) => all.Maintenance.UseAsync(question, token))
        {
            Time = ReportTime.Range,
            HasAsset = true,
            HasKind = false,
        },
        new ReportDefinition(
            "R22", ReportGroup.Maintenance, ReportFold.Lowest, ReportUnit.Days, "assets", "warranty_ends_on",
            ReportSubject.Asset, Assets, (all, question, token) => all.Maintenance.WarrantyAsync(question, token))
        {
            HasAsset = true,
            HasKind = false,
            LooksAhead = true,
        },

        Check("R23", ReportFold.Share, ReportUnit.Percent, "inspection_rounds", "period_on", ReportSubject.InspectionRound,
            (all, question, token) => all.Inspection.RoundsAsync(question, token)) with { HasTeam = true, HasAsset = false },
        Check("R24", ReportFold.Mean, ReportUnit.Points, "inspections", "handed_in_at", ReportSubject.Inspection,
            (all, question, token) => all.Inspection.ScoresAsync(question, token)),
        Check("R25", ReportFold.Sum, ReportUnit.Count, "inspections", "handed_in_at", ReportSubject.Inspection,
            (all, question, token) => all.Inspection.CriticalAsync(question, token)),
        Check("R26", ReportFold.Sum, ReportUnit.Count, "inspections", null, ReportSubject.Inspection,
            (all, question, token) => all.Inspection.MissingAsync(question, token)),
        Check("R27", ReportFold.Mean, ReportUnit.Days, "findings", null, ReportSubject.Finding,
            (all, question, token) => all.Inspection.OpenFindingsAsync(question, token)),
        Check("R28", ReportFold.Share, ReportUnit.Percent, "findings", "due_at", ReportSubject.Finding,
            (all, question, token) => all.Inspection.CorrectedAsync(question, token)),
        Check("R29", ReportFold.Sum, ReportUnit.Count, "findings", "created_at", ReportSubject.Finding,
            (all, question, token) => all.Inspection.RepeatedAsync(question, token)) with { Time = ReportTime.Range },
        Check("R30", ReportFold.Sum, ReportUnit.Count, "control_plans", null, ReportSubject.ControlPlan,
            (all, question, token) => all.Inspection.CalibrationAsync(question, token)) with
        {
            Needs = Assets,
            HasKind = false,
        },
        Check("R31", ReportFold.Lowest, ReportUnit.Days, "certificates", "valid_until", ReportSubject.Certificate,
            (all, question, token) => all.Inspection.DocumentsAsync(question, token)) with
        {
            Needs = Assets,
            HasKind = false,
            LooksAhead = true,
        },
        Check("R32", ReportFold.Share, ReportUnit.Percent, "vendor_jobs", "service_due_at", ReportSubject.Vendor,
            (all, question, token) => all.Inspection.ServiceAsync(question, token)) with { Needs = Vendors, HasAsset = false },
        Check("R33", ReportFold.Mean, ReportUnit.Points, "vendor_ratings", "rated_at", ReportSubject.Vendor,
            (all, question, token) => all.Inspection.RatingsAsync(question, token)) with { Needs = Vendors, HasAsset = false },

        Material("R34", ReportFold.Sum, ReportUnit.Quantity, "stock_balances", null, ReportSubject.Part,
            (all, question, token) => all.Material.BalanceAsync(question, token)),
        Material("R35", ReportFold.Sum, ReportUnit.Count, "stock_balances", null, ReportSubject.Part,
            (all, question, token) => all.Material.CriticalAsync(question, token)) with { HasKind = false },
        Material("R36", ReportFold.Highest, ReportUnit.Days, "stock_movements", null, ReportSubject.Part,
            (all, question, token) => all.Material.SlowAsync(question, token)),
        Material("R37", ReportFold.Sum, ReportUnit.Quantity, "stock_movements", "moved_at", ReportSubject.WorkOrder,
            (all, question, token) => all.Material.ConsumedAsync(question, token)) with
        {
            Needs = [Permission.ViewStock, Permission.ViewWorkOrders],
            HasTeam = true,
            HasAsset = true,
        },
        Material("R38", ReportFold.Sum, ReportUnit.Quantity, "stock_movements", "moved_at", ReportSubject.Part,
            (all, question, token) => all.Material.CountedAsync(question, token)),
        Material("R39", ReportFold.Sum, ReportUnit.Quantity, "purchase_order_lines", null, ReportSubject.PurchaseOrder,
            (all, question, token) => all.Material.PendingAsync(question, token)) with
        {
            Needs = [],
            NeedsOneOf = [.. Buying, Permission.ReceiveStock],
        },
        Material("R40", ReportFold.Mean, ReportUnit.Days, "purchase_receipts", "recorded_at", ReportSubject.PurchaseOrder,
            (all, question, token) => all.Material.DeliveryAsync(question, token)) with
        {
            Needs = [],
            NeedsOneOf = [.. Buying, Permission.ReceiveStock],
        },
        Material("R41", ReportFold.Highest, ReportUnit.Money, "supplier_offers", null, ReportSubject.Part,
            (all, question, token) => all.Material.OffersAsync(question, token)) with
        {
            Needs = [],
            NeedsOneOf = Buying,
            HasKind = false,
        },
        Material("R42", ReportFold.Mean, ReportUnit.Money, "cost_entries", "cost_on", ReportSubject.WorkOrder,
            (all, question, token) => all.Material.CostPerWorkAsync(question, token)) with
        {
            Needs = [Permission.ViewStockCosts, Permission.ViewWorkOrders],
            Time = ReportTime.Range,
            HasTeam = true,
            HasAsset = true,
            HasKind = false,
        },
        Material("R43", ReportFold.Sum, ReportUnit.Money, "budgets", "starts_on", ReportSubject.Budget,
            (all, question, token) => all.Material.BudgetAsync(question, token)) with
        {
            Needs = Costs,
            Time = ReportTime.Range,
        },
        Material("R44", ReportFold.Sum, ReportUnit.Money, "cost_entries", null, ReportSubject.Asset,
            (all, question, token) => all.Material.LifetimeAsync(question, token)) with
        {
            Needs = [Permission.ViewStockCosts, Permission.ViewAssets],
            HasAsset = true,
        },

        new ReportDefinition(
            HealthAndRisk, ReportGroup.Maintenance, ReportFold.Mean, ReportUnit.Points, "assets", null, ReportSubject.Asset,
            Assets, Read: null)
        {
            HasAsset = true,
            HasKind = false,
        },
    ];

    private static readonly Dictionary<string, ReportDefinition> ById =
        All.ToDictionary(report => report.Id, StringComparer.Ordinal);

    public static ReportDefinition? Find(string? id) => id is null ? null : ById.GetValueOrDefault(id);

    private static ReportDefinition Operation(
        string id, ReportFold fold, ReportUnit unit, string source, string? timeField, ReadReport read) =>
        new(id, ReportGroup.Operations, fold, unit, source, timeField, ReportSubject.WorkOrder, Work, read)
        {
            HasTeam = true,
            HasAsset = true,
        };

    private static ReportDefinition Period(
        string id, ReportFold fold, ReportUnit unit, bool looksAhead, ReadReport read) =>
        new(id, ReportGroup.Maintenance, fold, unit, "maintenance_occurrences", "due_on", ReportSubject.MaintenancePlan,
            Planning, read)
        {
            HasTeam = true,
            HasAsset = true,
            LooksAhead = looksAhead,
        };

    private static ReportDefinition Reliability(string id, ReportFold fold, ReportUnit unit, ReadReport read) =>
        new(id, ReportGroup.Maintenance, fold, unit, "downtimes", "started_at", ReportSubject.Asset, Assets, read)
        {
            Time = ReportTime.Range,
            HasAsset = true,
            HasKind = false,
        };

    private static ReportDefinition Check(
        string id, ReportFold fold, ReportUnit unit, string source, string? timeField, ReportSubject subject,
        ReadReport read) =>
        new(id, ReportGroup.Inspection, fold, unit, source, timeField, subject, Work, read) { HasAsset = true };

    private static ReportDefinition Material(
        string id, ReportFold fold, ReportUnit unit, string source, string? timeField, ReportSubject subject,
        ReadReport read) =>
        new(id, ReportGroup.MaterialAndCost, fold, unit, source, timeField, subject, Stock, read);
}
