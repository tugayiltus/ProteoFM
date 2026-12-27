using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Dangerous work does not begin through the portal of a vendor either, and the vendor learns nothing of the permit.</summary>
public sealed class VendorPermitTests(DatabaseFixture database) : VendorTestBase(database)
{
    private static readonly (HttpStatusCode, string) NeedsPermit = (HttpStatusCode.Conflict, "vendor_job.needs_permit");

    private PermitOffice office = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        office = new PermitOffice(Organization, Api.Clock);
    }

    [Fact]
    public async Task AVendorDoesNotBeginWorkThatNeedsAPermit()
    {
        var hired = await HireAsync("Alpha");
        var type = await office.ProtectAsync(Admin, WorkType);
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "PlanArrival", arrival: Api.Clock.GetUtcNow().AddHours(1)));

        var progress = await StepAsync(hired.Client, hired.Job, "ReportProgress", "We began.");
        var submit = await StepAsync(hired.Client, hired.Job, "Submit");

        Assert.Equal(NeedsPermit, progress.Refusal);
        Assert.Equal(NeedsPermit, submit.Refusal);
        Assert.DoesNotContain(type.ToString(), progress.Body.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hot_work", progress.Body.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Accepted", await StatusOfAsync(hired.Job));

        await office.RequireKindAsync(Admin, type);
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "ReportProgress", "We began."));
    }

    /// <summary>Work that is done can be handed in. What comes back begins again, and then it needs the permit.</summary>
    [Fact]
    public async Task ReturnedWorkOfAVendorDoesNotGoOnWithoutAPermit()
    {
        var hired = await HireAsync("Alpha");
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "ReportProgress", "We began."));
        await office.ProtectAsync(Admin, WorkType);
        Assert.Equal(NeedsPermit, (await StepAsync(hired.Client, hired.Job, "ReportProgress", "We go on.")).Refusal);
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Submit"));

        await SucceedAsync(ManageAsync(hired.Job, "return", "The valve still drips."));

        Assert.Equal("Accepted", await StatusOfAsync(hired.Job));
        Assert.Equal(NeedsPermit, (await StepAsync(hired.Client, hired.Job, "Submit")).Refusal);
    }

    /// <summary>The policies hold also for a query that forgets the vendor.</summary>
    [Fact]
    public async Task TheDatabaseHidesEveryPermitFromAVendor()
    {
        var hired = await HireAsync("Alpha");
        await office.ProtectAsync(Admin, WorkType);
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await EnterAsync(connection, vendor: null);
        Assert.Equal(1L, await CountAsync(connection, "work_permit_requirements"));

        await EnterAsync(connection, hired.Vendor);

        foreach (var table in new[]
        {
            "work_permit_types", "work_permit_type_versions", "work_permit_requirements", "work_permits", "work_permit_crew",
        })
        {
            Assert.Equal(0L, await CountAsync(connection, table));
        }

        await using var ask = new NpgsqlCommand("SELECT org.needs_work_permit($1)", connection)
        {
            Parameters = { new() { Value = hired.Work } },
        };
        Assert.Equal(true, await ask.ExecuteScalarAsync(Token));
    }

    private async Task<string?> StatusOfAsync(Guid job) => (string?)await Organization.ExecuteAsync(
        "SELECT status FROM org.vendor_jobs WHERE id = $1", job);

    private async Task EnterAsync(NpgsqlConnection connection, Guid? vendor)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.vendor_id', $2, true)", connection)
        {
            Parameters = { new() { Value = $"{Organization.Id}" }, new() { Value = $"{vendor}" } },
        };
        await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string table)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM org.{table}", connection);
        return (long)(await command.ExecuteScalarAsync(Token))!;
    }
}
