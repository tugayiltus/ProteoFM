using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A33: the work that follows a failed item, and the piece or the company that it needs.</summary>
public sealed class FollowUpWorkTests(DatabaseFixture database) : MaterialTestBase(database)
{
    private static readonly (HttpStatusCode, string) WrongSerial =
        (HttpStatusCode.UnprocessableEntity, "inspection.wrong_serial");

    private static readonly (HttpStatusCode, string) Invalid = (HttpStatusCode.BadRequest, "validation.failed");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OutsideTheLimitOneWorkFollows(bool alsoByRule)
    {
        if (alsoByRule)
        {
            await SucceedAsync(Admin.PutAsync("finding-rule", new { version = 0, automaticWork = "EveryFailure" }));
        }

        var work = await StartedAsync();
        await SucceedAsync(FailAsync(work));

        // A second round of the same work finds the same, while the first work that follows is still open.
        await RepeatAsync(work);
        await SucceedAsync(FailAsync(work));

        var made = await FollowingAsync();
        Assert.Equal(2, await CountAsync("findings"));
        Assert.Equal("Change the seal", TextOf(await Admin.ReadAsync($"work-orders/{made}"), "title"));
        Assert.Equal(1, await CountWhereAsync("findings", "corrective_work_order_id IS NOT NULL"));
    }

    [Fact]
    public async Task InsideTheLimitNothingFollows()
    {
        var work = await StartedAsync();

        await SucceedAsync(HandInAsync(await AnsweredAsync(work, true)));

        Assert.Equal((0, 0), (await CountWhereAsync("work_orders", "title = 'Change the seal'"), await CountAsync("findings")));
    }

