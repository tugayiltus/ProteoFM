using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ServiceCallTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    [Fact]
    public async Task ACallLeadsToOneWorkOrder()
    {
        var first = await TryCallAsync(Telephone with { Point = Gate }, key: "call-1");
        var again = await TryCallAsync(Telephone with { Point = Gate }, key: "call-1");

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal(IdOf(first.Body.GetProperty("work")), IdOf(again.Body.GetProperty("work")));
        Assert.Equal((1, 1), (await CountAsync("org.service_calls"), await CountAsync("org.work_orders")));
        var call = first.Body.GetProperty("call");
        Assert.Equal(
            ("Phone", Caller, Phone, "DOC-17", "Behind the gate"),
            (TextOf(call, "channel"), TextOf(call, "callerName"), TextOf(call, "callerPhone"),
                TextOf(call, "documentNumber"), TextOf(call, "placeNote")));
        Assert.Equal(Gate.Latitude, call.GetProperty("point").GetProperty("latitude").GetDouble());
        Assert.False(first.Body.GetProperty("work").GetProperty("isRequest").GetBoolean());
    }

    [Fact]
    public async Task ACallNeedsNoPointNoPhoneAndNoDocument()
    {
        var taken = await TryCallAsync(Telephone with { Phone = null, Document = null });

        Assert.Equal(HttpStatusCode.Created, taken.Status);
        var call = taken.Body.GetProperty("call");
        Assert.True(IsEmpty(call, "point") && IsEmpty(call, "callerPhone") && IsEmpty(call, "documentNumber"));
        Assert.False(call.GetProperty("hasPhone").GetBoolean());
    }

    [Fact]
    public async Task ACallThatIsNotCompleteStoresNothing()
    {
        var words = await TryCallAsync(Telephone with { CallerName = " ", Phone = "12", Point = new(91, 0) });
        var department = await TryCallAsync(Telephone with { Channel = "Department" });
        var unknown = await TryCallAsync(Telephone with { Channel = "Department", Department = Guid.NewGuid() });

        Assert.Equal(["callerName", "callerPhone", "point"], words.Fields.Order());
        Assert.Equal("service_call.wrong_point", CodeOf(words, "point"));
        Assert.Equal(["departmentId"], department.Fields);
        Assert.Equal(["departmentId"], unknown.Fields);
        Assert.Equal((0, 0), (await CountAsync("org.service_calls"), await CountAsync("org.work_orders")));
    }

    [Fact]
    public async Task OnlyThePlannerReadsTheTelephoneNumber()
    {
        var call = await TakeCallAsync(Telephone with { Assignee = Member });

        var planned = (await Planner.ReadAsync($"service-calls/{call}")).GetProperty("call");
        var worked = (await Technician.ReadAsync($"service-calls/{call}")).GetProperty("call");

        Assert.Equal(Phone, TextOf(planned, "callerPhone"));
        Assert.True(IsEmpty(worked, "callerPhone"));
        Assert.True(worked.GetProperty("hasPhone").GetBoolean());
        Assert.Equal(Caller, TextOf(worked, "callerName"));
        Assert.Equal(0, await CountAsync("platform.audit_events", $"details::text LIKE '%{Phone[1..]}%'"));
        Assert.Equal(0, await CountAsync("platform.outbox", $"payload::text LIKE '%{Phone[1..]}%'"));
    }

    [Fact]
    public async Task ThePlannerOfOneSiteSeesOnlyItsCalls()
    {
        var person = (await SignInAsync("dispatcher", Role.Planner)).Client;
        var here = await TakeCallAsync(Telephone);
        var site = await Admin.AddFacilityAsync("OTHER");
        var there = await TakeCallAsync(Telephone with { Site = site, Title = "Door is stuck" });

        Assert.Equal([here], await ListedAsync(person));
        Assert.Equal([there, here], await ListedAsync(Admin));
        Assert.Empty(await ListedAsync(person, $"?facilityId={site}"));
        Assert.Equal(NotFound, (await person.GetAsync($"service-calls/{there}")).Refusal);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await person.PostAsync($"service-calls/{there}/hold", new { version = 1, reason = "Parts" })).Status);
        Assert.NotEqual(HttpStatusCode.Created, (await TryCallAsync(Telephone with { Site = site }, person)).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await person.GetAsync($"field-day?facilityId={site}")).Status);
        Assert.Equal(1, await CountAsync("org.service_calls", $"work_order_id = '{there}'"));
    }

    [Fact]
    public async Task WhoDoesNotPlanTakesAndListsNoCalls()
    {
        var requester = await SignInAsync("requester", Role.Requester);

        Assert.Equal(HttpStatusCode.Forbidden, (await TryCallAsync(Telephone, Technician)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await TryCallAsync(Telephone, requester.Client)).Status);
        Assert.Equal(Forbidden, (await Technician.GetAsync("service-calls")).Refusal);
        Assert.Equal(Forbidden, (await requester.Client.GetAsync("service-calls")).Refusal);
    }

    [Fact]
    public async Task OrdinaryWorkIsNoCall()
    {
        var work = await AddWorkAsync();

        Assert.Equal(NotFound, (await Planner.GetAsync($"service-calls/{work}")).Refusal);
        Assert.Equal(NotFound, (await CallStepAsync(work, "reassign", version => new
        {
            version,
            assigneeId = Member,
            reason = "Closer",
        })).Refusal);
        Assert.Null(AssigneeOf(await ReadWorkAsync(work)));
    }
}
