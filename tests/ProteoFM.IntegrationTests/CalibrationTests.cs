using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Calibrations: the server compares, and a value outside opens one finding.</summary>
public sealed class CalibrationTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    private const string Calibrations = "calibrations";

    private static readonly (HttpStatusCode, string) Known = (HttpStatusCode.Conflict, "calibration.already_recorded");
    private static readonly (HttpStatusCode, string) NotAllowed = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Theory]
    [InlineData("10", "0.5", "10.5", true)]
    [InlineData("10", "0.5", "9.5", true)]
    [InlineData("10", "0.5", "10.500001", false)]
    [InlineData("10", "0.5", "9.499999", false)]
    [InlineData("-1", "0", "-1", true)]
    public async Task TheServerCompares(string reference, string tolerance, string measured, bool isWithin)
    {
        var created = await RecordAsync(Number(measured), Number(reference), Number(tolerance));

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal(isWithin, created.Body.GetProperty("isWithinTolerance").GetBoolean());
        Assert.Equal(
            isWithin ? JsonValueKind.Null : JsonValueKind.String, created.Body.GetProperty("findingId").ValueKind);
        Assert.Equal(isWithin ? 0 : 1, (await FindingsAsync()).Count);
    }

    [Fact]
    public async Task AValueOutsideOpensOneFindingAlsoWhenItIsRepeated()
    {
        var key = Guid.NewGuid().ToString();
        var at = Api.Clock.GetUtcNow();

        var created = await RecordAsync(12, at: at, key: key);
        var again = await RecordAsync(12, at: at, key: key);
        var other = await RecordAsync(12, at: at);

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        Assert.Equal(Known, other.Refusal);
        var finding = Assert.Single(await FindingsAsync());
        Assert.Equal(created.Body.GetProperty("findingId").GetGuid(), finding.GetProperty("id").GetGuid());
        var details = await Planner.ReadAsync($"findings/{created.Body.GetProperty("findingId").GetGuid()}");
        Assert.Equal("12 bar (10 ± 0.5 bar)", TextOf(details, "description"));
    }

    [Fact]
    public async Task TheSameMeasurementAtTheSameMomentOpensOneFinding()
    {
        var at = Api.Clock.GetUtcNow();

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RecordAsync(12, at: at)));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Created);
        Assert.Equal(3, answers.Count(answer => answer.Status == HttpStatusCode.Conflict && answer.Refusal == Known));
        Assert.Single(await FindingsAsync());
    }

    [Fact]
    public async Task EachAnswerSaysThatItIsNoGuarantee()
    {
        var created = await RecordAsync(10);
        var list = ItemsOf(await Planner.ReadAsync($"{Calibrations}?assetId={Pump}&isWithinTolerance=true"));

        foreach (var item in new[]
        {
            created.Body, await Planner.ReadAsync($"{Calibrations}/{created.Id}"), Assert.Single(list),
        })
        {
            Assert.Equal("compliance.no_guarantee", TextOf(item, "notice"));
        }

        Assert.Empty(ItemsOf(await Planner.ReadAsync($"{Calibrations}?assetId={Pump}&isWithinTolerance=false")));
    }

    [Fact]
    public async Task WrongValuesAreNamed()
    {
        var refused = await RecordAsync(10.1234567m, tolerance: -1, at: Api.Clock.GetUtcNow().AddMinutes(1));

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal("calibration.too_exact", CodeOf(refused, "measuredValue"));
        Assert.Equal("calibration.negative_tolerance", CodeOf(refused, "tolerance"));
        Assert.Equal("control.in_the_future", CodeOf(refused, "measuredAt"));
    }

    [Fact]
    public async Task OnlyPeopleWhoWorkThereRecordAMeasurement()
    {
        var other = await Admin.AddFacilityAsync("F-2");
        var elsewhere = await AddAssetAsync("P-2", other);
        var requester = await SignInAsync("asker", Modules.Identity.Role.Requester);

        Assert.Equal(HttpStatusCode.Created, (await RecordAsync(10, client: Technician)).Status);
        Assert.Equal(NotAllowed, (await RecordAsync(10, client: requester.Client)).Refusal);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "control.wrong_target"),
            (await RecordAsync(10, client: Technician, asset: elsewhere)).Refusal);
    }

    [Theory]
    [InlineData("UPDATE org.calibrations SET is_within_tolerance = true")]
    [InlineData("DELETE FROM org.calibrations")]
    [InlineData("UPDATE org.control_records SET outcome = 'Passed'")]
    [InlineData("DELETE FROM org.control_records")]
    public async Task NobodyChangesARecord(string sql)
    {
        await using var connection = new NpgsqlConnection(Database.ApiConnection);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    private static decimal Number(string text) =>
        decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private async Task<List<JsonElement>> FindingsAsync() => [.. ItemsOf(await Planner.ReadAsync("findings"))];

    private Task<Answer> RecordAsync(
        decimal measured, decimal reference = 10, decimal tolerance = 0.5m, DateTimeOffset? at = null, string? key = null,
        OrganizationClient? client = null, Guid? asset = null) =>
        (client ?? Technician).PostAsync(
            Calibrations,
            new
            {
                assetId = asset ?? Pump,
                name = "Pressure at the outlet",
                referenceValue = reference,
                tolerance,
                measuredValue = measured,
                unit = "bar",
                measuredAt = at ?? Api.Clock.GetUtcNow(),
            },
            key);
}