    [Fact]
    public async Task TheWorkThatFollowsCarriesTheSerialAndTheNeedForAService()
    {
        var asset = await AddAssetAsync("P-9");
        await Organization.ExecuteAsync("UPDATE org.assets SET serial_number = 'Pump-9' WHERE id = $1", asset);
        var work = await StartedAsync(asset);

        await SucceedAsync(FailAsync(work, " pump-9 ", needsService: true));

        var followUp = (await ReadMaterialsAsync(await FollowingAsync())).GetProperty("followUp");
        Assert.Equal("PUMP-9", TextOf(followUp, "serial"));
        Assert.True(followUp.GetProperty("needsService").GetBoolean());
        Assert.Equal(work, IdOf(followUp.GetProperty("origin")));
        Assert.Equal(JsonValueKind.Null, (await ReadMaterialsAsync(work)).GetProperty("followUp").ValueKind);
        var finding = await Admin.ReadAsync($"findings/{await Organization.ExecuteAsync(
            "SELECT id FROM org.findings WHERE tenant_id = $1", Organization.Id)}");
        Assert.Equal("PUMP-9", TextOf(finding, "serialNumber"));
        Assert.True(finding.GetProperty("needsService").GetBoolean());
    }

    /// <summary>A number of other work gets the same answer as one that nobody knows.</summary>
    [Fact]
    public async Task AWrongSerialIsRefused()
    {
        await PutOnShelfAsync(5);
        var work = await StartedAsync();
        await TakeAsync(work, "SN-1");
        await TakeAsync(await AddWorkAsync(), "SN-2");
        var inspection = await AnsweredAsync(work, false);

        var ofOther = await HandInAsync(inspection, "SN-2");
        var unknown = await HandInAsync(inspection, "SN-3");

        Assert.Equal((WrongSerial, WrongSerial), (ofOther.Refusal, unknown.Refusal));
        Assert.Equal(0, await CountAsync("findings"));
        await SucceedAsync(HandInAsync(inspection, "sn-1"));
        Assert.Equal("SN-1", TextOf((await ReadMaterialsAsync(await FollowingAsync())).GetProperty("followUp"), "serial"));
    }

    [Fact]
    public async Task ANeedNamesAnItemThatFailed()
    {
        var work = await StartedAsync();
        var passed = await AnsweredAsync(work, true);
        Assert.Equal(Invalid, (await HandInAsync(passed, needsService: true)).Refusal);

        // One person has one running timer, so the first work waits.
        await ActAsync(Technician, work, "hold", version => new { version, reason = "Parts", note = "Seal is missing." });
        var failed = await AnsweredAsync(await StartedAsync(), false);

        Assert.Equal(Invalid, (await HandInAsync(failed, "SN\0")).Refusal);
        Assert.Equal(Invalid, (await HandInAsync(failed, " ")).Refusal);
        Assert.Equal(0, await CountAsync("findings"));
    }

    [Fact]
    public async Task TheNeedForAServiceOrdersNothing()
    {
        await SucceedAsync(FailAsync(await StartedAsync(), needsService: true));

        await FollowingAsync();
        Assert.Equal((0, 0), (await CountAsync("purchase_requests"), await CountAsync("purchase_orders")));
        Assert.Equal(0, await CountAsync("vendor_jobs"));
    }

    /// <summary>The work waits in the queue of a team, and its finding belongs to nobody there.</summary>
    [Fact]
    public async Task WhoSeesTheWorkButNotTheFindingLearnsNothingOfIt()
    {
        var other = await SignInAsync("other", Role.Technician);
        var followUp = await FollowingNeedAsync();
        await SucceedAsync(AssignAsync(followUp, null, await CreateTeamAsync(other.Member)));

        var answer = await SucceedAsync(other.Client.GetAsync($"work-orders/{followUp}/materials"));

        Assert.Equal(JsonValueKind.Null, answer.Body.GetProperty("followUp").ValueKind);
        Assert.DoesNotContain("SN-1", answer.Body.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(ItemsOf(await other.Client.ReadAsync("findings")));
    }

    /// <summary>The person who does the work sees its finding, as in the list of findings, but not the work before it.</summary>
    [Fact]
    public async Task TheAssigneeReadsTheFindingAndNoNumberOfAHiddenWork()
    {
        var other = await SignInAsync("other", Role.Technician);
        var followUp = await FollowingNeedAsync();
        await SucceedAsync(AssignAsync(followUp, other.Member));

        var read = (await ReadMaterialsAsync(followUp, other.Client)).GetProperty("followUp");

        var finding = Assert.Single(ItemsOf(await other.Client.ReadAsync("findings")));
        Assert.Equal(TextOf(finding, "title"), TextOf(read, "reason"));
        Assert.Equal("SN-1", TextOf(read, "serial"));
        Assert.True(read.GetProperty("needsService").GetBoolean());
        Assert.Equal(JsonValueKind.Null, read.GetProperty("origin").ValueKind);
        var planned = (await ReadMaterialsAsync(followUp)).GetProperty("followUp").GetProperty("origin");
        Assert.Equal(JsonValueKind.String, planned.GetProperty("name").ValueKind);
    }

    /// <summary>A piece that hidden work about the same asset took gets the answer of an unknown one.</summary>
    [Fact]
    public async Task APieceOfHiddenWorkIsUnknown()
    {
        await PutOnShelfAsync(5);
        var asset = await AddAssetAsync("P-9");
        var other = await SignInAsync("other", Role.Technician);
        var hidden = await AddWorkAsync(asset: asset);
        await SucceedAsync(AssignAsync(hidden, other.Member));
        await TakeAsync(hidden, "SN-5");
        var category = (await SucceedAsync(
            Admin.PostAsync("request-categories", new { name = "Private", priority = "High" }), HttpStatusCode.Created)).Id;
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", hidden, category);
        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = true WHERE id = $1", category);
        var inspection = await AnsweredAsync(await StartedAsync(asset), false);

        Assert.Equal(WrongSerial, (await HandInAsync(inspection, "SN-5")).Refusal);

        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = false WHERE id = $1", category);
        await SucceedAsync(HandInAsync(inspection, "SN-5"));
    }

    /// <summary>The work that follows after an item failed at a numbered piece and a company is needed.</summary>
    private async Task<Guid> FollowingNeedAsync()
    {
        await PutOnShelfAsync(5);
        var work = await StartedAsync();
        await TakeAsync(work, "SN-1");
        await SucceedAsync(FailAsync(work, "SN-1", needsService: true));
        return await FollowingAsync();
    }

    /// <summary>Started work of a template that names what follows when its only question fails.</summary>
    private async Task<Guid> StartedAsync(Guid? asset = null)
    {
        var procedure = await AddProcedureAsync();
        await PublishProcedureAsync(
            procedure, new { type = "yesNo", id = Seal, phase = "Work", label = "Is the seal dry?", isRequired = true });
        var name = $"Seal {Guid.NewGuid():N}";
        var next = TemplateOf(name);
        next["title"] = "Change the seal";
        var follows = (await SucceedAsync(Admin.PostAsync(Templates, next), HttpStatusCode.Created)).Id;
        var template = await AddTemplateAsync(
            $"Check {Guid.NewGuid():N}", procedure: procedure,
            followUps: [new { fieldId = Seal, templateId = follows }]);
        var work = await AddWorkAsync(template, asset);
        await SucceedAsync(StartAsync(work));
        return work;
    }

    private async Task<Guid> AnsweredAsync(Guid work, bool isDry)
    {
        var inspection = (await SucceedAsync(
            Technician.PostAsync("inspections", new { workOrderId = work }), HttpStatusCode.Created)).Id;
        await SucceedAsync(Technician.PutAsync(
            $"inspections/{inspection}/answers/{Seal}",
            new { version = 0, answer = new { type = "boolean", fieldId = Seal, value = isDry } }));
        return inspection;
    }

    private async Task<Answer> FailAsync(Guid work, string? serial = null, bool needsService = false) =>
        await HandInAsync(await AnsweredAsync(work, false), serial, needsService);

    private async Task<Answer> HandInAsync(Guid inspection, string? serial = null, bool needsService = false) =>
        await Technician.PostAsync($"inspections/{inspection}/submit", new
        {
            version = await VersionOfAsync("inspections", inspection),
            followUps = serial is null && !needsService
                ? []
                : new[] { new { fieldId = Seal, serial, needsService } },
        });

    /// <summary>The planner sends the work back after it was handed over.</summary>
    private async Task RepeatAsync(Guid work)
    {
        await ActAsync(Technician, work, "submit", version => new { version, solution = "Done." });
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await ActAsync(Admin, work, "return", version => new { version, reason = "Look again." });
    }

    /// <summary>The only work that follows from a finding.</summary>
    private async Task<Guid> FollowingAsync()
    {
        Assert.Equal(1, await CountWhereAsync(
            "work_orders", "id IN (SELECT corrective_work_order_id FROM org.findings WHERE tenant_id = $1)"));
        return (Guid)(await Organization.ExecuteAsync(
            "SELECT corrective_work_order_id FROM org.findings WHERE tenant_id = $1 AND corrective_work_order_id IS NOT NULL",
            Organization.Id))!;
    }

    private async Task TakeAsync(Guid work, string serial)
    {
        var held = await ReserveAsync(work, 1);
        await SucceedAsync(Admin.PostAsync(
            "stock/issue", new { reservationId = held, quantity = 1, serials = new[] { serial } }));
    }
}
