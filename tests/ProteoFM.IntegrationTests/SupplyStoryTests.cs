using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.Translations;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// One work that lacks a part, from the request to buy it to the closed work and the planned report about it, by the people who
/// do it. The same amounts stand wherever somebody looks, and nowhere twice. Runs alone, because the worker takes the events,
/// the stock and the planned reports of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class SupplyStoryTests(DatabaseFixture database, MailFixture mail, StorageFixture storage)
    : AnnualBudgetTestBase(database), IClassFixture<MailFixture>, IClassFixture<StorageFixture>
{
    private const string Schedules = "report-schedules";
    private const string Runs = "report-runs";
    private const string PurchaseRequests = "purchase-requests";
    private const string TranslationHost = "translate.example.test";
    private const string TurkishTitle = "Filtreleri değiştir";
    private const string Question = "The last filters lie at gate 2.";

    private static readonly string[] English = ["en"];
    private static readonly string[] NamesOfMoney = ["unitCost", "amount", "amounts", "packPrice", "purchasePrice"];

    private readonly FakeTranslationProvider provider = new();
    private Person chief = null!;
    private Person reader = null!;

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(storage.Settings) { ["Federation:ApprovedHosts:30"] = TranslationHost };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await KeepYearAsync(1);
        chief = await SignInAsync("chief", Role.FacilityAdmin);
        reader = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(
            reader, "Reader", "ViewReports", "ViewWorkOrders", "ViewStock", "ViewAssets", "ViewVendors");

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync("UPDATE org.stock_balances SET check_due_at = NULL WHERE check_due_at IS NOT NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.report_schedules SET state = 'Stopped', next_run_at = NULL WHERE next_run_at IS NOT NULL");
        await Organization.ExecuteAsync("UPDATE org.report_runs SET next_try_at = NULL WHERE next_try_at IS NOT NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'UTC' WHERE id = $1", Organization.FacilityId);
    }

    [Fact]
    public async Task AShortPartIsBoughtUsedAndCountedOnceInEveryPlace()
    {
        var story = await TellAsync();
        await AssertFiguresAsync(story);

        var run = await PassTheNightAsync(story);
        await AssertFiguresAsync(story);
        await AssertDeliveredOnceAsync(run, story);
        var told = await ToldAsync();

        await RepeatEverythingAsync(story);

        await AssertFiguresAsync(story);
        await AssertDeliveredOnceAsync(run, story);
        Assert.Equal(told, await ToldAsync());
        Assert.Equal(2, ItemsOf(await chief.Client.ReadAsync($"conversations/{story.Conversation}/messages")).Count);
        Assert.Single(ItemsOf(await Admin.ReadAsync(PurchaseRequests)));
    }

    [Fact]
    public async Task WhoMayNotSeeCostsFindsNoAmountOnAnyWay()
    {
        var story = await TellAsync();
        var run = await PassTheNightAsync(story);

        foreach (var (person, member) in new[] { (Technician, Member), (reader.Client, reader.Member) })
        {
            // Whoever does not plan work sees only their own.
            await Organization.ExecuteAsync(
                "UPDATE org.work_orders SET assignee_id = $2 WHERE id = $1", story.Work, member);
            foreach (var path in new[]
            {
                Costs, $"{Costs}/summary?workOrderId={story.Work}", $"{Costs}/export?format=Csv", Rates, Budgets, AnnualBudgets,
                $"{AnnualBudgets}/{story.Budget}/figures", $"{AnnualBudgets}/{story.Budget}/commitments",
                $"purchase-orders/{story.Order}", $"report-catalogue/R42?{PeriodOf(story)}",
                $"report-catalogue/R44?assetId={Machine}", $"{Runs}/{run}/file?language=en",
            })
            {
                var answer = await person.GetAsync(path);
                Assert.True(
                    answer.Status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"{path}: {answer.Status} {answer.Body}");
            }

            // These ways are open to them, and to the administrator they show amounts.
            foreach (var path in new[] { "stock", "stock/movements", $"parts/{Filter}", $"work-orders/{story.Work}/parts" })
            {
                AssertNoMoney(path, await person.ReadAsync(path));
                Assert.True(HasMoney(await Admin.ReadAsync(path)), path);
            }
        }

        foreach (var view in new[] { "V07", "A21" })
        {
            var sheet = await reader.Client.OperationAsync(view, $"&{PeriodOf(story)}");
            Assert.Equal((view, 13m), (view, Assert.Single(sheet.Rows).Value("Used")));
            AssertNoMoney(view, sheet.View);
            Assert.True(HasMoney((await Admin.OperationAsync(view, $"&{PeriodOf(story)}")).View), view);
        }

        Assert.Equal(13, (await reader.Client.ReportAsync("R37", $"&{PeriodOf(story)}")).Value);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "report_schedule.recipient_without_right"),
            (await Admin.PostAsync(Schedules, PlanOf(reader))).Refusal);
    }

    [Fact]
    public async Task AnotherOrganizationSeesNothingOfTheStory()
    {
        var story = await TellAsync();
        var run = await PassTheNightAsync(story);
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        foreach (var path in new[]
        {
            $"work-orders/{story.Work}", $"work-orders/{story.Work}/parts", $"assets/{Machine}", $"parts/{Filter}",
            $"purchase-orders/{story.Order}", $"{AnnualBudgets}/{story.Budget}/figures",
            $"conversations/{story.Conversation}/messages", $"{Runs}/{run}/file?language=en",
        })
        {
            Assert.Equal((path, NotFound), (path, (await stranger.GetAsync(path)).Refusal));
        }

        foreach (var path in new[]
        {
            "stock", "stock/movements", "stock/reservations", PurchaseRequests, "purchase-orders", Costs, AnnualBudgets,
            "conversations", Schedules, Runs,
        })
        {
            Assert.Equal((path, 0), (path, ItemsOf(await stranger.ReadAsync(path)).Count));
        }

        Assert.Empty(await ReadInEnglishAsync(stranger, story.Work));
        foreach (var view in new[] { "V07", "A21" })
        {
            Assert.Empty((await stranger.OperationAsync(view, $"&{PeriodOf(story)}")).Rows);
        }

        foreach (var report in new[] { "R37", "R42" })
        {
            Assert.Empty((await stranger.ReportAsync(report, $"&{PeriodOf(story)}")).Rows);
        }
    }

    /// <summary>From the missing part to the closed work, all on one day.</summary>
    private async Task<Story> TellAsync()
    {
        var day = Today;
        await AddRateAsync(300);
        var budget = await ApproveNewAsync(LineOf(10_000), LineOf(1000, "Labour"), LineOf(1000, "OutsideService"));
        await TurnTranslationsOnAsync();
        var schedule = (await SucceedAsync(Admin.PostAsync(Schedules, PlanOf(chief)), HttpStatusCode.Created)).Body;

        var work = await StartWorkAsync(Machine, new { title = TurkishTitle, description = "On dört filtre." });
        await AssertTranslatedAsync(work);
        var order = await BuyWhatIsMissingAsync(work);
        var conversation = await TalkAsync(work);

        await ReturnAsync(await IssueAsync(work, 14), 1);
        await AddTimeAsync(work);
        var firm = await AddVendorAsync("Omega");
        await SucceedAsync(
            TryCostAsync(900, new { kind = "OutsideService", workOrderId = work, vendorId = firm }, chief.Client),
            HttpStatusCode.Created);
        await ActAsync(Technician, work, "submit", version => new { version, solution = "Thirteen new filters." });
        await ActAsync(chief.Client, work, "close");
        await WorkAsync();
        return new Story(
            day, work, order, budget, conversation, schedule.GetProperty("id").GetGuid(),
            schedule.GetProperty("nextRunAt").GetDateTimeOffset());
    }

    /// <summary>
    /// Fourteen filters are needed and ten are there. The technician asks for the others once, another person approves the
    /// order, and it comes in two parts.
    /// </summary>
    private async Task<Guid> BuyWhatIsMissingAsync(Guid work)
    {
        await SucceedAsync(Admin.PutAsync($"work-orders/{work}/parts/{Filter}", new { quantity = 14, version = 0 }));
        Assert.Equal((14m, 10m, 0m, 4m), await NeedAsync(work));
        var wanted = new { facilityId = Organization.FacilityId, partId = Filter, quantity = 4, workOrderId = work };
        var request = (await SucceedAsync(Technician.PostAsync(PurchaseRequests, wanted), HttpStatusCode.Created)).Id;
        Assert.Equal((14m, 10m, 4m, 0m), await NeedAsync(work));
        Assert.Equal(Refused("purchase.already_requested"), (await Technician.PostAsync(PurchaseRequests, wanted)).Refusal);

        var order = await OrderAsync(4, 500, request: request);
        Assert.Equal("Ordered", TextOf(Assert.Single(ItemsOf(await Admin.ReadAsync(PurchaseRequests))), "state"));
        await ReceiveAsync(order, 1);
        Assert.Equal((14m, 11m, 3m, 0m), await NeedAsync(work));
        await ReceiveAsync(order, 3);
        Assert.Equal((14m, 14m, 0m, 0m), await NeedAsync(work));
        return order;
    }

    private async Task<(decimal Needed, decimal Covered, decimal Requested, decimal Missing)> NeedAsync(Guid work)
    {
        var need = Assert.Single((await Technician.ReadAsync($"work-orders/{work}/purchase-needs")).EnumerateArray());
        return (NumberOf(need, "needed"), NumberOf(need, "covered"), NumberOf(need, "requested"), NumberOf(need, "missing"));
    }

    private async Task<Guid> TalkAsync(Guid work)
    {
        var conversation = (await SucceedAsync(Technician.PostAsync("conversations", new { personId = chief.Member }))).Id;
        foreach (var (person, text) in new[] { (Technician, "Where are the filters?"), (chief.Client, Question) })
        {
            await SucceedAsync(
                person.PostAsync(
                    $"conversations/{conversation}/messages", new { text, workOrderId = work }, Guid.NewGuid().ToString()),
                HttpStatusCode.Created);
        }

        var last = ItemsOf(await Technician.ReadAsync($"conversations/{conversation}/messages"))
            .Single(row => TextOf(row, "text") == Question);
        Assert.Equal(work, last.GetProperty("work").GetProperty("id").GetGuid());
        return conversation;
    }

    private async Task TurnTranslationsOnAsync()
    {
        const string Path = "settings/translations";
        await SucceedAsync(Admin.PutAsync(Path, new
        {
            isOn = true,
            sourceLanguage = "tr",
            targetLanguages = English,
            provider = "LibreTranslate",
            address = $"https://{TranslationHost}",
            needsReview = false,
            sendsSensitive = false,
            version = (await Admin.ReadAsync(Path)).GetProperty("version").GetInt32(),
        }));
    }

    /// <summary>The chief reads the work in English. Its own text stays as it was written, and the other one is named a machine's.</summary>
    private async Task AssertTranslatedAsync(Guid work)
    {
        await ReadInEnglishAsync(chief.Client, work);
        await WorkAsync();

        var read = Assert.Single(await ReadInEnglishAsync(chief.Client, work));
        Assert.Equal(("Machine", "tr", "en"), (TextOf(read, "state"), TextOf(read, "sourceLanguage"), TextOf(read, "language")));
        Assert.Equal(TurkishTitle, TextOf(read.GetProperty("original"), "title"));
        Assert.Equal($"In English: {TurkishTitle}", TextOf(read.GetProperty("texts"), "title"));
        Assert.Equal(TurkishTitle, TextOf(await chief.Client.ReadAsync($"work-orders/{work}"), "title"));
    }

    private static async Task<IReadOnlyList<JsonElement>> ReadInEnglishAsync(OrganizationClient person, Guid work) =>
    [
        .. (await SucceedAsync(person.PostAsync(
            "translations/read", new { items = new[] { new { kind = "Work", id = work } }, language = "en" }))).Body
        .EnumerateArray(),
    ];

    /// <summary>
    /// Thirteen filters for 500, two hours for 300 and an invoice of 900 are 8000. The filter that was given back came with the
    /// order, so 500 of the order are still bound.
    /// </summary>
    private async Task AssertFiguresAsync(Story story)
    {
        var shelf = Assert.Single(ItemsOf(await Admin.ReadAsync("stock")), row => row.GetProperty("partId").GetGuid() == Filter);
        Assert.Equal((1m, 0m), (NumberOf(shelf, "onHand"), NumberOf(shelf, "reserved")));
        Assert.Equal(2, ItemsOf(await Admin.ReadAsync($"stock/movements?workOrderId={story.Work}")).Count);

        foreach (var place in new[] { $"workOrderId={story.Work}", $"assetId={Machine}", $"departmentId={Department}" })
        {
            Assert.Equal((place, (600m, 6500m, 900m, 0m, 8000m)), (place, await SumAsync(chief.Client, $"?{place}")));
        }

        var figures = await FiguresAsync(Admin, story.Budget);
        Assert.Equal((12_000m, 8000m, 500m, 3500m), FigureOf(figures.GetProperty("total")));
        Assert.Equal((10_000m, 6500m, 500m, 3000m), FigureOf(KindOf(figures, "Part")));

        var bought = Assert.Single((await chief.Client.OperationAsync("V07", $"&{PeriodOf(story)}")).Rows);
        Assert.Equal(("Alpha", 4m, 13m), (bought.Text("Vendor"), bought.Value("Received"), bought.Value("Used")));
        Assert.Equal((500m, 2000m), (AmountOf(bought, "UnitPrice"), AmountOf(bought, "PaidAmount")));
        var used = Assert.Single((await chief.Client.OperationAsync("A21", $"&{PeriodOf(story)}")).Rows);
        Assert.Equal((1m, 13m, 6500m), (used.Value("Uses"), used.Value("Used"), AmountOf(used, "CostPerUse")));

        Assert.Equal(13, (await chief.Client.ReportAsync("R37", $"&{PeriodOf(story)}")).Value);
        var perWork = await chief.Client.ReportAsync("R42", $"&{PeriodOf(story)}");
        Assert.Equal((8000m, Lira), (perWork.Value!.Value, perWork.Unit));
        Assert.False(perWork.Body.GetProperty("isPartial").GetBoolean());
        Assert.Equal([TurkishTitle], perWork.Titles);
        Assert.Equal(8000, (await chief.Client.ReportAsync("R44", $"&assetId={Machine}")).Value);
    }

    /// <summary>Goes to the hour of the planned report about the day of the story, and returns its delivery.</summary>
    private async Task<Guid> PassTheNightAsync(Story story)
    {
        await GoToAsync(story.NextRunAt);
        chief = await AgainAsync(chief);
        reader = await AgainAsync(reader);
        await WorkAsync();
        return Assert.Single(ItemsOf(await chief.Client.ReadAsync(Runs))).GetProperty("id").GetGuid();
    }

    /// <summary>Sessions do not last that long, so the person signs in again.</summary>
    private async Task<Person> AgainAsync(Person person) => person with
    {
        Client = new OrganizationClient(await Api.SignInAsync(Organization, person.Email), Organization),
    };

    private async Task AssertDeliveredOnceAsync(Guid run, Story story)
    {
        var delivered = Assert.Single(ItemsOf(await chief.Client.ReadAsync(Runs)));
        Assert.Equal((run, "Sent"), (delivered.GetProperty("id").GetGuid(), TextOf(delivered, "state")));
        Assert.Equal(Text(story.Day), TextOf(delivered, "periodFrom"));
        Assert.Single(
            await mail.ReadAsync(chief.Email),
            message => message.Text.Contains($"https://fm.example.test/reports/runs/{run}", StringComparison.Ordinal));

        var file = Encoding.UTF8.GetString(await chief.Client.ReadBytesAsync($"{Runs}/{run}/file?language=en"));
        var line = Assert.Single(file.Split('\n'), text => text.Contains(TurkishTitle, StringComparison.Ordinal));
        Assert.Contains("8000", line, StringComparison.Ordinal);
        Assert.Equal(NotFound, (await Admin.GetAsync($"{Runs}/{run}/file?language=en")).Refusal);
    }

    /// <summary>
    /// The worker stopped before it could write down what it had done: each event comes again, and so do the comparison of the
    /// stock and the hour of the planned report. A mail that is asked for again may be sent again, so those events stay done.
    /// </summary>
    private async Task RepeatEverythingAsync(Story story)
    {
        await Organization.ExecuteAsync("DELETE FROM platform.outbox_deliveries WHERE tenant_id = $1", Organization.Id);
        await Organization.ExecuteAsync(
            "UPDATE platform.outbox SET processed_at = NULL, available_at = occurred_at "
            + "WHERE tenant_id = $1 AND type NOT LIKE '%mail_requested'", Organization.Id);
        await Organization.ExecuteAsync(
            "UPDATE org.stock_balances SET check_due_at = $2 WHERE tenant_id = $1", Organization.Id, Api.Clock.GetUtcNow());
        await Organization.ExecuteAsync(
            "UPDATE org.report_schedules SET next_run_at = next_run_at - interval '1 day' WHERE id = $1", story.Schedule);
        var calls = provider.Calls.Count;

        await WorkAsync();
        await WorkAsync();

        Assert.Equal(calls, provider.Calls.Count);
    }

    /// <summary>The notices of the people of the story, by their own number.</summary>
    private async Task<IReadOnlyList<Guid>> ToldAsync()
    {
        var told = new List<Guid>();
        foreach (var person in new[] { Technician, chief.Client, Admin })
        {
            told.AddRange(ItemsOf(await person.ReadAsync("notifications?pageSize=100")).Select(row => row.GetProperty("id").GetGuid()));
        }

        Assert.NotEmpty(told);
        return [.. told.Order()];
    }

    /// <summary>
    /// Everything that the worker does for this story: it compares the stock, starts what is planned and delivers. The record of
    /// the closed work goes into the file store.
    /// </summary>
    private async Task WorkAsync()
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings)
                .AddInMemoryCollection(storage.Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .AddOutboxProcessing();
        services.RemoveAll<ITranslationProvider>().AddSingleton<ITranslationProvider>(provider);
        await using var worker = services.BuildServiceProvider(validateScopes: true);
        using var logs = new LogRecorder();
        logs.Listen(worker);

        await worker.GetRequiredService<StockSweep>().RunAsync(Token);
        await worker.GetRequiredService<ReportSweep>().RunAsync(Token);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }

        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be", StringComparison.Ordinal));
        Assert.Equal("", await Organization.ExecuteAsync(
            "SELECT coalesce(string_agg(DISTINCT type, ', '), '') FROM platform.outbox "
            + "WHERE tenant_id = $1 AND processed_at IS NULL", Organization.Id));
    }

    /// <summary>Every midnight the cost of each work of the day before.</summary>
    private object PlanOf(Person recipient) => new
    {
        name = "Cost of the day",
        reportId = "R42",
        facilityId = Organization.FacilityId,
        filter = new { },
        format = "Csv",
        frequency = "Daily",
        day = (int?)null,
        minute = 0,
        recipientIds = new[] { recipient.Member },
        validUntil = Text(Today.AddDays(30)),
        language = "en",
    };

    private static string PeriodOf(Story story) => $"from={Text(story.Day)}&to={Text(story.Day)}";

    private static decimal AmountOf(OperationSheetRow row, string column)
    {
        var amount = Assert.Single(row.Cells[column].GetProperty("amounts").EnumerateArray().ToList());
        Assert.Equal(Lira, TextOf(amount, "currency"));
        return NumberOf(amount, "amount");
    }

    private static void AssertNoMoney(string path, JsonElement answer) => Assert.False(HasMoney(answer), $"{path}: {answer}");

    /// <summary>Tells whether a field for money has a value anywhere in the answer.</summary>
    private static bool HasMoney(JsonElement answer) => answer.ValueKind switch
    {
        JsonValueKind.Array => answer.EnumerateArray().Any(HasMoney),
        JsonValueKind.Object => answer.EnumerateObject().Any(field =>
            (NamesOfMoney.Contains(field.Name) && IsFilled(field.Value)) || HasMoney(field.Value)),
        _ => false,
    };

    private static bool IsFilled(JsonElement value) =>
        value.ValueKind is JsonValueKind.Number || (value.ValueKind is JsonValueKind.Array && value.GetArrayLength() > 0);

    private sealed record Story(
        DateOnly Day, Guid Work, Guid Order, Guid Budget, Guid Conversation, Guid Schedule, DateTimeOffset NextRunAt);
}
