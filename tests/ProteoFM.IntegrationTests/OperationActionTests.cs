using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The steps that a view offers are the ones that the work itself lets this reader do.</summary>
public sealed class OperationActionTests(DatabaseFixture database) : OperationTestBase(database)
{
    private static readonly string[] Planned = ["canAssign", "canPostpone", "canCancel"];

    [Fact]
    public async Task EachStateOffersWhatTheWorkItselfOffersToTheSameReader()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var person = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(person, "Reader", "ViewReports", "ViewWorkOrders");
        var open = await AddWorkAsync();
        var held = await HeldAsync();
        var postponed = await AddWorkAsync();
        await ActAsync(Admin, postponed, "postpone", version => new { version, until = Now.AddDays(1) });
        var closed = await AddClosedAsync();

        Guid[] all = [open, held, postponed, closed];
        await AssertSameStepsAsync(Admin, all);
        await AssertSameStepsAsync(planner, all);
        Assert.Equal(["canAssign", "canPostpone", "canCancel"], await OfferedAsync(planner, open));
        Assert.Equal(["canAssign", "canCancel"], await OfferedAsync(planner, held));
        Assert.Equal(["canCancel"], await OfferedAsync(planner, postponed));
        Assert.Empty(await OfferedAsync(planner, closed));

        await GiveWorkAsync(person.Member, all);
        await AssertSameStepsAsync(person.Client, all);
        Assert.Empty(await OfferedAsync(person.Client, open));

        static async Task AssertSameStepsAsync(OrganizationClient reader, Guid[] expected)
        {
            var works = ItemsOf((await SucceedAsync(reader.TryWorksAsync("OP09", "Works"))).Body);
            Assert.Equal(expected.Order(), works.Select(IdOf).Order());
            foreach (var work in works)
            {
                var (details, actions) = (
                    await reader.ReadAsync($"work-orders/{IdOf(work)}"), work.GetProperty("actions"));
                Assert.Equal(details.GetProperty("version").GetInt32(), actions.GetProperty("version").GetInt32());
                Assert.All(Planned, name => Assert.Equal(
                    details.GetProperty(name).GetBoolean(), actions.GetProperty(name).GetBoolean()));
            }
        }
    }

    [Fact]
    public async Task OnlyWhoeverDoesTheWorkGoesOnWithItAndNotBesideAnotherOne()
    {
        await GiveOwnRoleAsync(new Person(Technician, Member, EmailOf("tech")), "Reports", "ViewReports");
        var held = await HeldAsync();
        Assert.Equal(["canResume"], await OfferedAsync(Technician, held));
        Assert.DoesNotContain("canResume", await OfferedAsync(Admin, held));

        var other = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await ActAsync(Technician, other, "start");

        Assert.Empty(await OfferedAsync(Technician, held));
        var version = (await ActionsAsync(Admin, held)).GetProperty("version").GetInt32();
        Assert.Equal(
            HttpStatusCode.Conflict, (await Technician.PostAsync($"work-orders/{held}/resume", new { version })).Status);

        await ActAsync(Technician, other, "hold", number => new { version = number, reason = "Parts" });
        Assert.Equal(["canResume"], await OfferedAsync(Technician, held));
        await ActAsync(Technician, held, "resume");
        Assert.DoesNotContain(
            held.ToString(), (await Technician.OperationAsync("A13")).Rows.Select(row => row.Key));
    }

    [Fact]
    public async Task WhoeverTakesTheCallsLetsACallGoOnButNoOtherWork()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var call = (await SucceedAsync(planner.PostAsync("service-calls", new
        {
            work = new
            {
                facilityId = Organization.FacilityId,
                workTypeId = WorkType,
                priority = "High",
                title = "Lamp is dark",
                description = "No light since this morning.",
                assignment = new { assigneeId = Member },
            },
            channel = "Phone",
            callerName = "Robin Reed",
            callerPhone = "+4930123456",
        }), HttpStatusCode.Created)).Body.GetProperty("work").GetProperty("id").GetGuid();
        await StartAndHoldAsync(call);
        var plain = await HeldAsync();

        Assert.True((await ActionsAsync(planner, call)).GetProperty("isCall").GetBoolean());
        Assert.Equal(["canAssign", "canContinue", "canCancel"], await OfferedAsync(planner, call));
        Assert.False((await ActionsAsync(planner, plain)).GetProperty("isCall").GetBoolean());
        Assert.Equal(["canAssign", "canCancel"], await OfferedAsync(planner, plain));
        Assert.Equal(NotFound, (await ContinueAsync(plain)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ContinueAsync(call)).Status);

        async Task<Answer> ContinueAsync(Guid work) => await planner.PostAsync(
            $"service-calls/{work}/continue",
            new { version = (await ActionsAsync(planner, work)).GetProperty("version").GetInt32() });
    }

    [Fact]
    public async Task AStepThatTheViewOfferedIsStillRefusedAfterTheWorkChanged()
    {
        var held = await HeldAsync();
        var version = (await ActionsAsync(Admin, held)).GetProperty("version").GetInt32();
        await ActAsync(Technician, held, "resume");

        var late = await Admin.PutAsync(
            $"work-orders/{held}/assignment", new { version, assigneeId = (Guid?)null, teamId = (Guid?)null });

        Assert.Equal(HttpStatusCode.Conflict, late.Status);
    }

    [Fact]
    public async Task ARowThatOpensNoWorkOffersNoStep()
    {
        await AddWorkAsync();

        var rows = (await Admin.OperationAsync("V02")).View.GetProperty("rows").GetProperty("items").EnumerateArray();

        Assert.Equal(JsonValueKind.Null, Assert.Single(rows).GetProperty("actions").ValueKind);
    }

    private async Task<Guid> HeldAsync()
    {
        var work = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await StartAndHoldAsync(work);
        return work;
    }

    private async Task StartAndHoldAsync(Guid work)
    {
        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "hold", version => new { version, reason = "Parts" });
    }

    /// <summary>The steps that are offered in the list of works. A paused work offers the same ones in its own view.</summary>
    private static async Task<IReadOnlyList<string>> OfferedAsync(OrganizationClient reader, Guid work)
    {
        var actions = await ActionsAsync(reader, work);
        var paused = (await reader.OperationAsync("A13")).View.GetProperty("rows").GetProperty("items").EnumerateArray()
            .Where(row => row.GetProperty("key").GetString() == work.ToString());
        Assert.All(paused, row => Assert.Equal(actions.GetRawText(), row.GetProperty("actions").GetRawText()));
        return [.. actions.EnumerateObject().Where(step => step.Name.StartsWith("can", StringComparison.Ordinal)
            && step.Value.GetBoolean()).Select(step => step.Name)];
    }

    private static async Task<JsonElement> ActionsAsync(OrganizationClient reader, Guid work) =>
        ItemsOf((await SucceedAsync(reader.TryWorksAsync("OP09", "Works"))).Body)
            .Single(item => IdOf(item) == work).GetProperty("actions");

    private static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();
}
