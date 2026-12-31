using System.Text;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the operation views.</summary>
public sealed class OperationViewTests(DatabaseFixture database) : OperationTestBase(database)
{
    private static readonly TimeSpan DayLength = TimeSpan.FromDays(1);

    [Fact]
    public async Task TheElevenViewsStandOnReportsOfTheCatalogue()
    {
        var reports = (await Admin.ReadAsync("report-catalogue")).EnumerateArray()
            .Select(report => TextOf(report, "id")).ToHashSet();
        var views = (await Admin.ReadAsync("reports/operations")).EnumerateArray().ToList();

        Assert.Equal(OperationViews.Ids, views.Select(view => TextOf(view, "id")));
        Assert.All(views, view => Assert.Subset(
            reports, view.GetProperty("reports").EnumerateArray().Select(id => id.GetString()).ToHashSet()));
        Assert.DoesNotContain(reports, id => OperationViews.Ids.Contains(id));
    }

    [Fact]
    public async Task FourWorksInTwoHoursAreTwoWorksAnHour()
    {
        for (var count = 0; count < 4; count++)
        {
            await SpendAsync(await AddClosedAsync(), Member, 30);
        }

        var view = await Admin.OperationAsync("OP01");

        Assert.All([Assert.Single(view.Rows), view.Totals], row => Assert.Equal(
            (4m, 120m, 2m, 0m),
            (row.Value("Completed"), row.Value("NetMinutes"), row.Value("WorksPerHour"), row.Value("WithoutTime"))));
        Assert.Equal("WorkType", view.View.GetProperty("pivot").GetProperty("split").GetString());
    }

    [Fact]
    public async Task WithoutTimeThereIsNoRateAndTheReasonStandsInItsPlace()
    {
        await AddClosedAsync();

        var row = Assert.Single((await Admin.OperationAsync("OP01")).Rows);

        Assert.Equal((1m, null, null, 1m),
            (row.Value("Completed"), row.Value("NetMinutes"), row.Value("WorksPerHour"), row.Value("WithoutTime")));
        Assert.Equal(("NoTime", "NoTime"), (row.Gap("NetMinutes"), row.Gap("WorksPerHour")));
    }

    [Fact]
    public async Task TheWayIsNoNetTime()
    {
        var work = await AddClosedAsync();
        await SpendAsync(work, Member, 30);
        await Organization.ExecuteAsync("UPDATE org.time_entries SET activity = 'Travel' WHERE work_order_id = $1", work);

        Assert.Equal("NoTime", (await Admin.OperationAsync("OP01")).Totals.Gap("NetMinutes"));
    }

    [Fact]
    public async Task TwoPeopleForTwentyMinutesAreFortyMinutesOfLabourAndTwentyOfElapsedTime()
    {
        var (work, other) = (await AddClosedAsync(), await SignInAsync("other", Role.Technician));
        await EstimateAsync(work, 30);
        await SpendAsync(work, Member, 20);
        await SpendAsync(work, other.Member, 20);

        var row = Assert.Single((await Admin.OperationAsync("OP03")).Rows);

        Assert.Equal((40m, 20m, 0m, 30m, 10m, 1m), (row.Value("NetMinutes"), row.Value("ElapsedMinutes"),
            row.Value("WaitingMinutes"), row.Value("EstimateMinutes"), row.Value("DeviationMinutes"), row.Value("Samples")));
        Assert.Equal("NoTarget", row.Gap("TargetMinutes"));

        await SpendAsync(work, Member, 20, ago: 550);
        var later = Assert.Single((await Admin.OperationAsync("OP03")).Rows);

        Assert.Equal((60m, 70m, 30m),
            (later.Value("NetMinutes"), later.Value("ElapsedMinutes"), later.Value("WaitingMinutes")));
    }

    [Fact]
    public async Task ThePersonalSplitIsInTheOrderOfTheNamesAndComparesNobodyWithThePlan()
    {
        var (work, other) = (await AddClosedAsync(), await SignInAsync("aaron", Role.Technician));
        await EstimateAsync(work, 30);
        await SpendAsync(work, Member, 10);
        await SpendAsync(work, other.Member, 50);

        var view = await Admin.OperationAsync("OP03", "&byPerson=true");

        Assert.Equal([(EmailOf("aaron"), 50m), (EmailOf("tech"), 10m)],
            view.Rows.Select(row => (row.Text("Person")!, row.Value("NetMinutes")!.Value)));
        Assert.All(view.Rows, row => Assert.Equal("NotComparable", row.Gap("DeviationMinutes")));
        Assert.DoesNotContain("Person", (await Admin.OperationAsync("OP03")).Totals.Cells.Keys);
    }

