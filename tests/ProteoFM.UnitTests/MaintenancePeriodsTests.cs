using System.Globalization;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class MaintenancePeriodsTests
{
    private static readonly MaintenancePlanRevision Weekly = Revision(new DateOnly(2027, 3, 1), 7);

    [Fact]
    public void EachPeriodIsTakenOnce()
    {
        var plan = Plan();
        var periods = new MaintenancePeriods(plan, []);

        var (due, added) = periods.TakeUntil(At("2027-03-15T08:00Z"), Weekly, Weekly.ToSchedule());

        Assert.Equal(["2027-03-01", "2027-03-08", "2027-03-15"], due.Select(row => Text(row.PeriodOn)));
        Assert.Equal(due, added);
        Assert.Equal(new DateOnly(2027, 3, 15), plan.LastOn);
        Assert.All(due, row => row.State = MaintenanceOccurrenceState.Made);
        Assert.Empty(new MaintenancePeriods(plan, []).TakeUntil(At("2027-03-15T08:00Z"), Weekly, Weekly.ToSchedule()).Due);
        Assert.Equal(At("2027-03-22T08:00Z"), periods.NextTarget(Weekly.ToSchedule()));
    }

    [Fact]
    public void AMovedPeriodIsTakenAtItsNewTargetAndTheLaterOnesStay()
    {
        var plan = Plan();
        var moved = Record("2027-03-08");
        moved.DueAt = At("2027-03-17T10:00Z");
        var periods = new MaintenancePeriods(plan, [moved]);

        var first = periods.TakeUntil(At("2027-03-15T08:00Z"), Weekly, Weekly.ToSchedule()).Due;
        Assert.All(first, row => row.State = MaintenanceOccurrenceState.Made);

        Assert.Equal(["2027-03-01", "2027-03-15"], first.Select(row => Text(row.PeriodOn)));
        Assert.Equal(moved.DueAt, periods.NextTarget(Weekly.ToSchedule()));
        Assert.Equal(moved, Assert.Single(periods.TakeUntil(moved.DueAt, Weekly, Weekly.ToSchedule()).Due));
        Assert.Equal(At("2027-03-08T08:00Z"), moved.FirstDueAt);
        Assert.Equal(new DateOnly(2027, 3, 22), periods.Coming(Weekly.ToSchedule()).First().On);
    }

    [Fact]
    public void APublicationDoesNotPromiseWhatIsPast()
    {
        var plan = Plan();
        var periods = new MaintenancePeriods(plan, []);

        periods.PassOver(At("2027-03-08T08:00Z"), Weekly.ToSchedule());

        Assert.Equal(At("2027-03-15T08:00Z"), periods.NextTarget(Weekly.ToSchedule()));
    }

    [Fact]
    public void ANewRevisionWithdrawsAMovedPeriodThatItDoesNotHaveAndTheNextOneBringsItBack()
    {
        var moved = Record("2027-03-08");
        moved.DueAt = At("2027-03-10T10:00Z");
        var periods = new MaintenancePeriods(Plan(), [moved]);

        var other = Revision(new DateOnly(2027, 3, 2), 7);
        periods.Follow(other, other.ToSchedule());
        Assert.Equal(MaintenanceOccurrenceState.Withdrawn, moved.State);
        Assert.Empty(periods.Moved);

        periods.Follow(Weekly, Weekly.ToSchedule());
        Assert.Equal((MaintenanceOccurrenceState.Planned, At("2027-03-08T08:00Z")), (moved.State, moved.DueAt));
    }

    [Fact]
    public void ANewRevisionKeepsTheNewTargetOfAPeriodThatItHasToo()
    {
        var moved = Record("2027-03-08");
        moved.DueAt = At("2027-03-10T10:00Z");

        var next = Revision(Weekly.StartsOn, 7);

        new MaintenancePeriods(Plan(), [moved]).Follow(next, next.ToSchedule());

        Assert.Equal((MaintenanceOccurrenceState.Planned, At("2027-03-10T10:00Z")), (moved.State, moved.DueAt));
        Assert.Equal(next.Id, moved.RevisionId);
    }

    [Fact]
    public void ComingPeriodsCanStartAtALaterDayButNeverBeforeTheLastOneDealtWith()
    {
        var plan = Plan();
        var periods = new MaintenancePeriods(plan, []);
        Assert.Equal(new DateOnly(2027, 3, 15), periods.Coming(Weekly.ToSchedule(), new(2027, 3, 9)).First().On);

        plan.LastOn = new DateOnly(2027, 3, 22);
        Assert.Equal(new DateOnly(2027, 3, 29), periods.Coming(Weekly.ToSchedule(), new(2027, 3, 9)).First().On);
    }

    [Theory]
    [InlineData("08:00", "09:00", "09:00", "10:00", 0)]
    [InlineData("08:00", "09:00", "08:59", "10:00", 1)]
    [InlineData("08:00", "12:00", "09:00", "10:00", 1)]
    [InlineData("09:00", "10:00", "08:00", "12:00", 1)]
    public void TwoWindowsMeetWhenTheyShareTime(string start, string end, string otherStart, string otherEnd, int pairs) =>
        Assert.Equal(pairs, MaintenanceConflicts.Overlaps([Window(start, end)], [Window(otherStart, otherEnd)]).Count());

    [Fact]
    public void OneWindowMeetsEachOfSeveral() =>
        Assert.Equal(
            [("08:00", "07:30"), ("08:00", "09:00"), ("09:30", "09:00")],
            MaintenanceConflicts.Overlaps(
                [Window("08:00", "09:30"), Window("09:30", "11:00")], [Window("07:30", "08:30"), Window("09:00", "10:00")])
                .Select(pair => (Clock(pair.One), Clock(pair.Other))));

    private static MaintenanceWindow Window(string start, string end) =>
        new(new DateOnly(2027, 3, 1), At($"2027-03-01T{start}Z"), At($"2027-03-01T{end}Z"));

    private static string Clock(MaintenanceWindow window) => window.Start.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static MaintenancePlan Plan() => new()
    {
        Id = Weekly.PlanId,
        TenantId = Weekly.TenantId,
        AssetId = Guid.NewGuid(),
        CreatedBy = Weekly.CreatedBy,
        CreatedAt = Weekly.CreatedAt,
    };

    private static MaintenanceOccurrence Record(string day)
    {
        var date = DateOnly.Parse(day, CultureInfo.InvariantCulture);
        return MaintenancePeriods.Record(Weekly.ToSchedule().After(date.AddDays(-1)).First(), Weekly);
    }

    private static MaintenancePlanRevision Revision(DateOnly start, int days) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        PlanId = Guid.NewGuid(),
        Number = 1,
        Title = "Pump",
        Description = "Grease the bearing.",
        WorkTypeId = Guid.NewGuid(),
        CategoryId = Guid.NewGuid(),
        Priority = WorkPriority.Medium,
        EstimateMinutes = 60,
        Unit = RecurrenceUnit.Day,
        Every = days,
        StartsOn = start,
        LocalMinute = 480,
        TimeZone = "UTC",
        Months = [],
        SkippedDays = [],
        WarningDays = 0,
        CreatedBy = Guid.NewGuid(),
        CreatedAt = At("2027-02-01T08:00Z"),
    };

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
