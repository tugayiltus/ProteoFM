using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization with a planner, a technician and the means to promise times and to run the worker.</summary>
public abstract class SlaTestBase(DatabaseFixture database) : IAsyncLifetime
{
    protected DatabaseFixture Database { get; } = database;

    private const int MinutesOfDay = 24 * 60;

    /// <summary>The database keeps microseconds, the clock is finer.</summary>
    private static readonly TimeSpan Rounding = TimeSpan.FromMilliseconds(1);

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    protected virtual IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>();

    protected ApiHost Api { get; private set; } = null!;

    protected TestOrganization Organization { get; private set; } = null!;

    protected OrganizationClient Admin { get; set; } = null!;

    protected OrganizationClient Technician { get; private set; } = null!;

    protected Guid Member { get; private set; }

    protected Guid WorkType { get; private set; }

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected DateTimeOffset Now => Api.Clock.GetUtcNow();

    public virtual async ValueTask InitializeAsync()
    {
        Api = new ApiHost(Database, keys) { Settings = Settings };
        Organization = await TestOrganization.CreateAsync(Database);
        Admin = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        WorkType = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", Organization.Id))!;
        var email = $"tech@{Organization.Slug}.test";
        await Organization.AddMemberAsync(email, Role.Technician);
        Technician = new OrganizationClient(await Api.SignInAsync(Organization, email), Organization);
        Member = await Admin.MemberAsync(email);
    }

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        await Api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    protected static (HttpStatusCode, string?) Of(Answer answer) =>
        (answer.Status, answer.Body.GetProperty("code").GetString());

    protected static void Same(DateTimeOffset expected, JsonElement actual) => Same(expected, actual.GetDateTimeOffset());

    protected static void Same(DateTimeOffset expected, DateTimeOffset actual) => Assert.Equal(expected, actual, Rounding);

    protected static object Calendar(int? gap)
    {
        var periods = gap is { } start
            ? new[] { (From: 0, To: start), (From: start + 60, To: MinutesOfDay) }.Where(row => row.From < row.To)
            : [(From: 0, To: MinutesOfDay)];
        return new
        {
            name = "Always",
            timeZone = "UTC",
            hours = Enum.GetNames<DayOfWeek>().SelectMany(
                day => periods.Select(row => new { day, fromMinute = row.From, toMinute = row.To })),
            holidays = Array.Empty<string>(),
        };
    }

    protected static object Policy(Guid calendar, Guid? facilityId, int resolution, int? version = null) => new
    {
        version,
        facilityId,
        calendarSeriesId = calendar,
        targets = new[]
        {
            new { priority = "Medium", responseMinutes = Math.Min(60, resolution), resolutionMinutes = resolution },
            new { priority = "High", responseMinutes = 30, resolutionMinutes = 120 },
        },
        pausingReasons = new[] { "Parts" },
    };

    /// <returns>The calendar of the policy.</returns>
    protected async Task<Guid> PublishAsync(
        Guid? calendar = null, Guid? facilityId = null, int resolution = 240, int? gap = null)
    {
        if (calendar is null)
        {
            calendar = (await Admin.PostAsync("sla/calendars", Calendar(gap))).Id;
            Assert.Equal(
                HttpStatusCode.OK, (await Admin.PostAsync($"sla/calendars/{calendar}/publish", new { version = 1 })).Status);
        }

        var policy = await Admin.PostAsync("sla/policies", Policy(calendar.Value, facilityId, resolution));
        Assert.Equal(HttpStatusCode.Created, policy.Status);
        Assert.Equal(
            HttpStatusCode.OK, (await Admin.PostAsync($"sla/policies/{policy.Id}/publish", new { version = 1 })).Status);
        return calendar.Value;
    }

    protected async Task DeliverAsync(Guid id)
    {
        await MoveAsync(Technician, id, "start", version => new { version });
        Assert.Equal(
            HttpStatusCode.OK,
            (await MoveAsync(Technician, id, "submit", version => new { version, solution = "New seal." })).Status);
    }

    protected async Task<Answer> MoveAsync(OrganizationClient person, Guid id, string step, Func<int, object> body)
    {
        var version = (int)(await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", id))!;
        return step == "assignment"
            ? await person.PutAsync($"work-orders/{id}/{step}", body(version))
            : await person.PostAsync($"work-orders/{id}/{step}", body(version));
    }

    protected async Task UpdateAsync(Guid id, string priority, DateTimeOffset? dueAt)
    {
        var version = (await ReadAsync(id)).GetProperty("version").GetInt32();
        var changed = await Admin.PutAsync($"work-orders/{id}", new
        {
            version,
            workTypeId = WorkType,
            priority,
            title = "Pump",
            description = "What has to be done.",
            dueAt,
        });
        Assert.Equal(HttpStatusCode.OK, changed.Status);
    }

    protected Task<JsonElement> ReadAsync(Guid id) => Admin.ReadAsync($"work-orders/{id}");

    protected async Task<Guid> CreateAsync(Guid? assigneeId = null)
    {
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump",
            description = "What has to be done.",
            assignment = new { assigneeId },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    protected async Task SweepAsync()
    {
        var lines = await SweepAsync(worker => worker.GetRequiredService<DueSweep>().RunAsync(Token));
        var failures = lines.Where(line => line.Contains("could not be handled", StringComparison.Ordinal)).ToList();
        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    /// <summary>Runs one kind of due records.</summary>
    /// <returns>What the worker logged.</returns>
    protected async Task<IReadOnlyCollection<string>> SweepAsync(Func<IServiceProvider, Task> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .AddOutboxProcessing()
            .BuildServiceProvider(validateScopes: true);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await run(worker);
        return logs.Lines;
    }
}
