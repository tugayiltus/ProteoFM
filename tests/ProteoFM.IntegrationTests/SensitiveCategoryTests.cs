using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Only its teams and the person who asked read a request of a sensitive category, wherever it could show.</summary>
public sealed class SensitiveCategoryTests(DatabaseFixture database) : CatalogTestBase(database)
{
    private const string Title = "Terminal is dark";
    private Person handler = null!;
    private Person planner = null!;
    private Guid team;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        handler = await SignInAsync("handler", Role.Planner);
        planner = await SignInAsync("planner", Role.Planner);
        team = await CreateTeamAsync(handler.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, team)).Status);
    }

    [Fact]
    public async Task ARequestShowsOnlyToItsTeamAndToWhoAsked()
    {
        var other = await SignInAsync("other", Role.Requester);
        var request = await SendAsync();
        string[] parts = ["", "/history", "/comments", "/recurrence", "/pdf"];

        // The same addresses open for the team. Otherwise a wrong address would look like a closed one.
        using var browser = await Api.SignInAsync(Organization, handler.Email);
        foreach (var part in parts)
        {
            using var opened = await browser.GetAsync($"/api/v1/orgs/{Organization.Id}/work-orders/{request}{part}");
            Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        }

        foreach (var person in new[] { planner.Client, Admin })
        {
            foreach (var part in parts)
            {
                Assert.Equal(NotFound, (await person.GetAsync($"work-orders/{request}{part}")).Refusal);
            }

            Assert.Equal(
                NotFound, (await person.PostAsync($"work-orders/{request}/reject", new { version = 1, reason = "No." })).Refusal);
        }

        Assert.Equal(NotFound, (await other.Client.GetAsync($"requests/mine/{request}")).Refusal);
        Assert.Equal(Title, TextOf(await Requester.Client.ReadAsync($"requests/mine/{request}"), "title"));
        Assert.Equal(Title, TextOf(await handler.Client.ReadAsync($"work-orders/{request}"), "title"));
    }

    [Theory]
    [InlineData("work-orders")]
    [InlineData("work-orders?search=dark")]
    [InlineData("approvals")]
    [InlineData("activities")]
    public async Task NoListNamesTheRequest(string address)
    {
        await SendWithWorkAsync();

        Assert.Contains(Title, (await handler.Client.ReadAsync(address)).GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(Title, (await planner.Client.ReadAsync(address)).GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(Title, (await Admin.ReadAsync(address)).GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("work-orders/summary")]
    [InlineData("reports/work-orders")]
    public async Task NoFigureCountsTheRequest(string address)
    {
        var before = (await planner.Client.ReadAsync(address)).GetRawText();
        Assert.Equal(before, (await handler.Client.ReadAsync(address)).GetRawText());
        await SendWithWorkAsync();

        Assert.Equal(before, (await planner.Client.ReadAsync(address)).GetRawText());
        Assert.NotEqual(before, (await handler.Client.ReadAsync(address)).GetRawText());
    }

    [Fact]
    public async Task AnExportLeavesTheRequestOut()
    {
        await SendWithWorkAsync();

        Assert.Contains(Title, await ExportAsync(handler.Email), StringComparison.Ordinal);
        Assert.DoesNotContain(Title, await ExportAsync(planner.Email), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlySomebodyOfTheTeamPutsWorkIntoTheCategory()
    {
        Assert.Equal(WrongTarget, (await CreateAsync(planner.Client)).Refusal);
        Assert.Equal(WrongTarget, (await CreateAsync(Admin)).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await CreateAsync(handler.Client)).Status);
    }

    [Fact]
    public async Task TheWorkIsGivenOnlyToTheTeam()
    {
        var stranger = await SignInAsync("stranger", Role.Technician);
        var member = await SignInAsync("member", Role.Technician);
        await SetTeamAsync(team, handler.Member, member.Member);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CreateAsync(handler.Client, stranger.Member)).Status);
        var given = await CreateAsync(handler.Client, member.Member);
        Assert.Equal(HttpStatusCode.Created, given.Status);
        Assert.Equal(HttpStatusCode.OK, (await member.Client.GetAsync($"work-orders/{given.Id}")).Status);

        // Whoever leaves the team loses the work, too.
        await SetTeamAsync(team, handler.Member);
        Assert.Equal(NotFound, (await member.Client.GetAsync($"work-orders/{given.Id}")).Refusal);
    }

    [Fact]
    public async Task ATemplateGivesTheWorkToNoDepartment()
    {
        var work = (await CreateAsync(handler.Client)).Id;
        var department = (await Admin.PostAsync("departments", new { code = "D", name = "D" })).Id;
        var template = (await Admin.PostAsync("work-order-templates", new
        {
            name = "Terminal",
            title = Title,
            description = "Look at the cable.",
            workTypeId = WorkType,
            priority = "Medium",
            departmentId = department,
        })).Id;

        var compared = await handler.Client.GetAsync($"work-orders/{work}/template-difference?templateId={template}");
        var applied = await handler.Client.PostAsync(
            $"work-orders/{work}/template", new { version = 1, templateId = template, templateVersion = 1, isConfirmed = true });

        Assert.Equal(WrongTarget, compared.Refusal);
        Assert.Equal(WrongTarget, applied.Refusal);
    }

    [Fact]
    public async Task ACategoryWithoutATeamInTheFacilityTakesNoRequest()
    {
        await Organization.ExecuteAsync("UPDATE org.teams SET is_active = false WHERE id = $1", team);

        Assert.Equal(WrongTarget, (await AskAsync(Requester.Client, null, null)).Refusal);
    }

    private async Task<Guid> SendAsync()
    {
        var sent = await AskAsync(Requester.Client, null, null);
        Assert.True(sent.Status == HttpStatusCode.Created, $"{sent.Status} {sent.Body}");
        return sent.Id;
    }

    /// <summary>A request that waits stands only in the approvals. The other places show work.</summary>
    private async Task SendWithWorkAsync()
    {
        await SendAsync();
        Assert.Equal(HttpStatusCode.Created, (await CreateAsync(handler.Client)).Status);
    }

    private Task<Answer> CreateAsync(OrganizationClient person, Guid? assignee = null) =>
        person.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            categoryId = Category,
            priority = "Medium",
            title = Title,
            description = "At the first till.",
            assignment = new { assigneeId = assignee },
        });

    private async Task<string> ExportAsync(string email)
    {
        using var browser = await Api.SignInAsync(Organization, email);
        using var response = await browser.GetAsync(
            $"/api/v1/orgs/{Organization.Id}/reports/work-orders/export?format=Csv&language=en");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Token);
    }
}
