using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Worker;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because a worker takes the events of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class PdfTests(DatabaseFixture database, MailFixture mail) : IClassFixture<MailFixture>, IAsyncLifetime
{
    private const string Title = "Çatı ığdır şömine ÜĞİ onarımı";
    private const string PdfType = "application/pdf";
    private const string Requested = "type = 'work_order.pdf_requested'";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PollDelay = TimeSpan.FromMilliseconds(100);

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private BrowserClient browser = null!;
    private OrganizationClient admin = null!;
    private Guid workType;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        browser = await api.SignInAsync(organization);
        admin = new OrganizationClient(browser, organization);
        workType = await WorkTypeAsync(organization);
    }

    public async ValueTask DisposeAsync()
    {
        browser.Dispose();
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task ThePdfHasTheNumberTheTitleAndTheWordsOfTheReader()
    {
        var work = await CreateAsync();
        await SpeakAsync(organization.AdminEmail, "tr");

        using var response = await browser.GetAsync(Address(work.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PdfType, response.Content.Headers.ContentType?.MediaType);
        var number = work.Body.GetProperty("number").GetString()!;
        Assert.Equal($"{number}.pdf", response.Content.Headers.ContentDisposition?.FileNameStar);
        var text = ReadText(await response.Content.ReadAsByteArrayAsync(Token));
        Assert.Contains(number, text, StringComparison.Ordinal);
        Assert.Contains(Title, text, StringComparison.Ordinal);
        Assert.Contains("Düşük", text, StringComparison.Ordinal);
        Assert.Contains("Düzeltici", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Only for us", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutAccessToTheWorkThereIsNoPdf()
    {
        var work = await CreateAsync();
        using var technician = await SignInAsync("tech", Role.Technician);
        using var requester = await SignInAsync("asks", Role.Requester);

        using var unseen = await technician.GetAsync(Address(work.Id));
        using var forbidden = await requester.GetAsync(Address(work.Id));

        Assert.Equal(HttpStatusCode.NotFound, unseen.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task OnlyAPlannerSendsItAndOnlyToOneToTenPeopleWhoSeeTheWork()
    {
        var planner = await admin.AddMemberAsync("plans", Role.Planner);
        var idle = await admin.AddMemberAsync("idle", Role.Technician);
        using var technician = await SignInAsync("tech", Role.Technician);
        var assignee = await admin.MemberAsync(EmailOf("tech"));
        var work = await CreateAsync(assignee);
        var path = $"work-orders/{work.Id}/pdf/email";
        using var visible = await technician.GetAsync(Address(work.Id));
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);

        var refused = await new OrganizationClient(technician, organization).PostAsync(path, To(planner));
        var many = await admin.PostAsync(path, To([.. Enumerable.Range(0, 11).Select(_ => Guid.NewGuid())]));
        var nobody = await admin.PostAsync(path, To());
        var missing = await admin.PostAsync(path, new { });
        var empty = await admin.PostAsync(path, new { recipientIds = (Guid[]?)null });
        var blind = await admin.PostAsync(path, To(planner, idle));
        var stranger = await admin.PostAsync(path, To(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Equal("work_order.pdf_recipient_count", Error(many));
        Assert.Equal("work_order.pdf_recipient_count", Error(nobody));
        Assert.Equal("work_order.pdf_recipient_count", Error(missing));
        Assert.Equal("work_order.pdf_recipient_count", Error(empty));
        Assert.Equal("work_order.pdf_recipient_access", Error(blind));
        Assert.Equal("work_order.pdf_recipient_access", Error(stranger));
        Assert.Equal(0L, await CountAsync(Requested));
    }

    [Fact]
    public async Task APlannerOfAnotherSiteWhoSeesTheWorkMayNotSendIt()
    {
        using var visitor = await SignInAsync("visitor", Role.Technician);
        var membership = await admin.MemberAsync(EmailOf("visitor"));
        var other = await admin.AddFacilityAsync("OTHER");
        await organization.ExecuteAsync(
            "INSERT INTO identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at) "
            + "VALUES (gen_random_uuid(), $1, $2, $3, $4, now())",
            organization.Id, membership, other, nameof(Role.Planner));
        var work = await CreateAsync(membership);
        using var visible = await visitor.GetAsync(Address(work.Id));

        var refused = await new OrganizationClient(visitor, organization)
            .PostAsync($"work-orders/{work.Id}/pdf/email", To(membership));

        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), refused.Refusal);
        Assert.Equal(0L, await CountAsync(Requested));
    }

    [Fact]
    public async Task ARecipientNeedsAnAddressAndAMembershipInThisOrganization()
    {
        var silent = await admin.AddMemberAsync("silent", Role.Planner);
        await organization.ExecuteAsync("UPDATE identity.users SET email = NULL WHERE email = $1", EmailOf("silent"));
        var other = await TestOrganization.CreateAsync(database);
        var foreign = (Guid)(await other.ExecuteAsync(
            "SELECT id FROM identity.memberships WHERE tenant_id = $1", other.Id))!;
        var work = await CreateAsync();
        var path = $"work-orders/{work.Id}/pdf/email";

        var withoutAddress = await admin.PostAsync(path, To(silent));
        var fromElsewhere = await admin.PostAsync(path, To(foreign));

        Assert.Equal("work_order.pdf_recipient_access", Error(withoutAddress));
        Assert.Equal("work_order.pdf_recipient_access", Error(fromElsewhere));
        Assert.Equal(0L, await CountAsync(Requested));
    }

    [Fact]
    public async Task TheListNamesThePlannerAndEverybodyElseWhoCanGetThePdf()
    {
        var self = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM identity.memberships WHERE tenant_id = $1", organization.Id))!;
        var planner = await admin.AddMemberAsync("plans", Role.Planner);
        await admin.AddMemberAsync("silent", Role.Planner);
        await organization.ExecuteAsync("UPDATE identity.users SET email = NULL WHERE email = $1", EmailOf("silent"));
        await admin.AddMemberAsync("idle", Role.Technician);
        using var technician = await SignInAsync("tech", Role.Technician);
        var assignee = await admin.MemberAsync(EmailOf("tech"));
        var work = await CreateAsync(assignee);
        var path = $"work-orders/{work.Id}/pdf";

        var list = await admin.ReadAsync($"{path}/recipients");
        var listed = list.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()).ToArray();
        var second = await admin.ReadAsync($"{path}/recipients?page=2&pageSize=2");
        var refused = await new OrganizationClient(technician, organization).GetAsync($"{path}/recipients");
        var unknown = await admin.GetAsync($"work-orders/{Guid.NewGuid()}/pdf/recipients");
        var sent = await admin.PostAsync($"{path}/email", To(listed));

        Assert.Equal(new[] { self, planner, assignee }.Order(), listed.Order());
        Assert.Equal(3, list.GetProperty("total").GetInt32());
        Assert.Equal(listed[2], Assert.Single(second.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Equal(HttpStatusCode.NotFound, unknown.Status);
        Assert.Equal(HttpStatusCode.Accepted, sent.Status);
    }

    [Fact]
    public async Task TenPeopleAreNotTooMany()
    {
        var planners = new List<Guid>();
        for (var number = 0; number < 10; number++)
        {
            planners.Add(await admin.AddMemberAsync($"planner{number}", Role.Planner));
        }

        var work = await CreateAsync();

        var sent = await admin.PostAsync($"work-orders/{work.Id}/pdf/email", To([.. planners]));

        Assert.Equal(HttpStatusCode.Accepted, sent.Status);
        Assert.Equal(10L, await CountAsync(Requested));
    }

    [Fact]
    public async Task NotesForPeopleInTheApplicationAreNotOnThePage()
    {
        var work = await CreateAsync();
        await organization.ExecuteAsync(
            "UPDATE org.work_orders SET requester_message = 'For the requester', hold_reason = 'Parts', "
            + "hold_note = 'Seal is missing', review_note = 'Still leaks' WHERE id = $1", work.Id);

        using var response = await browser.GetAsync(Address(work.Id));

        var text = ReadText(await response.Content.ReadAsByteArrayAsync(Token));
        Assert.Contains(Title, text, StringComparison.Ordinal);
        Assert.All(
            ["Only for us", "For the requester", "Parts", "Seal is missing", "Still leaks"],
            note => Assert.DoesNotContain(note, text, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The worker may read postponed work of every organization, so the event itself is not enough.</summary>
    [Fact]
    public async Task PostponedWorkOfAnotherOrganizationIsNotSent()
    {
        var other = await TestOrganization.CreateAsync(database);
        using var otherBrowser = await api.SignInAsync(other);
        var foreign = await new OrganizationClient(otherBrowser, other).PostAsync("work-orders", new
        {
            facilityId = other.FacilityId,
            workTypeId = await WorkTypeAsync(other),
            priority = "Low",
            title = Title,
            description = "Su damlıyor.",
        });
        Assert.Equal(HttpStatusCode.Created, foreign.Status);
        await other.ExecuteAsync(
            "UPDATE org.work_orders SET status = 'Postponed', postponed_until = now() + interval '1 day' WHERE id = $1",
            foreign.Id);
        var user = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM identity.users WHERE email = $1", organization.AdminEmail))!;
        await organization.ExecuteAsync(
            "INSERT INTO platform.outbox (id, tenant_id, type, payload, deduplication_key, occurred_at, available_at, "
            + "attempts) VALUES (gen_random_uuid(), $1, 'work_order.pdf_requested', $2::jsonb, 'foreign', now(), now(), 0)",
            organization.Id,
            JsonSerializer.Serialize(new { workOrderId = foreign.Id, senderId = user, recipientId = user }));

        using var worker = await StartWorkerAsync();
        await WaitForWorkerAsync();

        Assert.Empty(await mail.ReadAsync(organization.AdminEmail));
    }

    [Fact]
    public async Task EveryRecipientGetsOneMessageInTheirLanguage()
    {
        var first = await admin.AddMemberAsync("first", Role.Planner);
        var second = await admin.AddMemberAsync("second", Role.Technician);
        await SpeakAsync(EmailOf("first"), "tr");
        await SpeakAsync(EmailOf("second"), "de");
        var work = await CreateAsync(second);
        var path = $"work-orders/{work.Id}/pdf/email";

        var sent = await admin.PostAsync(path, To(first, second, first), "one");
        var again = await admin.PostAsync(path, To(first, second, first), "one");
        using var worker = await StartWorkerAsync();
        await WaitForWorkerAsync();

        Assert.Equal(HttpStatusCode.Accepted, sent.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        var turkish = Assert.Single(await mail.ReadAsync(EmailOf("first")));
        // The technician also got the news of the assignment, which has no file.
        var german = Assert.Single(await mail.ReadAsync(EmailOf("second")), message => message.Files.Count > 0);
        var number = work.Body.GetProperty("number").GetString()!;
        Assert.Contains(Title, turkish.Subject, StringComparison.Ordinal);
        Assert.Contains("İş emri", turkish.Text, StringComparison.Ordinal);
        Assert.Contains("Arbeitsauftrag", german.Text, StringComparison.Ordinal);
        Assert.Equal($"{number}.pdf", Assert.Single(turkish.Files).Name);
        Assert.Contains("Düşük", ReadText(turkish.Files[0].Content), StringComparison.Ordinal);
        Assert.Contains("Niedrig", ReadText(Assert.Single(german.Files).Content), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhoeverLostAccessBeforeSendingGetsNothing()
    {
        var stays = await admin.AddMemberAsync("stays", Role.Planner);
        var leaves = await admin.AddMemberAsync("leaves", Role.Planner);
        var loses = await admin.AddMemberAsync("loses", Role.Technician);
        var next = await admin.AddMemberAsync("next", Role.Technician);
        var work = await CreateAsync(loses);
        var sent = await admin.PostAsync($"work-orders/{work.Id}/pdf/email", To(stays, leaves, loses));
        Assert.Equal(HttpStatusCode.Accepted, sent.Status);

        await organization.DeactivateMemberAsync(EmailOf("leaves"));
        await AssignAsync(work.Id, next);
        using var worker = await StartWorkerAsync();
        await WaitForWorkerAsync();

        Assert.Single(await mail.ReadAsync(EmailOf("stays")));
        Assert.Empty(await mail.ReadAsync(EmailOf("leaves")));
        Assert.Empty(await mail.ReadAsync(EmailOf("loses")));
    }

    private static async Task<Guid> WorkTypeAsync(TestOrganization owner) => (Guid)(await owner.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", owner.Id))!;

    private static object To(params Guid[] recipientIds) => new { recipientIds };

    private static string? Error(Answer answer)
    {
        Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
        return answer.Body.GetProperty("errors").GetProperty("recipientIds")[0].GetString();
    }

    private static string ReadText(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        return string.Join('\n', document.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
    }

    private string EmailOf(string name) => $"{name}@{organization.Slug}.test";

    private string Address(Guid id) => $"/api/v1/orgs/{organization.Id}/work-orders/{id}/pdf";

    private async Task<BrowserClient> SignInAsync(string name, Role role)
    {
        await organization.AddMemberAsync(EmailOf(name), role);
        return await api.SignInAsync(organization, EmailOf(name));
    }

    private Task<object?> SpeakAsync(string email, string locale) =>
        organization.ExecuteAsync("UPDATE identity.users SET locale = $1 WHERE email = $2", locale, email);

    private async Task<Answer> CreateAsync(Guid? assigneeId = null)
    {
        var created = await admin.PostAsync("work-orders", new
        {
            facilityId = organization.FacilityId,
            workTypeId = workType,
            priority = "Low",
            title = Title,
            description = "Su damlıyor.",
            internalNote = "Only for us",
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        if (assigneeId is { } assignee)
        {
            await AssignAsync(created.Id, assignee);
        }

        return created;
    }

    private async Task AssignAsync(Guid id, Guid assigneeId)
    {
        var version = (await admin.ReadAsync($"work-orders/{id}")).GetProperty("version").GetInt32();
        var assigned = await admin.PutAsync($"work-orders/{id}/assignment", new { version, assigneeId });
        Assert.Equal(HttpStatusCode.OK, assigned.Status);
    }

    private async Task<long> CountAsync(string condition) => (long)(await organization.ExecuteAsync(
        $"SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND {condition}", organization.Id))!;

    private async Task WaitForWorkerAsync()
    {
        var deadline = DateTime.UtcNow + Patience;
        while (await CountAsync($"{Requested} AND processed_at IS NULL") > 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "The worker did not deliver every message.");
            await Task.Delay(PollDelay, Token);
        }
    }

    private async Task<IHost> StartWorkerAsync()
    {
        var settings = database.WorkerSettings.Concat(mail.Settings).Append(new("DataProtection:KeysPath", keys));
        var worker = WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        return worker;
    }
}
