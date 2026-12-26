using ProteoFM.Modules.Data;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>What is inspected again and again in one facility. Each of its periods makes a round (ADR-0044).</summary>
public sealed class InspectionProgram : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "inspection_program";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The team in whose history its rounds count.</summary>
    public Guid? TeamId { get; set; }

    public RecurrenceUnit Unit { get; set; }

    public int Every { get; set; }

    public DateOnly StartsOn { get; set; }

    public DateOnly? EndsOn { get; set; }

    /// <summary>The minute of the day in the time zone.</summary>
    public int LocalMinute { get; set; }

    public string TimeZone { get; set; } = string.Empty;

    /// <summary>The months of the season, 1 to 12. Empty means the whole year.</summary>
    public List<int> Months { get; set; } = [];

    public List<DateOnly> SkippedDays { get; set; } = [];

    /// <summary>How long a round can be begun, and when it is late.</summary>
    public int WindowMinutes { get; set; }

    public bool IsActive { get; set; }

    /// <summary>The last day that was dealt with. No earlier period is made any more.</summary>
    public DateOnly LastOn { get; set; }

    /// <summary>When the worker makes the next round. Empty for an inactive program and after its last period.</summary>
    public DateTimeOffset? NextAt { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    public MaintenanceSchedule ToSchedule() => new(
        Unit, Every, StartsOn, LocalMinute, TimeZoneInfo.FindSystemTimeZoneById(TimeZone), EndsOn, Months, SkippedDays);

    /// <summary>Leaves out every period that has begun already.</summary>
    internal void PassOver(DateTimeOffset now)
    {
        var schedule = ToSchedule();
        var today = schedule.DayOf(now);
        var last = schedule.At(today, LocalMinute) <= now ? today : today.AddDays(-1);
        LastOn = last > LastOn ? last : LastOn;
    }

    /// <summary>Tells the worker when it has to look at the program again.</summary>
    internal void Await() => NextAt = IsActive
        ? ToSchedule().After(LastOn).Select(period => (DateTimeOffset?)period.At).FirstOrDefault() : null;
}

/// <summary>One stop of a program. The whole list is replaced when the program changes.</summary>
public sealed class InspectionProgramCheckpoint : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ProgramId { get; init; }

    /// <summary>1, 2, 3 and so on.</summary>
    public required int Position { get; init; }

    /// <summary>Same as the one of the program, so that the database can check the place.</summary>
    public required Guid FacilityId { get; init; }

    public Guid? LocationId { get; init; }

    public Guid? AssetId { get; init; }

    public required Guid ProcedureId { get; init; }

    /// <summary>The membership of the technician who is responsible.</summary>
    public required Guid AssigneeId { get; init; }

    public string? Hint { get; init; }
}
