using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>How a person wants to see dates. It changes what they read and never what is stored.</summary>
public sealed class UserPreferenceTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private const string Path = "user-preferences";

    [Fact]
    public async Task EachPersonHasTheirOwnChoice()
    {
        var person = await SignInAsync("tech", Role.Technician);
        Assert.Equal(("Language", "Language"), await ReadAsync(person.Client));

        var saved = await person.Client.PutAsync(Path, new { dateFormat = "YearMonthDay", weekStart = "Sunday" });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        await person.Client.PutAsync(Path, new { dateFormat = "YearMonthDay", weekStart = "Saturday" });

        Assert.Equal(("YearMonthDay", "Saturday"), await ReadAsync(person.Client));
        Assert.Equal(("Language", "Language"), await ReadAsync(Admin));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.user_preferences WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task AnotherFirstDayLeavesTheDueTimeOfTheSite()
    {
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump",
            description = "What has to be done.",
            dueAt = Api.Clock.GetUtcNow().AddDays(2),
            assignment = new { },
        });
        var path = $"work-orders/{created.Id}";
        var before = await Admin.ReadAsync(path);

        await Admin.PutAsync(Path, new { dateFormat = "MonthDayYear", weekStart = "Sunday" });

        var after = await Admin.ReadAsync(path);
        Assert.Equal(TextOf(before, "dueAt"), TextOf(after, "dueAt"));
        Assert.Equal(TextOf(before, "timeZone"), TextOf(after, "timeZone"));
        Assert.Equal(before.GetProperty("version").GetInt32(), after.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task AnUnknownChoiceIsRefused()
    {
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await Admin.PutAsync(Path, new { dateFormat = "Roman", weekStart = "Monday" })).Status);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await Admin.PutAsync(Path, new { dateFormat = "Language", weekStart = 99 })).Status);
    }

    private static async Task<(string?, string?)> ReadAsync(OrganizationClient person)
    {
        var row = await person.ReadAsync(Path);
        return (TextOf(row, "dateFormat"), TextOf(row, "weekStart"));
    }
}
