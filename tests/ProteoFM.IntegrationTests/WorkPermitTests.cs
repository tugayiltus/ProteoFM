using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The way of a permit from the draft to the closing, and who may take which step.</summary>
public sealed class WorkPermitTests(DatabaseFixture database, StorageFixture storage)
    : WorkPermitTestBase(database, storage)
{
    [Fact]
    public async Task APermitGoesFromTheDraftToTheClosing()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var permit = await Office.DraftAsync(Technician.Client, work, type, [Technician.Member]);
        Assert.Equal("Submitted", StateOf((await Office.StepAsync(Technician.Client, permit, "submit")).Body));
        Assert.Equal("Reviewed", StateOf((await Office.StepAsync(Approver.Client, permit, "review")).Body));

        var approved = await Office.SignedAsync(Approver.Client, permit, "approve");
        Assert.Equal("Approved", StateOf(approved.Body));
        Assert.NotEqual(Guid.Empty, approved.Body.GetProperty("approvalFileId").GetGuid());

        Assert.Equal("Active", StateOf((await Office.TryStartAsync(Technician.Client, permit)).Body));
        Assert.Equal("HandedBack", StateOf((await Office.SignedAsync(Technician.Client, permit, "hand-back")).Body));

        var closed = await Office.StepAsync(Approver.Client, permit, "close");
        Assert.Equal("Closed", StateOf(closed.Body));
        Assert.Empty(closed.Body.GetProperty("actions").EnumerateArray());
        Assert.Equal(Conflict("wrong_state"), (await Office.TryStepAsync(Approver.Client, permit, "close")).Refusal);
    }

    /// <summary>The approval and the start are two steps, and each asks for its own right.</summary>
    [Fact]
    public async Task TheApprovalDoesNotStartThePermit()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var permit = await Office.SubmitAsync(Technician.Client, work, type, [Technician.Member]);
        Assert.Equal(Conflict("wrong_state"), (await Office.TryStartAsync(Technician.Client, permit)).Refusal);

        var other = await SignInAsync("other", Role.Technician);
        // The work belongs to somebody else, so this person does not even hear that the permit exists.
        Assert.Equal(
            (HttpStatusCode.NotFound, "not_found"),
            (await Office.TryStepAsync(other.Client, permit, "review")).Refusal);
        var planner = await SignInAsync("planner", Role.Planner);
        Assert.Equal(Forbidden, (await Office.TryStepAsync(planner.Client, permit, "review")).Refusal);

        await Office.ApproveAsync(Approver.Client, permit);
        Assert.Equal("Approved", await Office.StateAsync(permit));
    }

    /// <summary>A second role changes nothing: the rule looks at the person.</summary>
    [Fact]
    public async Task NobodyApprovesTheirOwnPermit()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var permit = await Office.SubmitAsync(Admin, work, type, [Technician.Member]);

        Assert.Equal(OwnDecision, (await Office.TryStepAsync(Admin, permit, "review")).Refusal);
        Assert.Equal(OwnDecision, (await Office.TryStepAsync(
            Admin, permit, "refuse", version => new { version, note = "No." })).Refusal);
        Assert.DoesNotContain("Review", await ActionsAsync(Admin, permit));

        await Office.StepAsync(Approver.Client, permit, "review");
        Assert.Equal(OwnDecision, (await Office.SignedAsync(Admin, permit, "approve")).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Office.SignedAsync(Approver.Client, permit, "approve")).Status);
    }

    [Fact]
    public async Task NobodyOfTheCrewOrOfTheWorkDecides()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var crew = await SignInWithBothAsync("crew");
        var before = await SignInWithBothAsync("before");
        var work = await SaveWorkAsync(("assignment", new { assigneeId = before.Member }));
        await AssignAsync(work, Technician.Member);
        var permit = await Office.SubmitAsync(Technician.Client, work, type, [Technician.Member, crew.Member]);

        foreach (var person in new[] { crew, before })
        {
            Assert.Equal(OwnDecision, (await Office.TryStepAsync(person.Client, permit, "review")).Refusal);
        }
    }

    [Fact]
    public async Task ASignatureIsAnOwnNewPictureOfTheWork()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var old = await PermitOffice.SignAsync(Approver.Client, work);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        var permit = await Office.SubmitAsync(Technician.Client, work, type, [Technician.Member]);
        await Office.StepAsync(Approver.Client, permit, "review");
        var foreign = await PermitOffice.SignAsync(Technician.Client, work);
        var elsewhere = await PermitOffice.SignAsync(Approver.Client, await GivenWorkAsync());

        foreach (var wrong in new[] { old, foreign, elsewhere, Guid.NewGuid() })
        {
            Assert.Equal(WrongTarget, (await Office.SignedAsync(Approver.Client, permit, "approve", wrong)).Refusal);
        }

        Assert.Equal("Reviewed", await Office.StateAsync(permit));
    }

    [Fact]
    public async Task ASignatureStandsForOneStep()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var first = await Office.SubmitAsync(Technician.Client, work, type, [Technician.Member]);
        var second = await Office.SubmitAsync(Technician.Client, work, type, [Technician.Member]);
        await Office.StepAsync(Approver.Client, first, "review");
        await Office.StepAsync(Approver.Client, second, "review");
        var picture = await PermitOffice.SignAsync(Approver.Client, work);
        Assert.Equal(HttpStatusCode.OK, (await Office.SignedAsync(Approver.Client, first, "approve", picture)).Status);

        Assert.Equal(WrongTarget, (await Office.SignedAsync(Approver.Client, second, "approve", picture)).Refusal);
    }

    [Fact]
    public async Task TheStartConfirmsEveryPrecondition()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var permit = await Office.ApproveAsync(Technician.Client, Approver.Client, work, type, [Technician.Member]);

        var refused = await Office.TryStartAsync(Technician.Client, permit, 1);

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal(["confirmed"], refused.Fields);
        Assert.Equal("Approved", await Office.StateAsync(permit));
        Assert.Equal(HttpStatusCode.OK, (await Office.TryStartAsync(Technician.Client, permit)).Status);
    }

    [Fact]
    public async Task APermitIsNotStartedBeforeItsPeriod()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var from = Api.Clock.GetUtcNow().AddMinutes(10);
        var permit = await Office.ApproveAsync(
            Technician.Client, Approver.Client, work, type, [Technician.Member], from);
        Assert.Equal(Conflict("outside_period"), (await Office.TryStartAsync(Technician.Client, permit)).Refusal);

        Api.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(HttpStatusCode.OK, (await Office.TryStartAsync(Technician.Client, permit)).Status);
    }

    [Fact]
    public async Task APeriodHasAnOrderAndALimit()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var now = Api.Clock.GetUtcNow();
        foreach (var (from, length) in new[]
        {
            (now, TimeSpan.Zero), (now.AddHours(-2), TimeSpan.FromHours(1)), (now, TimeSpan.FromHours(9)),
        })
        {
            var refused = await Office.TryDraftAsync(Technician.Client, work, type, [Technician.Member], from, length);
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
            Assert.Equal(["validUntil"], refused.Fields);
        }
    }

    /// <summary>The documents that a type asks for are the skills of the profile.</summary>
    [Fact]
    public async Task TheCrewHasTheDocumentsOfTheType()
    {
        var skill = await Admin.PostAsync("skills", new { name = "Fire watch", workTypeIds = new[] { WorkType } });
        var type = await Office.PublishAsync(Admin, terms: PermitOffice.Terms(skillIds: skill.Id));
        await Office.RequireKindAsync(Admin, type, WorkType);
        var work = await GivenWorkAsync();
        var permit = await Office.DraftAsync(Technician.Client, work, type, [Technician.Member]);
        Assert.Equal(Conflict("crew_unqualified"), (await Office.TryStepAsync(Technician.Client, permit, "submit")).Refusal);

        var saved = await Admin.PutAsync($"workforce/{Technician.Member}", new
        {
            version = 0,
            skillIds = new[] { skill.Id },
            workTypeIds = new[] { WorkType },
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        Assert.Equal(HttpStatusCode.OK, (await Office.TryStepAsync(Technician.Client, permit, "submit")).Status);
    }

    /// <summary>A renewal is a new permit with every step. The old one ends when the new one starts.</summary>
    [Fact]
    public async Task ARenewalIsValidatedLikeTheFirstPermit()
    {
        var (work, first, _) = await RunningAsync();
        await SuspendAsync(first);
        var from = Api.Clock.GetUtcNow();
        var renewed = await Technician.Client.PostAsync(
            $"{PermitOffice.Permits}/{first}/renew",
            new { validFrom = from, validUntil = from + PermitOffice.Period });
        Assert.Equal(HttpStatusCode.Created, renewed.Status);
        Assert.Equal("Draft", StateOf(renewed.Body));
        Assert.Equal(first, renewed.Body.GetProperty("renewedFromId").GetGuid());
        var second = PermitOffice.IdOf(renewed.Body);
        Assert.Equal(PermitOffice.Needed, (await TryResumeAsync(work)).Refusal);

        await Office.StepAsync(Technician.Client, second, "submit");
        await Office.ApproveAsync(Approver.Client, second);
        Assert.Equal(PermitOffice.Needed, (await TryResumeAsync(work)).Refusal);
        await Office.TryStartAsync(Technician.Client, second);

        Assert.Equal("Renewed", await Office.StateAsync(first));
        Assert.Equal(HttpStatusCode.OK, (await TryResumeAsync(work)).Status);
    }

    [Fact]
    public async Task WhoeverHandedThePlaceBackDoesNotClose()
    {
        var (_, permit, _) = await RunningAsync();
        var third = await SignInAsync("third", Role.FacilityAdmin);
        Assert.Equal(HttpStatusCode.OK, (await Office.SignedAsync(Approver.Client, permit, "hand-back")).Status);

        Assert.Equal(OwnDecision, (await Office.TryStepAsync(Approver.Client, permit, "close")).Refusal);
        Assert.DoesNotContain("Close", await ActionsAsync(Approver.Client, permit));
        Assert.Contains("Close", await ActionsAsync(third.Client, permit));
        Assert.Equal(HttpStatusCode.OK, (await Office.TryStepAsync(third.Client, permit, "close")).Status);
    }

    [Fact]
    public async Task NobodyWithAPartInTheWorkCloses()
    {
        var (work, permit, _) = await RunningAsync();
        var before = await SignInWithBothAsync("before");
        Assert.Equal(HttpStatusCode.OK, (await Office.SignedAsync(Technician.Client, permit, "hand-back")).Status);
        Assert.Contains("Close", await ActionsAsync(before.Client, permit));

        await HasWorkedAsync(work, before.Member);

        Assert.DoesNotContain("Close", await ActionsAsync(before.Client, permit));
        Assert.Equal(OwnDecision, (await Office.TryStepAsync(before.Client, permit, "close")).Refusal);
    }

    [Fact]
    public async Task ARepeatedRequestMakesOnePermit()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var key = Guid.NewGuid().ToString();
        var from = Api.Clock.GetUtcNow();
        var body = new
        {
            workOrderId = work,
            permitTypeId = type,
            validFrom = from,
            validUntil = from + PermitOffice.Period,
            crewIds = new[] { Technician.Member },
        };
        Assert.Equal(HttpStatusCode.Created, (await Technician.Client.PostAsync(PermitOffice.Permits, body, key)).Status);

        Assert.Equal(
            (HttpStatusCode.Conflict, "idempotency.replayed"),
            (await Technician.Client.PostAsync(PermitOffice.Permits, body, key)).Refusal);
        Assert.Single((await Technician.Client.ReadAsync($"work-orders/{work}/permits")).GetProperty("permits").EnumerateArray());
    }

    [Fact]
    public async Task AnOldVersionIsRefused()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var permit = await Office.DraftAsync(Technician.Client, await GivenWorkAsync(), type, [Technician.Member]);
        await Office.StepAsync(Technician.Client, permit, "submit");

        var refused = await Approver.Client.PostAsync($"{PermitOffice.Permits}/{permit}/review", new { version = 1 });

        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), refused.Refusal);
    }

    private Task<object?> HasWorkedAsync(Guid work, Guid member) => Organization.ExecuteAsync(
        """
        INSERT INTO org.time_entries (tenant_id, id, work_order_id, user_id, kind, started_at, ended_at, minutes)
        SELECT $1, gen_random_uuid(), $2, user_id, 'Timer', now() - interval '1 hour', now(), 60
        FROM identity.memberships WHERE id = $3
        """,
        Organization.Id, work, member);
}