    [Fact]
    public async Task OnlyLikeWorkIsComparedAndTheMiddleValueCounts()
    {
        foreach (var minutes in new[] { 10, 20, 90 })
        {
            await SpendAsync(await AddClosedAsync(), Member, minutes);
        }

        await SpendAsync(await AddClosedAsync(more: new { assetId = Machine }), Member, 45);

        var view = await Admin.OperationAsync("OP03");

        Assert.Equal([(null, 20m, 3m), ("Air", 45m, 1m)], view.Rows
            .Select(row => (row.Text("AssetGroup"), row.Value("NetMinutes")!.Value, row.Value("Samples")!.Value))
            .OrderBy(row => row.Item1, StringComparer.Ordinal));
        Assert.Equal((4m, "NotComparable"), (view.Totals.Value("Completed"), view.Totals.Gap("NetMinutes")));
    }

    [Fact]
    public async Task TheTrendShowsWhatCameWhatWentAndWhatStayedOpen()
    {
        var site = await Admin.AddFacilityAsync("TREND");
        var day = Today.AddDays(-5);
        await AddClosedAsync(At(day), new { facilityId = site });
        await PlaceAsync(await AddWorkAsync(new { facilityId = site }), At(day.AddDays(-1)));

        var view = await Admin.OperationAsync(
            "OP04", $"&facilityId={site}&from={Text(day.AddDays(-2))}&to={Text(day)}");

        Assert.Equal([(1m, 0m, 1m), (1m, 0m, 2m), (0m, 1m, 1m)], view.Rows.Select(
            row => (row.Value("Opened")!.Value, row.Value("Completed")!.Value, row.Value("OpenAtEnd")!.Value)));
        Assert.Equal((2m, 1m, 1m),
            (view.Totals.Value("Opened"), view.Totals.Value("Completed"), view.Totals.Value("OpenAtEnd")));
    }

    [Fact]
    public async Task ADayWithAChangeOfTheClockHasAllItsHours()
    {
        var site = (await SucceedAsync(
            Admin.PostAsync("locations", new { kind = "Facility", code = "BER", name = "Berlin", timeZone = "Europe/Berlin" }),
            System.Net.HttpStatusCode.Created)).Id;
        foreach (var time in new[] { "2026-10-24T22:30Z", "2026-10-25T22:30Z", "2026-10-25T23:30Z" })
        {
            await PlaceAsync(
                await AddWorkAsync(new { facilityId = site }),
                DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture));
        }

        var view = await Admin.OperationAsync("OP04", $"&facilityId={site}&from=2026-10-25&to=2026-10-26");
        var evening = await Admin.OperationAsync(
            "OP04", $"&facilityId={site}&from=2026-10-25&fromTime=23:00&to=2026-10-26&toTime=00:30");

