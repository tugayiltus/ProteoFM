using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class CalendarTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) Published = (HttpStatusCode.Conflict, "calendar.published");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task ADraftIsChangedPublishedAndThenStaysAsItIs()
    {
        var created = await admin.PostAsync("sla/calendars", Draft("Office"));
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var id = created.Id;

        var changed = await admin.PutAsync($"sla/calendars/{id}", Draft("Workshop", version: 1));
        Assert.Equal("Workshop", changed.Body.GetProperty("name").GetString());
        var published = await admin.PostAsync($"sla/calendars/{id}/publish", new { version = 2 });
        Assert.Equal(JsonValueKind.String, published.Body.GetProperty("publishedAt").ValueKind);

        Assert.Equal(Published, (await admin.PutAsync($"sla/calendars/{id}", Draft("Other", version: 3))).Refusal);
        Assert.Equal(Published, (await admin.PostAsync($"sla/calendars/{id}/publish", new { version = 3 })).Refusal);
        Assert.Equal(Published, (await admin.DeleteAsync($"sla/calendars/{id}?version=3")).Refusal);
        var item = Assert.Single((await admin.ReadAsync("sla/calendars")).GetProperty("items").EnumerateArray());
        Assert.Equal("Workshop", item.GetProperty("name").GetString());
        Assert.Equal("Monday", item.GetProperty("hours")[0].GetProperty("day").GetString());
        Assert.Equal("2026-12-25", item.GetProperty("holidays")[0].GetString());
    }

    [Fact]
    public async Task TheDatabaseRefusesToTouchAPublishedVersion()
    {
        var id = (await admin.PostAsync("sla/calendars", Draft("Office"))).Id;
        await admin.PostAsync($"sla/calendars/{id}/publish", new { version = 1 });
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        tenant.Parameters.AddWithValue(organization.Id.ToString());
        await tenant.ExecuteNonQueryAsync(Token);
        await using var read = new NpgsqlCommand("SELECT count(*) FROM org.work_calendars", connection);
        await using var update = new NpgsqlCommand("UPDATE org.work_calendars SET name = 'X'", connection);
        await using var delete = new NpgsqlCommand("DELETE FROM org.work_calendars", connection);

        Assert.Equal(1L, await read.ExecuteScalarAsync(Token));
        Assert.Equal(0, await update.ExecuteNonQueryAsync(Token));
        Assert.Equal(0, await delete.ExecuteNonQueryAsync(Token));
    }

    [Fact]
    public async Task ANewVersionBeginsAsTheOnlyDraftAndCanBeDeleted()
    {
        var first = await admin.PostAsync("sla/calendars", Draft("Office"));
        var series = first.Body.GetProperty("seriesId").GetGuid();
        Assert.Equal(
            (HttpStatusCode.Conflict, "calendar.draft_exists"),
            (await admin.PostAsync("sla/calendars", Draft("Office", seriesId: series))).Refusal);
        await admin.PostAsync($"sla/calendars/{first.Id}/publish", new { version = 1 });

        var second = await admin.PostAsync("sla/calendars", Draft("Office", seriesId: series));

        Assert.Equal(2, second.Body.GetProperty("number").GetInt32());
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await admin.DeleteAsync($"sla/calendars/{second.Id}?version=9")).Refusal);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"sla/calendars/{second.Id}?version=1")).Status);
        Assert.Equal(1, (await admin.ReadAsync("sla/calendars")).GetProperty("total").GetInt32());
    }

    [Theory]
    [InlineData("[]", "calendar.no_hours")]
    [InlineData("""[{"day":"Monday","fromMinute":600,"toMinute":600}]""", "calendar.wrong_hours")]
    [InlineData("""[{"day":"Monday","fromMinute":0,"toMinute":1441}]""", "calendar.wrong_hours")]
    [InlineData("""[{"day":"Monday","fromMinute":-1,"toMinute":60}]""", "calendar.wrong_hours")]
    [InlineData(
        """[{"day":"Monday","fromMinute":500,"toMinute":700},{"day":"Monday","fromMinute":480,"toMinute":501}]""",
        "calendar.wrong_hours")]
    public async Task HoursThatCannotBeCountedAreRefused(string hours, string code)
    {
        var refused = await admin.PostAsync("sla/calendars", new
        {
            name = "Office",
            timeZone = "Europe/Berlin",
            hours = JsonSerializer.Deserialize<JsonElement>(hours),
            holidays = Array.Empty<string>(),
        });

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal(code, refused.Body.GetProperty("errors").GetProperty("hours")[0].GetString());
    }

    [Fact]
    public async Task OnlyAnOrganizationAdministratorAndOnlyTheOwnOrganizationReachesACalendar()
    {
        var id = (await admin.PostAsync("sla/calendars", Draft("Office"))).Id;
        var email = $"plan@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.FacilityAdmin);
        var facility = new OrganizationClient(await api.SignInAsync(organization, email), organization);
        var other = await TestOrganization.CreateAsync(database);
        var stranger = new OrganizationClient(await api.SignInAsync(other), other);

        Assert.Equal(HttpStatusCode.Forbidden, (await facility.GetAsync("sla/calendars")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await facility.PostAsync("sla/calendars", Draft("Mine"))).Status);
        Assert.Equal(0, (await stranger.ReadAsync("sla/calendars")).GetProperty("total").GetInt32());
        Assert.Equal(
            HttpStatusCode.NotFound, (await stranger.PostAsync($"sla/calendars/{id}/publish", new { version = 1 })).Status);
    }

    private static object Draft(string name, int? version = null, Guid? seriesId = null) => new
    {
        version,
        seriesId,
        name,
        timeZone = "Europe/Berlin",
        hours = new[]
        {
            new { day = "Tuesday", fromMinute = 480, toMinute = 1020 }, new { day = "Monday", fromMinute = 480, toMinute = 1020 },
        },
        holidays = new[] { "2026-12-25" },
    };
}
