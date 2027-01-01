using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ProteoFM.IntegrationTests;

/// <summary>The records of closed maintenance work and of handed-in inspections, up to the file that somebody opens.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ComplianceDocumentTests(DatabaseFixture database, StorageFixture storage)
    : FindingTestBase(database), IClassFixture<StorageFixture>
{
    private const string Documents = "compliance-documents";
    private const string RequestedEvent = "compliance_document.requested";
    private const string OneIsOpen = "Atthistime1ofthesefindingswerenotclosed.";

    // The worker tries for about 21 minutes.
    private const int StepsOfAllAttempts = 8;

    private static readonly TimeSpan Step = TimeSpan.FromMinutes(15);

    private static readonly (HttpStatusCode, string) NotReady =
        (HttpStatusCode.Conflict, "compliance_document.not_ready");

    private static readonly (HttpStatusCode, string) NothingToRepeat =
        (HttpStatusCode.Conflict, "compliance_document.nothing_to_repeat");

    private static readonly (HttpStatusCode, string) HiddenContent =
        (HttpStatusCode.Forbidden, "compliance_document.hidden_content");

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync("UPDATE platform.tenants SET default_locale = 'en' WHERE id = $1", Organization.Id);
    }

    [Fact]
    public async Task ClosedMaintenanceWorkGetsOneDocument()
    {
        var work = await StartedWorkAsync(await TwoQuestionsAsync());
        await HandInAsync((await BeginAsync(Technician.Client, new { workOrderId = work })).Id);
        Assert.Empty(await OfWorkAsync(Admin, work, _ => true));

        await FinishAsync(work, "New seal.");
        await DeliverAsync();

        var document = Assert.Single(await OfWorkAsync(Admin, work, _ => true));
        Assert.Equal(1, document.GetProperty("number").GetInt32());
        Assert.Equal(JsonValueKind.Null, document.GetProperty("previousId").ValueKind);
        var text = await PrintAsync(Technician.Client, IdOf(document));
        Assert.Contains("Recordofclosedmaintenancework", text, StringComparison.Ordinal);
        Assert.Contains("Itisnotanofficialcertificate.", text, StringComparison.Ordinal);
        Assert.Contains("Newseal.", text, StringComparison.Ordinal);
        Assert.Contains("Checkthepump,version1", text, StringComparison.Ordinal);
        Assert.Contains("Isthesealdry?", text, StringComparison.Ordinal);
        Assert.Contains(OneIsOpen, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARepeatedEventMakesOneDocument()
    {
        var work = await ClosedAsync();
        await DeliverAsync();
        var before = Assert.Single(await OfWorkAsync(Admin, work, _ => true));
        var text = await PrintAsync(Admin, IdOf(before));

        await RepeatAsync();
        Assert.Equal(before.GetRawText(), Assert.Single(await OfWorkAsync(Admin, work, _ => true)).GetRawText());

        // The worker stopped after it had stored the file and before it could say so.
        await Organization.ExecuteAsync(
            "UPDATE org.compliance_documents SET size = NULL, stored_at = NULL WHERE tenant_id = $1", Organization.Id);
        await RepeatAsync();

        Assert.Equal(IdOf(before), IdOf(Assert.Single(await OfWorkAsync(Admin, work, IsStored))));
        Assert.Equal(text, await PrintAsync(Admin, IdOf(before)));
    }

    [Fact]
    public async Task ReopenedWorkKeepsItsFirstDocument()
    {
        var work = await ClosedAsync();
        await DeliverAsync();
        var first = IdOf(Assert.Single(await OfWorkAsync(Admin, work, _ => true)));
        var before = await PrintAsync(Admin, first);

        await ActAsync(Admin, work, "reopen", version => new { version, reason = "It leaks again." });
        await ActAsync(Technician.Client, work, "start");
        await FinishAsync(work, "Another ring.");
        await DeliverAsync();

        var documents = await OfWorkAsync(Admin, work, IsStored);
        Assert.Equal([2, 1], documents.Select(row => row.GetProperty("number").GetInt32()));
        Assert.Equal(first, documents[0].GetProperty("previousId").GetGuid());
        Assert.Equal(first, IdOf(documents[1]));
        Assert.Equal(before, await PrintAsync(Admin, first));
        var after = await PrintAsync(Admin, IdOf(documents[0]));
        Assert.Contains("Anotherring.", after, StringComparison.Ordinal);
        Assert.Contains($"Followsrecord{first}", after, StringComparison.Ordinal);
        Assert.DoesNotContain("Anotherring.", before, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFaultOfTheStoreDoesNotLoseTheClosing()
    {
        var work = await ClosedAsync();
        await DeliverAsync(StorageFixture.Unreachable);

        Assert.Equal("Closed", TextOf(await WorkAsync(work), "status"));
        var waiting = Assert.Single(await OfWorkAsync(Admin, work, _ => true));
        var address = $"{Documents}/{IdOf(waiting)}";
        Assert.False(IsStored(waiting));
        Assert.False(waiting.GetProperty("canRetry").GetBoolean());
        Assert.Equal(NotReady, (await Admin.GetAsync(address)).Refusal);
        Assert.Equal(NothingToRepeat, (await Admin.PostAsync($"{address}/retry", new { })).Refusal);

        for (var step = 0; step < StepsOfAllAttempts; step++)
        {
            await PassAsync(Step);
            await DeliverAsync(StorageFixture.Unreachable);
        }

        // The worker has given up, so a store that works again changes nothing by itself.
        await DeliverAsync();
        Assert.True(Assert.Single(await OfWorkAsync(Admin, work, _ => true)).GetProperty("canRetry").GetBoolean());
        Assert.False(
            Assert.Single(await OfWorkAsync(Technician.Client, work, _ => true)).GetProperty("canRetry").GetBoolean());
        Assert.Equal(Forbidden, (await Technician.Client.PostAsync($"{address}/retry", new { })).Refusal);

        Assert.Equal(HttpStatusCode.NoContent, (await Admin.PostAsync($"{address}/retry", new { })).Status);
        Assert.Equal(NothingToRepeat, (await Admin.PostAsync($"{address}/retry", new { })).Refusal);
        await DeliverAsync();

        Assert.Single(await OfWorkAsync(Admin, work, IsStored));
        Assert.Contains("Newseal.", await PrintAsync(Admin, IdOf(waiting)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheHandInOfAnInspectionShowsTheOpenFinding()
    {
        var (inspection, finding) = await CriticalFindingAsync();
        await AssignFindingAsync(finding, Technician.Member);
        await DeliverAsync();

        var document = Assert.Single(await OfInspectionAsync(Technician.Client, inspection));
        var text = await PrintAsync(Technician.Client, IdOf(document));
        Assert.Contains("Recordofahanded-ininspection", text, StringComparison.Ordinal);
        Assert.Contains(OneIsOpen, text, StringComparison.Ordinal);
        Assert.Contains("Nonconforming", text, StringComparison.Ordinal);

        // It says what was known at the hand-in, before somebody became responsible.
        Assert.DoesNotContain("Responsible", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDocumentOfCorrectiveWorkHasTheDecisionsBefore()
    {
        var (_, finding) = await CriticalFindingAsync();
        await AssignFindingAsync(finding, Technician.Member);
        var work = OrderOf(await CreateOrderAsync(Admin, finding))!.Value;
        await ActAsync(Technician.Client, work, "start");
        await ActAsync(Technician.Client, work, "submit", version => new { version, solution = "New seal." });
        await CorrectAsync(Technician.Client, finding, "Glued it.");
        await VerifyAsync(Planner.Client, finding, passed: false);
        await ActAsync(Admin, work, "close");
        await DeliverAsync();

        var text = await PrintAsync(Admin, IdOf(Assert.Single(await OfWorkAsync(Admin, work, IsStored))));

        Assert.Contains(OneIsOpen, text, StringComparison.Ordinal);
        Assert.Contains("Responsible", text, StringComparison.Ordinal);
        Assert.Contains("Thesealwasold.", text, StringComparison.Ordinal);
        Assert.Contains("Gluedit.", text, StringComparison.Ordinal);
        Assert.Contains("Failed·Lookedatit.", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("emergency")]
    [InlineData("service_request")]
    public async Task WorkThatIsNoMaintenanceGetsNone(string kind)
    {
        var type = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = $2", Organization.Id, kind))!;
        var work = await SaveWorkAsync(("workTypeId", type), ("assignment", new { assigneeId = Technician.Member }));
        await ActAsync(Technician.Client, work, "start");
        await FinishAsync(work, "New seal.");

        Assert.Empty(await OfWorkAsync(Admin, work, _ => true));
    }

    [Fact]
    public async Task TheRightsAreAskedForEachTime()
    {
        var (inspection, _) = await CriticalFindingAsync();
        await DeliverAsync();
        var list = $"{Documents}?inspectionId={inspection}";
        var address = $"{Documents}/{IdOf(Assert.Single(await OfInspectionAsync(Admin, inspection)))}";
        var colleague = await SignInAsync("colleague", Role.Technician);
        var requester = await SignInAsync("ask", Role.Requester);

        Assert.Equal(HttpStatusCode.NotFound, (await colleague.Client.GetAsync(address)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.Client.GetAsync(list)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.Client.GetAsync(address)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.Client.GetAsync(list)).Status);
        Assert.NotEmpty(await Planner.Client.ReadBytesAsync(address));

        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = 'Technician' WHERE tenant_id = $1 AND membership_id = $2",
            Organization.Id, Planner.Member);

        Assert.Equal(HttpStatusCode.NotFound, (await Planner.Client.GetAsync(address)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Planner.Client.PostAsync($"{address}/retry", new { })).Status);
    }

    [Fact]
    public async Task AFindingThatAPersonMayNotSeeKeepsTheDocumentClosed()
    {
        var work = await CreateWorkAsync(Technician.Member);
        await ActAsync(Technician.Client, work, "start");
        await WriteFindingAsync(Technician.Client, work, "It drips.");
        await FinishAsync(work, "New seal.");
        await DeliverAsync();
        var first = Assert.Single(await OfWorkAsync(Technician.Client, work, _ => true));
        Assert.True(CanOpen(first));
        Assert.Contains("Itdrips.", await PrintAsync(Technician.Client, IdOf(first)), StringComparison.Ordinal);

        await ActAsync(Admin, work, "reopen", version => new { version, reason = "It leaks again." });
        await ActAsync(Technician.Client, work, "start");
        var hidden = await WriteFindingAsync(Planner.Client, work, "Wrong part ordered.");
        Assert.Equal(HttpStatusCode.NotFound, (await Technician.Client.GetAsync($"findings/{hidden}")).Status);
        await FinishAsync(work, "Another ring.");
        await DeliverAsync();

        // The one before names only what the technician sees, so it stays open to them.
        var documents = await OfWorkAsync(Technician.Client, work, _ => true);
        Assert.Equal([false, true], documents.Select(CanOpen));
        var address = $"{Documents}/{IdOf(documents[0])}";
        var refusal = await Technician.Client.GetAsync(address);
        Assert.Equal(HiddenContent, refusal.Refusal);
        Assert.DoesNotContain("Wrong part", refusal.Body.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(hidden.ToString(), refusal.Body.GetRawText(), StringComparison.Ordinal);
        Assert.All(await OfWorkAsync(Planner.Client, work, _ => true), row => Assert.True(CanOpen(row)));
        Assert.Contains(
            "Wrongpartordered.", await PrintAsync(Planner.Client, IdOf(documents[0])), StringComparison.Ordinal);

        // The rights of now count, and not those of the approval.
        await AssignFindingAsync(hidden, Technician.Member);
        Assert.All(await OfWorkAsync(Technician.Client, work, _ => true), row => Assert.True(CanOpen(row)));
        Assert.NotEmpty(await Technician.Client.ReadBytesAsync(address));
    }

    /// <summary>Work in the queue of a team is seen by its members, and the forms that somebody filled before are not.</summary>
    [Fact]
    public async Task AFindingOfSensitiveWorkKeepsTheDocumentClosedForPlannersToo()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var category = await CategoryAsync();
        var origin = await SaveWorkAsync(
            ("categoryId", category), ("assignment", new { assigneeId = Technician.Member }));
        var finding = await WriteFindingAsync(Admin, origin, "The safe stands open.");
        await AssignFindingAsync(finding, Technician.Member);
        var work = OrderOf(await CreateOrderAsync(Admin, finding))!.Value;
        await ActAsync(Technician.Client, work, "start");
        await FinishAsync(work, "New lock.");
        await DeliverAsync();
        var address = $"{Documents}/{IdOf(Assert.Single(await OfWorkAsync(Admin, work, CanOpen)))}";
        // The corrective work itself is moved out of the category. What its record says about the finding is not.
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = NULL WHERE id = $1", work);

        await HideAsync(category, handler);

        foreach (var person in new[] { Admin, Planner.Client })
        {
            Assert.False(CanOpen(Assert.Single(await OfWorkAsync(person, work, _ => true))));
            Assert.Equal(HiddenContent, (await person.GetAsync(address)).Refusal);
        }

        Assert.True(CanOpen(Assert.Single(await OfWorkAsync(handler.Client, work, _ => true))));
        Assert.NotEmpty(await handler.Client.ReadBytesAsync(address));
    }

    [Fact]
    public async Task AFormThatAPersonMayNotSeeKeepsTheDocumentClosed()
    {
        var work = await StartedWorkAsync(await TwoQuestionsAsync());
        var form = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        await HandInAsync(form);
        await FinishAsync(work, "New seal.");
        await DeliverAsync();
        var mate = await SignInAsync("mate", Role.Technician);
        await ActAsync(Admin, work, "reopen", version => new { version, reason = "It leaks again." });
        await AssignAsync(work, assignee: null, await CreateTeamAsync(mate.Member));

        // The finding of the form would keep it closed too, and here only the form shall do that.
        await Organization.ExecuteAsync(
            "UPDATE org.compliance_documents SET finding_ids = '{}' WHERE tenant_id = $1", Organization.Id);

        Assert.Equal(HttpStatusCode.NotFound, (await mate.Client.GetAsync($"inspections/{form}")).Status);
        var document = Assert.Single(await OfWorkAsync(mate.Client, work, _ => true));
        var address = $"{Documents}/{IdOf(document)}";
        Assert.False(CanOpen(document));
        Assert.Equal(HiddenContent, (await mate.Client.GetAsync(address)).Refusal);
        Assert.True(CanOpen(Assert.Single(await OfWorkAsync(Planner.Client, work, _ => true))));
        Assert.Contains("Isthesealdry?", await PrintAsync(Planner.Client, IdOf(document)), StringComparison.Ordinal);
    }

    /// <summary>
    /// Whoever sees an inspection sees its findings, so only one that is not found can be hidden there.
    /// </summary>
    [Fact]
    public async Task AFindingThatIsNotFoundKeepsTheDocumentOfAnInspectionClosed()
    {
        var (inspection, _) = await CriticalFindingAsync();
        await DeliverAsync();
        var document = Assert.Single(await OfInspectionAsync(Technician.Client, inspection));
        var address = $"{Documents}/{IdOf(document)}";
        Assert.True(CanOpen(document));
        Assert.NotEmpty(await Technician.Client.ReadBytesAsync(address));

        await Organization.ExecuteAsync(
            "UPDATE org.compliance_documents SET finding_ids = finding_ids || gen_random_uuid() WHERE tenant_id = $1",
            Organization.Id);

        Assert.False(CanOpen(Assert.Single(await OfInspectionAsync(Technician.Client, inspection))));
        Assert.Equal(HiddenContent, (await Technician.Client.GetAsync(address)).Refusal);
        Assert.True(CanOpen(Assert.Single(await OfInspectionAsync(Planner.Client, inspection))));
        Assert.NotEmpty(await Planner.Client.ReadBytesAsync(address));
    }

    [Fact]
    public async Task AListIsAboutOneRecord()
    {
        var both = $"{Documents}?inspectionId={Guid.CreateVersion7()}&workOrderId={Guid.CreateVersion7()}";

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await Admin.GetAsync(Documents)).Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await Admin.GetAsync(both)).Refusal);
    }

    private static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    private static bool CanOpen(JsonElement document) => document.GetProperty("canOpen").GetBoolean();

    private static bool IsStored(JsonElement document) =>
        document.GetProperty("storedAt").ValueKind != JsonValueKind.Null;

    private static async Task<IReadOnlyList<JsonElement>> OfWorkAsync(
        OrganizationClient person, Guid work, Func<JsonElement, bool> isWanted) =>
        [.. ItemsOf(await person.ReadAsync($"{Documents}?workOrderId={work}")).Where(isWanted)];

    private static async Task<IReadOnlyList<JsonElement>> OfInspectionAsync(OrganizationClient person, Guid inspection) =>
        ItemsOf(await person.ReadAsync($"{Documents}?inspectionId={inspection}"));

    /// <summary>Lines break where the page ends, so only the letters are compared.</summary>
    private static async Task<string> PrintAsync(OrganizationClient person, Guid id)
    {
        using var document = PdfDocument.Open(await person.ReadBytesAsync($"{Documents}/{id}"));
        var text = string.Concat(document.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
        return string.Concat(text.Where(letter => !char.IsWhiteSpace(letter)));
    }

    private static async Task<Guid> WriteFindingAsync(OrganizationClient person, Guid work, string title)
    {
        var created = await person.PostAsync("findings", new { title, severity = "High", workOrderId = work });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return created.Id;
    }

    /// <summary>Corrective work of the technician that the administrator closed.</summary>
    private async Task<Guid> ClosedAsync()
    {
        var work = await CreateWorkAsync(Technician.Member);
        await ActAsync(Technician.Client, work, "start");
        await FinishAsync(work, "New seal.");
        return work;
    }

    private async Task FinishAsync(Guid work, string solution)
    {
        await ActAsync(Technician.Client, work, "submit", version => new { version, solution });
        await ActAsync(Admin, work, "close");
    }

    /// <summary>Gives the same event to the worker once more.</summary>
    private async Task RepeatAsync()
    {
        await Organization.ExecuteAsync(
            "DELETE FROM platform.outbox_deliveries WHERE tenant_id = $1", Organization.Id);
        await Organization.ExecuteAsync(
            "UPDATE platform.outbox SET processed_at = NULL WHERE tenant_id = $1 AND type = $2", Organization.Id,
            RequestedEvent);
        await DeliverAsync();
    }

    private async Task DeliverAsync(IReadOnlyDictionary<string, string?>? store = null)
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(store ?? storage.Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing()
            .BuildServiceProvider(validateScopes: true);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }
}
