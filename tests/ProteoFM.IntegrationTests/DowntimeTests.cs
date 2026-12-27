using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class DowntimeTests(DatabaseFixture database) : DowntimeTestBase(database)
{
    [Fact]
    public async Task ATechnicianRecordsADowntimeAndEndsIt()
    {
        var mode = await AddFailureModeAsync("Bearing");
        var work = await AddWorkOnAsync(Pump, Member);
        var start = Now.AddHours(-2);

        var recorded = await RecordAsync(new Dictionary<string, object?>(Stop(start))
        {
            ["failureModeId"] = mode,
            ["effect"] = "No water in the hall.",
            ["workOrderId"] = work,
        });
        var ended = await EndAsync(recorded, new
        {
            version = recorded.Version,
            endedAt = Now.AddHours(-1),
            rootCause = "No grease.",
        });

        Assert.Equal(JsonValueKind.Null, ValuesOf(recorded.Body).GetProperty("endedAt").ValueKind);
        Assert.Equal(HttpStatusCode.OK, ended.Status);
        var values = ValuesOf(ended.Body);
        Assert.False(values.GetProperty("isPlanned").GetBoolean());
        Assert.Equal(start, values.GetProperty("startedAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        Assert.Equal(Now.AddHours(-1), values.GetProperty("endedAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        Assert.Contains(mode.ToString(), values.GetRawText(), StringComparison.Ordinal);
        Assert.Contains(work.ToString(), values.GetRawText(), StringComparison.Ordinal);
        Assert.Equal("The bearing is hot.", TextOf(values, "reason"));
        Assert.Equal("No water in the hall.", TextOf(values, "effect"));
        Assert.Equal("No grease.", TextOf(values, "rootCause"));
        Assert.Equal(recorded.Id, Assert.Single(ItemsOf(await Technician.ReadAsync(DowntimesOf(Pump)))).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task AnEndedDowntimeDoesNotEndAgain()
    {
        var recorded = await RecordAsync(Stop(Now.AddHours(-2)));
        var ended = await EndAsync(recorded, new { version = recorded.Version, endedAt = Now });

        var again = await EndAsync(recorded, new { version = ended.Version, endedAt = Now });

        Assert.Equal((HttpStatusCode.Conflict, "downtime.already_ended"), again.Refusal);
    }

    [Fact]
    public async Task ARepeatedRequestCountsOnce()
    {
        var stop = Stop(Now.AddHours(-3), Now.AddHours(-2));

        var first = await Technician.PostAsync(DowntimesOf(Pump), stop, "stop-1");
        var second = await Technician.PostAsync(DowntimesOf(Pump), stop, "stop-1");

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), second.Refusal);
        Assert.Single(ItemsOf(await Technician.ReadAsync(DowntimesOf(Pump))));
    }

    [Fact]
    public async Task AnAssetHasOneOpenDowntimeAlsoForRequestsAtTheSameMoment()
    {
        var answers = await Task.WhenAll(Enumerable.Range(1, 6).Select(
            hours => Technician.PostAsync(DowntimesOf(Pump), Stop(Now.AddHours(-hours)))));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Created);
        Assert.All(
            answers.Where(answer => answer.Status != HttpStatusCode.Created),
            answer => Assert.Equal(AlreadyOpen, answer.Refusal));
        Assert.Single(ItemsOf(await Technician.ReadAsync(DowntimesOf(Pump))));

        // Another asset, and a downtime that is over, are not in the way.
        await RecordAsync(Stop(Now.AddHours(-1)), await AddAssetAsync("P-2"));
        await RecordAsync(Stop(Now.AddDays(-2), Now.AddDays(-1)));
    }

    [Fact]
    public async Task ACorrectionDoesNotOpenASecondDowntime()
    {
        var over = await RecordAsync(Stop(Now.AddDays(-2), Now.AddDays(-1)));
        await RecordAsync(Stop(Now.AddHours(-1)));

        Assert.Equal(AlreadyOpen, (await CorrectAsync(Planner, over, Stop(Now.AddDays(-2)))).Refusal);
    }

    [Fact]
    public async Task APlannerCorrectsWithAReasonAndTheHistoryKeepsBoth()
    {
        var recorded = await RecordAsync(Stop(Now.AddHours(-5), Now.AddHours(-4)));
        var right = Stop(Now.AddHours(-6), Now.AddHours(-4), isPlanned: true);

        var unexplained = await CorrectAsync(Planner, recorded, right, reason: " ");
        var corrected = await CorrectAsync(Planner, recorded, right);
        var stale = await CorrectAsync(Planner, recorded, right);
        var details = await Technician.ReadAsync($"{DowntimesOf(Pump)}/{recorded.Id}");

        Assert.Equal(["correctionReason"], unexplained.Fields);
        Assert.Equal(HttpStatusCode.OK, corrected.Status);
        Assert.True(corrected.Body.GetProperty("isCorrected").GetBoolean());
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.True(ValuesOf(details.GetProperty("downtime")).GetProperty("isPlanned").GetBoolean());
        var before = Assert.Single(details.GetProperty("corrections").EnumerateArray());
        Assert.Equal("The clock was wrong.", TextOf(before, "reason"));
        Assert.False(before.GetProperty("before").GetProperty("isPlanned").GetBoolean());
        Assert.Equal(
            Now.AddHours(-5), before.GetProperty("before").GetProperty("startedAt").GetDateTimeOffset(),
            TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task ACorrectionThatEndsADowntimeNamesWhoEndedIt()
    {
        var recorded = await RecordAsync(Stop(Now.AddHours(-5)));

        var ended = await CorrectAsync(Planner, recorded, Stop(Now.AddHours(-5), Now.AddHours(-4)));
        Assert.Equal(HttpStatusCode.OK, ended.Status);
        Assert.Equal("corrector", await EndedByAsync(recorded.Id));

        var opened = await CorrectAsync(Planner, ended, Stop(Now.AddHours(-5)));
        Assert.Equal(HttpStatusCode.OK, opened.Status);
        Assert.Equal("nobody", await EndedByAsync(recorded.Id));
        Assert.Equal(JsonValueKind.Null, opened.Body.GetProperty("endedByName").ValueKind);

        // Whoever ended it stays when only the time was wrong.
        var again = await EndAsync(opened, new { version = opened.Version, endedAt = Now.AddHours(-3) });
        Assert.Equal(HttpStatusCode.OK, again.Status);
        await CorrectAsync(Planner, again, Stop(Now.AddHours(-5), Now.AddHours(-2)));
        Assert.Equal("recorder", await EndedByAsync(recorded.Id));

        async Task<string> EndedByAsync(Guid id) => (string)(await Organization.ExecuteAsync(
            "SELECT CASE WHEN ended_by IS NULL THEN 'nobody' WHEN ended_by = recorded_by THEN 'recorder' "
            + "WHEN ended_by = (SELECT corrected_by FROM org.downtime_corrections WHERE downtime_id = $1 LIMIT 1) "
            + "THEN 'corrector' ELSE 'somebody else' END FROM org.downtimes WHERE id = $1", id))!;
    }

    [Fact]
    public async Task ADowntimeDoesNotNameSensitiveWorkToOthers()
    {
        var category = await AddCategoryAsync("Private");
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(category, await CreateTeamAsync(Member))).Status);
        var work = await AddWorkOnAsync(Pump, Member);
        var recorded = await RecordAsync(new Dictionary<string, object?>(Stop(Now.AddHours(-2), Now.AddHours(-1)))
        {
            ["workOrderId"] = work,
        });
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, category);

        // A correction by somebody who does not see the link keeps it.
        var corrected = await CorrectAsync(Planner, recorded, Stop(Now.AddHours(-3), Now.AddHours(-1)));
        var hidden = await Planner.ReadAsync($"{DowntimesOf(Pump)}/{recorded.Id}");
        var seen = Assert.Single(ItemsOf(await Technician.ReadAsync(DowntimesOf(Pump))));

        Assert.Equal(HttpStatusCode.OK, corrected.Status);
        Assert.Equal(JsonValueKind.Null, ValuesOf(corrected.Body).GetProperty("work").ValueKind);
        Assert.DoesNotContain(work.ToString(), hidden.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(work, ValuesOf(seen).GetProperty("work").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ADowntimeDoesNotNameWorkOutsideTheLimit()
    {
        var limited = await SignInAsync("limited", Role.Planner);
        var work = await AddWorkOnAsync(Pump, Member);
        var recorded = await RecordAsync(new Dictionary<string, object?>(Stop(Now.AddHours(-2), Now.AddHours(-1)))
        {
            ["workOrderId"] = work,
        });
        var address = $"{DowntimesOf(Pump)}/{recorded.Id}";
        Assert.Contains(work.ToString(), (await limited.Client.ReadAsync(address)).GetRawText(), StringComparison.Ordinal);

        await LimitToAsync(limited.Member, "calibration");

        var hidden = await limited.Client.ReadAsync(address);
        Assert.Equal(
            JsonValueKind.Null, ValuesOf(hidden.GetProperty("downtime")).GetProperty("work").ValueKind);
        Assert.DoesNotContain(work.ToString(), hidden.GetRawText(), StringComparison.Ordinal);
        Assert.Contains(work.ToString(), (await Planner.ReadAsync(address)).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATechnicianDoesNotCorrectAndARequesterDoesNotEvenRecord()
    {
        var recorded = await RecordAsync(Stop(Now.AddHours(-5), Now.AddHours(-4)));
        var requester = (await SignInAsync("asks", Role.Requester)).Client;

        Assert.Equal(NotAllowed, (await CorrectAsync(Technician, recorded, Stop(Now.AddHours(-6)))).Refusal);
        Assert.Equal(NotAllowed, (await requester.PostAsync(DowntimesOf(Pump), Stop(Now.AddHours(-1)))).Refusal);
        Assert.Equal(NotAllowed, (await requester.GetAsync(DowntimesOf(Pump))).Refusal);
        Assert.Equal(NotAllowed, (await requester.GetAsync($"assets/{Pump}/reliability")).Refusal);
    }

    [Fact]
    public async Task TheMomentsHaveToHavePassedInTheirOrder()
    {
        var future = (HttpStatusCode.BadRequest, "downtime.in_future");
        var order = (HttpStatusCode.BadRequest, "downtime.end_before_start");
        var recorded = await RecordAsync(Stop(Now.AddHours(-2)));

        foreach (var (stop, refusal) in new[]
        {
            (Stop(Now.AddHours(1)), future),
            (Stop(Now.AddHours(-1), Now.AddHours(1)), future),
            (Stop(Now.AddHours(-1), Now.AddHours(-2)), order),
            (Stop(Now.AddHours(-1), Now.AddHours(-1)), order),
        })
        {
            Assert.Equal(refusal, (await Technician.PostAsync(DowntimesOf(Pump), stop)).Refusal);
        }

        Assert.Equal(
            order, (await EndAsync(recorded, new { version = recorded.Version, endedAt = Now.AddHours(-3) })).Refusal);
    }

    [Fact]
    public async Task ALinkNamesWorkOnTheSameAssetAndAFailureNamesAModeInUse()
    {
        var other = await AddWorkOnAsync(await AddAssetAsync("P-2"));
        var retired = await AddFailureModeAsync("Old");
        await Admin.PostAsync($"failure-modes/{retired}/deactivate", new { version = 1 });
        var used = await AddFailureModeAsync("Bearing");
        var stop = Stop(Now.AddHours(-2), Now.AddHours(-1));

        Assert.Equal(["workOrderId"], await FieldsAsync("workOrderId", other));
        Assert.Equal(["workOrderId"], await FieldsAsync("workOrderId", Guid.NewGuid()));
        Assert.Equal(["failureModeId"], await FieldsAsync("failureModeId", retired));
        Assert.Equal(["failureModeId"], await FieldsAsync("failureModeId", Guid.NewGuid()));
        stop["isPlanned"] = true;
        Assert.Equal(["failureModeId"], await FieldsAsync("failureModeId", used));

        async Task<IEnumerable<string>> FieldsAsync(string field, Guid value) => (await Technician.PostAsync(
            DowntimesOf(Pump), new Dictionary<string, object?>(stop) { [field] = value })).Fields;
    }

    [Fact]
    public async Task ADowntimeBelongsToItsAsset()
    {
        var recorded = await RecordAsync(Stop(Now.AddHours(-2)));
        var other = await AddAssetAsync("P-2");

        Assert.Equal(NoSuchRecord, (await Planner.GetAsync($"{DowntimesOf(other)}/{recorded.Id}")).Refusal);
        Assert.Equal(NoSuchRecord, (await Technician.PostAsync(
            $"{DowntimesOf(other)}/{recorded.Id}/end", new { version = recorded.Version, endedAt = Now })).Refusal);
    }

    [Fact]
    public async Task AnAssetOutOfUseStartsNoDowntimeButEndsTheOneItHas()
    {
        var recorded = await RecordAsync(Stop(Now.AddHours(-2)));
        var asset = await Planner.ReadAsync($"assets/{Pump}");
        var closed = await Planner.PostAsync(
            $"assets/{Pump}/deactivate", new { version = asset.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, closed.Status);

        var refused = await Technician.PostAsync(DowntimesOf(Pump), Stop(Now.AddHours(-1)));
        var ended = await EndAsync(recorded, new { version = recorded.Version, endedAt = Now });

        Assert.Equal((HttpStatusCode.Conflict, "asset.inactive"), refused.Refusal);
        Assert.Equal(HttpStatusCode.OK, ended.Status);
    }

    [Fact]
    public async Task AnotherOrganizationNeitherSeesNorChangesADowntime()
    {
        var recorded = await RecordAsync(Stop(Now.AddHours(-2)));
        var other = await TestOrganization.CreateAsync(Database);
        var browser = await Api.SignInAsync(other);
        var body = new { version = recorded.Version, endedAt = Now };

        // Once inside the own organization, and once with the address of the other one.
        var inside = new OrganizationClient(browser, other);
        Answer[] answers =
        [
            await inside.GetAsync(DowntimesOf(Pump)),
            await inside.GetAsync($"{DowntimesOf(Pump)}/{recorded.Id}"),
            await inside.GetAsync($"assets/{Pump}/reliability"),
            await inside.PostAsync(DowntimesOf(Pump), Stop(Now.AddHours(-1))),
            await inside.PostAsync($"{DowntimesOf(Pump)}/{recorded.Id}/end", body),
            await CorrectAsync(inside, recorded, Stop(Now.AddHours(-1))),
        ];
        var outside = await new OrganizationClient(browser, Organization).GetAsync(DowntimesOf(Pump));

        Assert.All(answers, answer => Assert.Equal(NoSuchRecord, answer.Refusal));
        Assert.True(outside.Status is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"{outside.Status}");
    }

    private static JsonElement ValuesOf(JsonElement downtime) => downtime.GetProperty("values");

    private Task<Answer> EndAsync(Answer downtime, object body) =>
        Technician.PostAsync($"{DowntimesOf(Pump)}/{downtime.Id}/end", body);

    private Task<Answer> CorrectAsync(
        OrganizationClient person, Answer downtime, Dictionary<string, object?> stop,
        string reason = "The clock was wrong.") =>
        person.PutAsync($"{DowntimesOf(Pump)}/{downtime.Id}", new Dictionary<string, object?>(stop)
        {
            ["version"] = downtime.Version,
            ["correctionReason"] = reason,
        });
}
