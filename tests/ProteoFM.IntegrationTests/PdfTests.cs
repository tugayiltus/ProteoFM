using System.Net;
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
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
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
        var blind = await admin.PostAsync(path, To(planner, idle));
        var stranger = await admin.PostAsync(path, To(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Equal("work_order.pdf_recipient_count", Error(many));
        Assert.Equal("work_order.pdf_recipient_count", Error(nobody));
        Assert.Equal("work_order.pdf_recipient_access", Error(blind));
        Assert.Equal("work_order.pdf_recipient_access", Error(stranger));
        Assert.Equal(0L, await CountAsync(Requested));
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
        var german = Assert.Single(await mail.ReadAsync(EmailOf("second")));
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
