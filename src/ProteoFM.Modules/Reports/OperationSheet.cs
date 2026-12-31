using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>One site of a question, with what the reader may see there. Each right is looked at on its own.</summary>
/// <param name="Start">The first moment of the period by the clock of the site.</param>
/// <param name="End">The first moment after it.</param>
/// <param name="PlansWork">Whether the reader plans the work here. The shifts and what a planner may do come with it.</param>
internal sealed record OperationSite(
    Guid Id, string Name, TimeZoneInfo Zone, DateTimeOffset Start, DateTimeOffset End, bool ShowsPersons, bool ShowsCosts,
    bool ShowsVendors, bool ShowsLocations, bool PlansWork)
{
    public bool Covers(DateTimeOffset at) => at >= Start && at < End;
}

internal sealed record OperationQuestion(
    ActiveSession Active, IReadOnlyCollection<AccessGrant> Grants, IReadOnlyDictionary<Guid, OperationSite> Sites,
    OperationFilter Filter, WorkPeriod Period, DateTimeOffset Now, StringComparer Names)
{
    public Guid UserId => Active.UserId;

    /// <summary>In a form that a query can carry.</summary>
    public Guid[] SiteIds { get; } = [.. Sites.Keys];

    /// <summary>
    /// The first moment that counts at any site. A query reads from here to the last one, and then each site takes its own part.
    /// </summary>
    public DateTimeOffset Start { get; } = Sites.Values.Select(site => site.Start).DefaultIfEmpty().Min();

    public DateTimeOffset End { get; } = Sites.Values.Select(site => site.End).DefaultIfEmpty().Max();

    /// <summary>The filter of the works. Counts, lists and files all begin with it.</summary>
    public WorkOrderFilter FilterOf(WorkMeasure? measure = null) => new(
        Status: Filter.Status, FacilityId: Filter.FacilityId, TeamId: Filter.TeamId, DepartmentId: Filter.DepartmentId,
        WorkTypeId: Filter.WorkTypeId, Priority: Filter.Priority, AssigneeId: Filter.AssigneeId, Measure: measure,
        Period: Period);
}

/// <summary>A cell together with the works that it counts, so that both cannot differ.</summary>
internal sealed record OperationFigure(OperationCell Cell, IReadOnlyCollection<Guid>? Works = null)
{
    public static OperationFigure Of(string? text) => new(new OperationCell(Text: text));

    public static OperationFigure Of(WorkTypeReference type) => new(new OperationCell(WorkType: type));

    public static OperationFigure Of(WorkOrderStatus status) => new(new OperationCell(Status: status));

    public static OperationFigure Of(MaintenanceStatus status) => new(new OperationCell(MaintenanceStatus: status));

    public static OperationFigure Of(WorkPriority priority) => new(new OperationCell(Priority: priority));

    public static OperationFigure Of(OperationTerm term) => new(new OperationCell(Term: term));

    public static OperationFigure Of(PartUnit unit) => new(new OperationCell(Unit: unit));

    public static OperationFigure Of(DateOnly day) => new(new OperationCell(Day: day));

    public static OperationFigure Of(DateTimeOffset? at) => new(new OperationCell(At: at?.ToUniversalTime()));

    public static OperationFigure Number(decimal value) => new(new OperationCell(Value: value));

    public static OperationFigure Number(int count) => new(new OperationCell(Value: count));

    /// <param name="gap">Stands for the value when there is none.</param>
    public static OperationFigure Number(decimal? value, OperationGap gap) =>
        value is null ? Missing(gap) : new(new OperationCell(Value: value));

    public static OperationFigure Missing(OperationGap gap) => new(new OperationCell(Gap: gap));

    public static OperationFigure Count(IEnumerable<Guid> works)
    {
        var ids = works.ToHashSet();
        return new(new OperationCell(Value: ids.Count), ids);
    }
}

/// <summary>A row before it is shown. A column that it does not name stays empty.</summary>
internal sealed record OperationLine(string Key, IReadOnlyDictionary<OperationColumnId, OperationFigure> Figures)
{
    private static readonly OperationCell Empty = new();

    public string? TimeZone { get; init; }

    public Guid? WorkOrderId { get; init; }

    public Guid? InspectionId { get; init; }

    public IReadOnlyList<OperationCell> CellsOf(IReadOnlyList<OperationColumn> columns) =>
        [.. columns.Select(column => Figures.GetValueOrDefault(column.Id)?.Cell ?? Empty)];
}

/// <summary>What was found for one question. The table, the pivot, the lists behind the counts and the file come from it.</summary>
internal sealed record OperationSheet(IReadOnlyList<OperationLine> Lines, OperationLine Totals)
{
    /// <summary>The days in which a fault counts as a repeated one, when the view tells them apart.</summary>
    public int? RepeatDays { get; init; }
}

internal sealed record OperationSources(
    OperationWorkViews Works, OperationTimeViews Times, OperationPlanViews Plans, OperationInterventionViews Interventions,
    OperationAssetViews Assets, OperationSupplyViews Supply, OperationInspectionViews Inspections,
    OperationPauseViews Pauses);

internal delegate Task<OperationSheet> BuildOperation(
    OperationSources sources, OperationQuestion question, CancellationToken cancellationToken);

/// <summary>Everything that tells one view from another.</summary>
/// <param name="Reports">The reports of the catalogue behind the view. A view is not a report of its own.</param>
/// <param name="Needs">The rights that the reader needs at a site, besides the one to see reports.</param>
internal sealed record OperationDefinition(
    string Id, IReadOnlyList<string> Reports, Permission[] Needs, OperationColumn[] Columns, BuildOperation Build)
{
    public OperationPivot? Pivot { get; init; }

    public IReadOnlyList<OperationFilterField> Filters { get; init; } = Enum.GetValues<OperationFilterField>();

    public bool HasPersonSplit { get; init; }

    /// <summary>Without days the view shows the days before today and after it.</summary>
    public bool LooksBothWays { get; init; }

    /// <summary>The columns of one question. The one of the person is there only when it was asked for.</summary>
    public IReadOnlyList<OperationColumn> ColumnsOf(OperationFilter filter) =>
        [.. Columns.Where(column => column.Id is not OperationColumnId.Person || !HasPersonSplit || filter.ByPerson)];

    public bool IsOpenAt(IReadOnlyCollection<AccessGrant> grants, Guid facilityId) =>
        AccessRules.IsAllowed(grants, Permission.ViewReports, facilityId)
        && Needs.All(right => AccessRules.IsAllowed(grants, right, facilityId));
}
