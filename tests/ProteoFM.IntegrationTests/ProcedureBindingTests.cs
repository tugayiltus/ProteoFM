using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ProcedureBindingTests(DatabaseFixture database) : ProcedureBindingTestBase(database)
{
    [Fact]
    public async Task OpenWorkKeepsItsQuestionsWhenANewVersionIsPublished()
    {
        var procedure = await PublishedAsync("First question?");
        var template = await SaveTemplateAsync("Pump", ("procedureId", procedure));
        var byTemplate = await SaveWorkAsync(("templateId", template.Id));
        var byHand = await SaveWorkAsync();
        var bound = await BindAsync(Admin, byHand, new { procedureId = procedure });
        Assert.Equal(HttpStatusCode.OK, bound.Status);

        await PublishAsync(procedure, "Second question?");

        Assert.Equal((1, "First question?"), await QuestionAsync(Admin, byTemplate));
        Assert.Equal((1, "First question?"), await QuestionAsync(Admin, byHand));
        var later = await SaveWorkAsync(("templateId", template.Id));
        Assert.Equal((2, "Second question?"), await QuestionAsync(Admin, later));
        var read = await WorkAsync(byTemplate);
        Assert.Equal("Pump", TextOf(read.GetProperty("template"), "name"));
        Assert.Equal(1, read.GetProperty("procedure").GetProperty("number").GetInt32());
        Assert.Equal(2, (await Admin.ReadAsync($"{Templates}/{template.Id}"))
            .GetProperty("procedure").GetProperty("publishedNumber").GetInt32());
    }

    [Fact]
    public async Task APlannerCanNameAnOlderVersion()
    {
        var procedure = await PublishedAsync("First question?");
        await PublishAsync(procedure, "Second question?");
        var template = await SaveTemplateAsync("Pump", ("procedureId", procedure));
        var first = new { procedureId = procedure, number = 1 };

        var withTemplate = await SaveWorkAsync(("templateId", template.Id), ("procedure", first));
        var without = await SaveWorkAsync(("procedure", first));
        var unknown = await Admin.PostAsync("work-orders", Work(("procedure", new { procedureId = procedure, number = 3 })));

        Assert.Equal(1, (await QuestionAsync(Admin, withTemplate)).Number);
        Assert.Equal(1, (await QuestionAsync(Admin, without)).Number);
        Assert.Equal(WrongTarget, unknown.Refusal);
        Assert.Equal(["procedure"], unknown.Fields);
    }

    [Fact]
    public async Task ASimpleTemplateAndWorkWithoutAProcedureStayAsTheyWere()
    {
        var template = await SaveTemplateAsync("Simple");
        var work = await SaveWorkAsync(("templateId", template.Id));
        var plain = await CreateWorkAsync();

        var saved = await Admin.ReadAsync($"{Templates}/{template.Id}");
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("procedure").ValueKind);
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("department").ValueKind);
        Assert.Empty(saved.GetProperty("followUps").EnumerateArray());
        foreach (var id in new[] { work, plain })
        {
            Assert.Equal(JsonValueKind.Null, (await WorkAsync(id)).GetProperty("procedure").ValueKind);
            Assert.Equal(NotFound, (await Admin.GetAsync($"work-orders/{id}/procedure")).Refusal);
        }

        Assert.Equal(JsonValueKind.Null, (await WorkAsync(plain)).GetProperty("template").ValueKind);
        var technician = await SignInAsync("tech", Role.Technician);
        await AssignAsync(plain, technician.Member);
        await ActAsync(technician.Client, plain, "start");
    }

    [Fact]
    public async Task AnArchivedProcedureStaysWithOpenWorkAndIsRefusedForNewWork()
    {
        var procedure = await PublishedAsync();
        var template = await SaveTemplateAsync("Pump", ("procedureId", procedure));
        var open = await SaveWorkAsync(("templateId", template.Id));
        var other = await SaveWorkAsync();

        await ArchiveAsync(procedure);

        Assert.Equal((1, "Is the seal dry?"), await QuestionAsync(Admin, open));
        var choice = new { procedureId = procedure };
        Assert.Equal(Archived, (await Admin.PostAsync("work-orders", Work(("templateId", template.Id)))).Refusal);
        Assert.Equal(Archived, (await Admin.PostAsync("work-orders", Work(("procedure", choice)))).Refusal);
        Assert.Equal(Archived, (await BindAsync(Admin, other, choice)).Refusal);
        Assert.Equal(WrongTarget, (await Admin.PostAsync(Templates, Template("New", ("procedureId", procedure)))).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync(
            $"{Templates}/{template.Id}", Template("Renamed", ("procedureId", procedure), ("version", 1)))).Status);
    }

    [Fact]
    public async Task ATemplateBringsItsOwnProcedureAndHasToBeActive()
    {
        var procedure = await PublishedAsync();
        var other = await PublishedAsync();
        var draft = (await Admin.PostAsync("procedures", new { code = "DRAFT", title = "Draft" })).Id;
        var template = await SaveTemplateAsync("Pump", ("procedureId", procedure));

        var different = await Admin.PostAsync("work-orders", Work(
            ("templateId", template.Id), ("procedure", new { procedureId = other })));
        var unpublished = await Admin.PostAsync("work-orders", Work(("procedure", new { procedureId = draft })));
        var templateOfDraft = await Admin.PostAsync(Templates, Template("Draft", ("procedureId", draft)));
        await Admin.PostAsync($"{Templates}/{template.Id}/deactivate", new { version = 1 });
        var inactive = await Admin.PostAsync("work-orders", Work(("templateId", template.Id)));

        Assert.Equal(["procedure"], different.Fields);
        Assert.Equal(["procedure"], unpublished.Fields);
        Assert.Equal(["procedureId"], templateOfDraft.Fields);
        Assert.Equal(["templateId"], inactive.Fields);
        Assert.All(new[] { different, unpublished, templateOfDraft, inactive }, answer => Assert.Equal(WrongTarget, answer.Refusal));
    }

    [Fact]
    public async Task AProcedureIsChangedAndTakenAwayOnlyBeforeTheFirstStart()
    {
        var first = await PublishedAsync("First procedure?");
        var second = await PublishedAsync("Second procedure?");
        var technician = await SignInAsync("tech", Role.Technician);
        var work = await SaveWorkAsync(("procedure", new { procedureId = first }));

        Assert.Equal(HttpStatusCode.OK, (await BindAsync(Admin, work, new { procedureId = second })).Status);
        Assert.Equal((1, "Second procedure?"), await QuestionAsync(Admin, work));
        var late = await Admin.PutAsync($"work-orders/{work}/procedure", new { version = 1 });
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), late.Refusal);
        Assert.Equal(HttpStatusCode.OK, (await BindAsync(Admin, work, null)).Status);
        Assert.Equal(NotFound, (await Admin.GetAsync($"work-orders/{work}/procedure")).Refusal);
        await BindAsync(Admin, work, new { procedureId = first });
        await AssignAsync(work, technician.Member);
        Assert.True((await WorkAsync(work)).GetProperty("canBindProcedure").GetBoolean());

        await ActAsync(technician.Client, work, "start");
        Assert.Equal(WrongStatus, (await BindAsync(Admin, work, new { procedureId = second })).Refusal);

        // Another person takes over. The work waits again, but it had begun.
        var next = await SignInAsync("next", Role.Technician);
        await AssignAsync(work, next.Member);
        Assert.Equal(WrongStatus, (await BindAsync(Admin, work, null)).Refusal);
        Assert.False((await WorkAsync(work)).GetProperty("canBindProcedure").GetBoolean());
        Assert.Equal((1, "First procedure?"), await QuestionAsync(next.Client, work));
        Assert.Equal(3L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 AND action = 'work_order.procedure_changed'",
            work));
    }

    [Fact]
    public async Task ATechnicianReadsTheVersionThroughOwnWorkAndNeverTheLibrary()
    {
        var procedure = await PublishedAsync();
        var technician = await SignInAsync("tech", Role.Technician);
        var own = await SaveWorkAsync(("procedure", new { procedureId = procedure }));
        await AssignAsync(own, technician.Member);
        var other = await SaveWorkAsync(("procedure", new { procedureId = procedure }));
        var colleague = await SignInAsync("colleague", Role.Technician);
        await AssignAsync(other, colleague.Member);

        Assert.Equal((1, "Is the seal dry?"), await QuestionAsync(technician.Client, own));
        Assert.Equal(NotFound, (await technician.Client.GetAsync($"work-orders/{other}/procedure")).Refusal);
        Assert.False((await technician.Client.ReadAsync($"work-orders/{own}")).GetProperty("canBindProcedure").GetBoolean());
        foreach (var path in new[]
        {
            "procedures", $"procedures/{procedure}", $"procedures/{procedure}/versions",
            $"procedures/{procedure}/versions/1", Templates,
        })
        {
            Assert.Equal(Forbidden, (await technician.Client.GetAsync(path)).Refusal);
        }
    }

    [Fact]
    public async Task OnlyAPlannerBindsAndOnlyAnAdministratorWritesTemplates()
    {
        var procedure = await PublishedAsync();
        var template = await SaveTemplateAsync("Pump", ("procedureId", procedure));
        var planner = await SignInAsync("planner", Role.Planner);
        var technician = await SignInAsync("tech", Role.Technician);
        var requester = await SignInAsync("requester", Role.Requester);
        var work = await SaveWorkAsync();
        await AssignAsync(work, technician.Member);
        var choice = new { procedureId = procedure };

        Assert.Equal(Forbidden, (await BindAsync(technician.Client, work, choice)).Refusal);
        Assert.Equal(Forbidden, (await technician.Client.GetAsync(Difference(work, template.Id))).Refusal);
        Assert.Equal(Forbidden, (await technician.Client.PostAsync(
            $"work-orders/{work}/template", await ApplicationAsync(work, template.Id))).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await BindAsync(planner.Client, work, choice)).Status);
        Assert.Equal(1, (await QuestionAsync(planner.Client, work)).Number);
        Assert.Equal(Forbidden, (await planner.Client.PutAsync(
            $"{Templates}/{template.Id}", Template("Pump", ("version", 1)))).Refusal);

        var request = await RequestAsync(requester.Client);
        foreach (var id in new[] { work, request })
        {
            Answer[] answers =
            [
                await requester.Client.GetAsync($"work-orders/{id}/procedure"),
                await BindAsync(requester.Client, id, choice),
                await requester.Client.GetAsync(Difference(id, template.Id)),
                await requester.Client.PostAsync($"work-orders/{id}/template", await ApplicationAsync(id, template.Id)),
            ];
            Assert.All(answers, answer => Assert.Contains(answer.Refusal, new (HttpStatusCode, string?)[] { Forbidden, NotFound }));
        }

        Assert.Equal(WrongStatus, (await BindAsync(Admin, request, choice)).Refusal);
    }

    [Fact]
    public async Task ARepeatedRequestChangesNothingASecondTime()
    {
        var procedure = await PublishedAsync();
        var template = await SaveTemplateAsync("Pump", ("procedureId", procedure));
        var body = Work(("templateId", template.Id));
        var made = await Admin.PostAsync("work-orders", body, "new-1");
        var repeated = await Admin.PostAsync("work-orders", body, "new-1");
        var application = await ApplicationAsync(made.Id, template.Id, isConfirmed: true);
        var path = $"work-orders/{made.Id}/template";

        var applied = await Admin.PostAsync(path, application, "apply-1");
        var again = await Admin.PostAsync(path, application, "apply-1");

        Assert.Equal(HttpStatusCode.Created, made.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), repeated.Refusal);
        Assert.Equal(HttpStatusCode.OK, applied.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        Assert.Equal(applied.Version, (await WorkAsync(made.Id)).GetProperty("version").GetInt32());
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.work_orders WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task ATemplateFillsWorkAndOverwritesNothingWithoutAYes()
    {
        var procedure = await PublishedAsync("Of the template?");
        var byHand = await PublishedAsync("By hand?");
        var department = await DepartmentAsync("ELEC");
        var team = await CreateTeamAsync();
        var template = await SaveTemplateAsync(
            "Pump", ("procedureId", procedure), ("departmentId", department), ("estimateMinutes", 45));
        var work = await SaveWorkAsync(
            ("estimateMinutes", 20), ("assignment", new { teamId = team }), ("procedure", new { procedureId = byHand }));
        var before = await RowAsync(work);

        var difference = await Admin.ReadAsync(Difference(work, template.Id));
        var refused = await Admin.PostAsync($"work-orders/{work}/template", await ApplicationAsync(work, template.Id));

        string[] lost = ["description", "estimateMinutes", "team", "procedure"];
        Assert.Equal(lost, difference.GetProperty("overwrites").EnumerateArray().Select(field => field.GetString()));
        Assert.Equal("Water below the pump.", TextOf(difference.GetProperty("current"), "description"));
        Assert.Equal("Behind the door.", TextOf(difference.GetProperty("proposed"), "description"));
        Assert.Equal(45, difference.GetProperty("proposed").GetProperty("estimateMinutes").GetInt32());
        Assert.Equal(JsonValueKind.Null, difference.GetProperty("proposed").GetProperty("team").ValueKind);
        Assert.Equal("ELEC", TextOf(difference.GetProperty("proposed").GetProperty("department"), "name"));
        Assert.Equal((HttpStatusCode.Conflict, "work_order.template_overwrites"), refused.Refusal);
        Assert.Equal(lost.Order(StringComparer.Ordinal), refused.Fields.Order(StringComparer.Ordinal));
        Assert.Equal(before, await RowAsync(work));

        var applied = await Admin.PostAsync(
            $"work-orders/{work}/template", await ApplicationAsync(work, template.Id, isConfirmed: true));

        Assert.Equal(HttpStatusCode.OK, applied.Status);
        Assert.Equal("Behind the door.", TextOf(applied.Body, "description"));
        Assert.Equal("Pump leaks", TextOf(applied.Body, "title"));
        Assert.Equal("Medium", TextOf(applied.Body, "priority"));
        Assert.Equal(45, applied.Body.GetProperty("estimateMinutes").GetInt32());
        Assert.Equal((1, "Of the template?"), await QuestionAsync(Admin, work));
        Assert.Equal($"{department}|", await Organization.ExecuteAsync(
            "SELECT concat(department_id, '|', team_id) FROM org.work_orders WHERE id = $1", work));
        Assert.Empty((await Admin.ReadAsync(Difference(work, template.Id))).GetProperty("overwrites").EnumerateArray());
    }

    [Fact]
    public async Task EmptyFieldsAreFilledWithoutAQuestionAndAnEmptyTemplateTakesNothingAway()
    {
        var procedure = await PublishedAsync();
        var department = await DepartmentAsync("ELEC");
        var full = await SaveTemplateAsync(
            "Full", ("description", "Water below the pump."), ("procedureId", procedure), ("departmentId", department),
            ("estimateMinutes", 45));
        var simple = await SaveTemplateAsync("Simple", ("description", "Water below the pump."));
        var work = await SaveWorkAsync();

        var filled = await Admin.PostAsync($"work-orders/{work}/template", await ApplicationAsync(work, full.Id));
        await PublishAsync(procedure, "Newer?");
        var kept = await Admin.PostAsync($"work-orders/{work}/template", await ApplicationAsync(work, simple.Id));
        var same = await Admin.PostAsync($"work-orders/{work}/template", await ApplicationAsync(work, full.Id));

        Assert.All(new[] { filled, kept, same }, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Equal(45, kept.Body.GetProperty("estimateMinutes").GetInt32());
        Assert.Equal((1, "Is the seal dry?"), await QuestionAsync(Admin, work));
        Assert.Equal(department, await Organization.ExecuteAsync(
            "SELECT department_id FROM org.work_orders WHERE id = $1", work));
        Assert.All(
            new[] { kept, same }, answer => Assert.Equal("Full", TextOf(answer.Body.GetProperty("template"), "name")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AYesDoesNotCountForAProcedureVersionThatWasNotSeen(bool hasProcedure)
    {
        var procedure = await PublishedAsync();
        var template = await SaveTemplateAsync("Pump", ("procedureId", procedure));
        object? byHand = hasProcedure ? new { procedureId = await PublishedAsync("By hand?") } : null;
        var work = await SaveWorkAsync(("procedure", byHand));
        var difference = await Admin.ReadAsync(Difference(work, template.Id));
        var number = difference.GetProperty("proposed").GetProperty("procedure").GetProperty("number").GetInt32();
        var before = await RowAsync(work);
        await PublishAsync(procedure, "Newer?");

        var old = await ApplyAsync(number);
        var none = await ApplyAsync(null);

        Assert.Equal(1, number);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), old.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), none.Refusal);
        Assert.Equal(before, await RowAsync(work));
        Assert.Equal(HttpStatusCode.OK, (await ApplyAsync(2)).Status);
        Assert.Equal((2, "Newer?"), await QuestionAsync(Admin, work));

        Task<Answer> ApplyAsync(int? procedureNumber) => Admin.PostAsync($"work-orders/{work}/template", new
        {
            version = difference.GetProperty("version").GetInt32(),
            templateId = template.Id,
            templateVersion = difference.GetProperty("templateVersion").GetInt32(),
            procedureNumber,
            isConfirmed = true,
        });
    }

    [Fact]
    public async Task ComparingAndApplyingRefuseAnInactiveDepartmentAlike()
    {
        var department = await DepartmentAsync("ELEC");
        var template = await SaveTemplateAsync("Pump", ("departmentId", department));
        var work = await SaveWorkAsync();
        var before = await RowAsync(work);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync(
            $"departments/{department}/deactivate", new { version = 1 })).Status);

        var compared = await Admin.GetAsync(Difference(work, template.Id));
        var applied = await Admin.PostAsync(
            $"work-orders/{work}/template", await ApplicationAsync(work, template.Id, isConfirmed: true));

        Assert.All(new[] { compared, applied }, answer =>
        {
            Assert.Equal(WrongTarget, answer.Refusal);
            Assert.Equal(["departmentId"], answer.Fields);
        });
        Assert.Equal(before, await RowAsync(work));
    }

    [Fact]
    public async Task AYesCountsOnlyForTheTemplateAndTheWorkThatWereSeen()
    {
        var template = await SaveTemplateAsync("Pump");
        var work = await SaveWorkAsync();
        var seen = await ApplicationAsync(work, template.Id, isConfirmed: true);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync(
            $"{Templates}/{template.Id}", Template("Pump", ("version", 1), ("description", "Other.")))).Status);

        var oldTemplate = await Admin.PostAsync($"work-orders/{work}/template", seen);
        var current = await ApplicationAsync(work, template.Id, isConfirmed: true);
        await BindAsync(Admin, work, null);
        var oldWork = await Admin.PostAsync($"work-orders/{work}/template", current);

        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), oldTemplate.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), oldWork.Refusal);
        Assert.Equal("Water below the pump.", TextOf(await WorkAsync(work), "description"));
    }

    private static string Difference(Guid work, Guid template) =>
        $"work-orders/{work}/template-difference?templateId={template}";

    private async Task<Guid> DepartmentAsync(string name)
    {
        var created = await Admin.PostAsync("departments", new { code = name, name });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    /// <summary>What a person sends who has seen the present state of everything.</summary>
    private async Task<object> ApplicationAsync(Guid work, Guid template, bool isConfirmed = false) => new
    {
        version = await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", work),
        templateId = template,
        templateVersion = await Organization.ExecuteAsync(
            "SELECT version FROM org.work_order_templates WHERE id = $1", template),
        procedureNumber = await Organization.ExecuteAsync(
            "SELECT coalesce(max(v.number), 0) FROM org.procedure_versions v "
            + "JOIN org.work_order_templates t ON t.procedure_id = v.procedure_id WHERE t.id = $1", template),
        isConfirmed,
    };

    private async Task<Answer> BindAsync(OrganizationClient person, Guid work, object? procedure) => await person.PutAsync(
        $"work-orders/{work}/procedure", new
        {
            version = await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", work),
            procedure,
        });

    private Task<object?> RowAsync(Guid work) =>
        Organization.ExecuteAsync("SELECT w::text FROM org.work_orders w WHERE id = $1", work);
}
