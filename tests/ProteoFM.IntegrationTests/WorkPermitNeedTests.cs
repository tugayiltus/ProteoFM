using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A needed permit does not vanish with a change of the work, and somebody without a part in it lifts it.</summary>
public sealed class WorkPermitNeedTests(DatabaseFixture database, StorageFixture storage)
    : WorkPermitTestBase(database, storage)
{
    private const string Reason = "The part is replaced without heat.";

    [Fact]
    public async Task ANewKindKeepsTheNeed()
    {
        await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();

        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, await OtherTypeAsync())).Status);

        Assert.Equal(["Missing"], await PermitOffice.GapsAsync(Technician.Client, work));
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);
        Assert.Contains(
            "work_order.permits_kept",
            (await Admin.ReadAsync($"work-orders/{work}/history")).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANewCategoryKeepsTheNeed()
    {
        var category = await AddCategoryAsync();
        await RequireCategoryAsync(await Office.PublishAsync(Admin), category);
        var work = await SaveWorkAsync(("categoryId", category), ("assignment", new { assigneeId = Technician.Member }));
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);

        // The change sends no category.
        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, WorkType)).Status);

        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);
    }

    /// <summary>Going back and forth neither loses the need nor stores it twice.</summary>
    [Fact]
    public async Task TheNeedIsKeptOnce()
    {
        await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var other = await OtherTypeAsync();
        foreach (var kind in new[] { other, WorkType, other })
        {
            Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, kind)).Status);
        }

        Assert.Equal(["Missing"], await PermitOffice.GapsAsync(Technician.Client, work));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.work_permit_requirements WHERE work_order_id = $1", work));
    }

    [Fact]
    public async Task ANewKindBringsItsNeedAtOnce()
    {
        var other = await OtherTypeAsync();
        await Office.ProtectAsync(Admin, other);
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);

        await ChangeWorkAsync(Admin, work, other);

        Assert.Equal("OnHold", await StatusOfAsync(work));
        Assert.Equal(0, await TimersAsync(work));
    }

    /// <summary>The approval of a request chooses the kind of work, so it is a change like any other.</summary>
    [Fact]
    public async Task TheApprovalOfARequestKeepsTheNeed()
    {
        var requester = await SignInAsync("requester", Role.Requester);
        var request = await RequestAsync(requester.Client);
        var kind = (Guid)(await Organization.ExecuteAsync(
            "SELECT work_type_id FROM org.work_orders WHERE id = $1", request))!;
        await Office.ProtectAsync(Admin, kind);
        var other = kind == WorkType ? await OtherTypeAsync() : WorkType;

        var approved = await Admin.PostAsync($"work-orders/{request}/approve", new
        {
            version = await WorkVersionAsync(request),
            priority = "Low",
            workTypeId = other,
            assignment = new { assigneeId = Technician.Member },
        });

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal(PermitOffice.Needed, (await StartAsync(request)).Refusal);
    }

    [Fact]
    public async Task ANeedIsLiftedWithAReasonThatStays()
    {
        var work = await KeptAsync();
        var refused = await NeedAsync(Approver.Client, work, " ");
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal(["reason"], refused.Fields);

        Assert.Equal(HttpStatusCode.OK, (await NeedAsync(Approver.Client, work, Reason)).Status);

        var permits = await Technician.Client.ReadAsync($"work-orders/{work}/permits");
        Assert.Empty(permits.GetProperty("needs").EnumerateArray());
        Assert.Equal(Reason, TextOf(Assert.Single(permits.GetProperty("lifted").EnumerateArray()), "reason"));
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    [Fact]
    public async Task APlannerAddsANeedAndLiftsNone()
    {
        var work = await KeptAsync();
        var planner = await SignInAsync("planner", Role.Planner);

        Assert.Equal(Forbidden, (await NeedAsync(planner.Client, work, Reason)).Refusal);
        Assert.Equal(Forbidden, (await NeedAsync(Technician.Client, work, Reason)).Refusal);
        Assert.Equal(["Missing"], await PermitOffice.GapsAsync(planner.Client, work));
    }

    /// <summary>The rule is the one of the approval: applicant, crew, assignee now or earlier, and time on the work.</summary>
    [Theory]
    [InlineData("applicant")]
    [InlineData("crew")]
    [InlineData("assignee")]
    [InlineData("earlier")]
    [InlineData("time")]
    public async Task NobodyWithAPartInTheWorkLiftsItsNeed(string part)
    {
        var work = await KeptAsync();
        var type = await Office.TypeAsync();
        var person = await SignInWithBothAsync("both");
        switch (part)
        {
            case "applicant":
                await Office.DraftAsync(person.Client, work, type, [Technician.Member]);
                break;
            case "crew":
                await Office.DraftAsync(Technician.Client, work, type, [Technician.Member, person.Member]);
                break;
            case "assignee":
                await AssignAsync(work, person.Member);
                break;
            case "earlier":
                await AssignAsync(work, person.Member);
                await AssignAsync(work, Technician.Member);
                break;
            default:
                await Organization.ExecuteAsync(
                    """
                    INSERT INTO org.time_entries (tenant_id, id, work_order_id, user_id, kind, started_at, ended_at, minutes)
                    SELECT $1, gen_random_uuid(), $2, user_id, 'Timer', now() - interval '1 hour', now(), 60
                    FROM identity.memberships WHERE id = $3
                    """,
                    Organization.Id, work, person.Member);
                break;
        }

        Assert.False((await person.Client.ReadAsync($"work-orders/{work}/permits")).GetProperty("canLift").GetBoolean());
        Assert.Equal(OwnDecision, (await NeedAsync(person.Client, work, Reason)).Refusal);
        // A draft is a permit that has not begun. The need stays either way.
        Assert.Equal([part is "applicant" or "crew" ? "NotStarted" : "Missing"], await PermitOffice.GapsAsync(Admin, work));
    }

    /// <summary>The assignment is allowed. The start is refused.</summary>
    [Fact]
    public async Task WhoeverLiftedANeedNeverDoesTheWork()
    {
        var work = await KeptAsync();
        var person = await SignInWithBothAsync("both");
        Assert.Equal(HttpStatusCode.OK, (await NeedAsync(person.Client, work, Reason)).Status);

        await AssignAsync(work, person.Member);

        Assert.Equal(LiftedByWorker, (await StartAsync(work, person.Client)).Refusal);
        Assert.Equal(0, await TimersAsync(work));

        await AssignAsync(work, Technician.Member);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    /// <summary>A permit that is given later does not help: the person once decided that the work is not dangerous.</summary>
    [Fact]
    public async Task ALaterPermitDoesNotLetTheLifterWork()
    {
        var work = await KeptAsync();
        var type = await Office.TypeAsync();
        var person = await SignInWithBothAsync("both");
        await NeedAsync(person.Client, work, Reason);
        Assert.Equal(HttpStatusCode.OK, (await NeedAsync(Admin, work, null, type)).Status);
        // The applicant sees the work only as long as it is theirs.
        await Office.OpenAsync(Technician.Client, Approver.Client, work, type, person.Member);
        await AssignAsync(work, person.Member);

        Assert.Equal(LiftedByWorker, (await StartAsync(work, person.Client)).Refusal);
    }

    /// <summary>Work that needed a permit because of its kind and has another kind now.</summary>
    private async Task<Guid> KeptAsync()
    {
        await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, await OtherTypeAsync())).Status);
        return work;
    }

    private async Task<Guid> AddCategoryAsync()
    {
        var category = await Admin.PostAsync("request-categories", new { name = "Welding", priority = "High" });
        Assert.Equal(HttpStatusCode.Created, category.Status);
        return category.Id;
    }

    private async Task RequireCategoryAsync(Guid type, Guid category)
    {
        var saved = await Admin.PutAsync($"{PermitOffice.Types}/{type}/requirements", new
        {
            version = await Office.TypeVersionAsync(type),
            workTypeIds = Array.Empty<Guid>(),
            categoryIds = new[] { category },
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
    }
}