        Assert.Equal([2m, 1m], view.Rows.Select(row => row.Value("Opened")!.Value));
        Assert.Equal(1m, evening.Totals.Value("Opened"));
    }

    [Fact]
    public async Task TheTimeOfDayBelongsToTheSite()
    {
        var site = await Admin.AddFacilityAsync("HOURS");
        var day = Today.AddDays(-3);
        await AddClosedAsync(At(day, 10 * 60), new { facilityId = site });
        await AddClosedAsync(At(day, 14 * 60), new { facilityId = site });

        async Task<decimal?> CountAsync(string times) => (await Admin.OperationAsync(
            "OP01", $"&facilityId={site}&from={Text(day)}&to={Text(day)}{times}")).Totals.Value("Completed");

        Assert.Equal((2m, 1m, 1m, 0m), (await CountAsync(string.Empty), await CountAsync("&fromTime=12:00"),
            await CountAsync("&toTime=14:00"), await CountAsync("&fromTime=11:00&toTime=13:00")));
    }

    [Fact]
    public async Task WaitingAndMovedMaintenanceShowBothDatesAndTheReason()
    {
        var first = Today.AddDays(1);
        var plan = await PlanAsync(Daily());
        await SucceedAsync(MoveAsync(plan, first, first.AddDays(1), Noon));

        var waiting = (await Admin.OperationAsync("OP05")).Rows.Single(row => row.At("FirstDueAt") == At(first));
        var moved = Assert.Single((await Admin.OperationAsync("OP06")).Rows);

        Assert.Equal((At(first.AddDays(1), Noon), EmailOf("tech")), (waiting.At("DueAt"), waiting.Text("Person")));
        Assert.Equal((At(first), At(first.AddDays(1), Noon)), (moved.At("PreviousDueAt"), moved.At("DueAt")));
        Assert.Equal(((decimal)DayLength.TotalMinutes + Noon - Morning, "The hall is closed.", 0m),
            (moved.Value("MovedMinutes"), moved.Text("Reason"), moved.Value("Works")));
    }

    [Fact]
    public async Task PostponedWorkShowsBothDatesAndThatNoReasonWasKept()
    {
        var work = await AddWorkAsync();
        var (due, until) = (Now.AddHours(2), Now.AddDays(1));
        await Organization.ExecuteAsync("UPDATE org.work_orders SET due_at = $2 WHERE id = $1", work, due);
        await ActAsync(Admin, work, "postpone", version => new { version, until });

        var row = Assert.Single((await Admin.OperationAsync("OP06")).Rows);

        Assert.Equal(due, row.At("PreviousDueAt"), TimeSpan.FromMilliseconds(1));
        Assert.Equal(until, row.At("DueAt"), TimeSpan.FromMilliseconds(1));
        Assert.Equal((22 * 60m, "NotKept", 1m), (row.Value("MovedMinutes"), row.Gap("Reason"), row.Value("Works")));
    }

    [Fact]
    public async Task ManyPostponementsBeforeThePeriodDoNotMakeTheViewTooLarge()
    {
        const int MostRows = 10_000;
        var work = await AddWorkAsync();
        await ActAsync(Admin, work, "postpone", version => new { version, until = Now.AddDays(1) });
        await Organization.ExecuteAsync(
            "INSERT INTO platform.audit_events SELECT copy.* FROM platform.audit_events source "
            + "CROSS JOIN generate_series(1, $2) number "
            + "CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object("
            + "'id', md5(source.id::text || number)::uuid, 'occurred_at', source.occurred_at - interval '60 days')) copy "
            + "WHERE source.subject_id = $1 AND source.action = 'work_order.postponed'",
            work, MostRows);

        Assert.Single((await Admin.OperationAsync("OP06")).Rows);
        Assert.Equal(
            (System.Net.HttpStatusCode.UnprocessableEntity, "report.export_too_large"),
            (await Admin.TryOperationAsync("OP06", $"&from={Text(Today.AddDays(-90))}&to={Text(Today)}")).Refusal);
    }

    [Fact]
    public async Task AServiceJobShowsItsVendor()
    {
        await AddWorkAsync();
        await HireAsync("Lift");

        var row = Assert.Single((await Admin.OperationAsync("OP02")).Rows);

        Assert.Equal(("Pump of Lift", "Lift"), (row.Text("Title"), row.Text("Vendor")));
    }

    [Fact]
    public async Task ATaskShowsWhoOpenedItItsTimeAndItsCost()
    {
        var work = await AddClosedAsync();
        await SpendAsync(work, Member, 25);
        await AddCostAsync(100, new { workOrderId = work });

        var row = Assert.Single((await Admin.OperationAsync("OP11")).Rows);

        Assert.Equal(25m, row.Value("NetMinutes"));
        Assert.NotNull(row.Text("OpenedBy"));
        var amount = Assert.Single(row.Cells["Cost"].GetProperty("amounts").EnumerateArray());
        Assert.Equal((100m, Lira), (NumberOf(amount, "amount"), TextOf(amount, "currency")));
    }

    [Fact]
    public async Task TheUnassignedQueueHasARowOfItsOwn()
    {
        var team = await CreateTeamAsync(Member);
        await AddWorkAsync();
        await AddWorkAsync(new { assignment = new { teamId = team } });
        await AddWorkAsync(new { assignment = new { assigneeId = Member } });

        var rows = (await Admin.OperationAsync("OP10")).Rows;

        Assert.Equal([(false, 2m, 1m), (true, 1m, 1m)], rows
            .Select(row => (row.Text("Team") is not null, row.Value("Open")!.Value, row.Value("Unassigned")!.Value)).Order());
    }

    [Fact]
    public async Task WithoutDataEveryViewAnswersWithoutInventingANumber()
    {
        foreach (var id in OperationViews.Ids)
        {
            var view = await Admin.OperationAsync(id);
            Assert.All(view.Counts, count => Assert.Equal(0m, view.Totals.Value(count)));
        }

        Assert.Equal("NoTime", (await Admin.OperationAsync("OP01")).Totals.Gap("WorksPerHour"));
    }

    [Fact]
    public async Task AFileHasTheSameRowsAndSaysWhyAValueIsMissing()
    {
        await AddClosedAsync();
        await SpendAsync(await AddClosedAsync(more: new { assetId = Machine }), Member, 45);

        var file = Encoding.UTF8.GetString(
            await Admin.ReadBytesAsync("reports/operations/OP03/export?format=Csv&language=en"));
        var empty = Encoding.UTF8.GetString(
            await Admin.ReadBytesAsync("reports/operations/OP04/export?format=Csv&language=de"));

        Assert.Contains("Net labour (minutes)", file, StringComparison.Ordinal);
        Assert.Contains("No time entered", file, StringComparison.Ordinal);
        Assert.DoesNotContain("Person", file, StringComparison.Ordinal);
        Assert.Contains("Am Ende offen", empty, StringComparison.Ordinal);
        Assert.NotEmpty(await Admin.ReadBytesAsync("reports/operations/OP11/export?format=Xlsx&language=tr"));
    }
}
