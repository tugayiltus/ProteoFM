using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Helpers to hire vendors, to give them work and to act as their people.</summary>
/// <param name="database">The database that all tests share.</param>
/// <param name="storage">Only for a test that stores files.</param>
public abstract class VendorTestBase(DatabaseFixture database, StorageFixture? storage = null) : MaintenanceTestBase(database)
{
    protected const string PortalJobs = "vendor-portal/jobs";

    protected static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    protected static readonly (HttpStatusCode, string) Outdated = (HttpStatusCode.Conflict, "version.conflict");
    protected static readonly (HttpStatusCode, string) WrongStep = (HttpStatusCode.Conflict, "vendor_job.wrong_status");

    protected override IReadOnlyDictionary<string, string?> Settings => storage?.Settings ?? base.Settings;

    protected static async Task<Answer> SucceedAsync(Task<Answer> request, HttpStatusCode status = HttpStatusCode.OK)
    {
        ArgumentNullException.ThrowIfNull(request);
        var answer = await request;
        Assert.True(answer.Status == status, $"{answer.Status} {answer.Body}");
        return answer;
    }

    /// <summary>A vendor at the first site, with other values for the properties that <paramref name="more"/> names.</summary>
    protected Dictionary<string, object?> VendorOf(string name, object? more = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["kind"] = "Service",
            ["name"] = name,
            ["facilityIds"] = new[] { Organization.FacilityId },
            ["categoryIds"] = Array.Empty<Guid>(),
            ["partIds"] = Array.Empty<Guid>(),
            ["assetIds"] = Array.Empty<Guid>(),
        };
        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(more);
        }

        return body;
    }

    protected async Task<Guid> AddVendorAsync(string name, object? more = null) =>
        (await SucceedAsync(Admin.PostAsync("vendors", VendorOf(name, more)), HttpStatusCode.Created)).Id;

    /// <summary>A contract that holds from today for a year, with an hour for the answer and four for the service.</summary>
    protected async Task<Guid> AddContractAsync(Guid vendor, DateOnly? endsOn = null) =>
        (await SucceedAsync(
            Admin.PostAsync($"vendors/{vendor}/contracts", new
            {
                name = "Service contract",
                number = "C-1",
                startsOn = Text(Today.AddDays(-1)),
                endsOn = Text(endsOn ?? Today.AddYears(1)),
                responseMinutes = 60,
                serviceMinutes = 240,
            }), HttpStatusCode.Created)).Id;

    /// <summary>Asks to give work to a vendor.</summary>
    protected Task<Answer> DispatchAsync(
        Guid work, Guid vendor, Guid contract, OrganizationClient? person = null, params Guid[] accesses) =>
        (person ?? Admin).PostAsync($"work-orders/{work}/vendor-jobs", new
        {
            vendorId = vendor,
            contractId = contract,
            instructions = "Bring the long ladder.",
            internalNote = "INTERNAL the last visit was late",
            accessIds = accesses,
        });

    protected async Task<Guid> CreateWorkOfAsync(Guid category, string title = "Pump leaks")
    {
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            categoryId = category,
            workTypeId = WorkType,
            priority = "Medium",
            title,
            description = "INTERNAL the owner is upset",
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    /// <summary>A vendor with a contract, one job and one person who has accepted the invitation.</summary>
    protected async Task<Hired> HireAsync(string name)
    {
        var vendor = await AddVendorAsync(name);
        var contract = await AddContractAsync(vendor);
        var work = await CreateWorkOfAsync(Category, $"Pump of {name}");
        var job = (await SucceedAsync(DispatchAsync(work, vendor, contract), HttpStatusCode.Created)).Id;
        var email = EmailOf($"from-{name.ToLowerInvariant()}");
        var access = await InviteAsync(vendor, email, Api.Clock.GetUtcNow().AddDays(30), job);
        return new Hired(vendor, contract, work, job, access, email, await AcceptAsync(access));
    }

    protected async Task<Guid> InviteAsync(Guid vendor, string email, DateTimeOffset until, params Guid[] jobs) =>
        (await SucceedAsync(
            Admin.PostAsync($"vendors/{vendor}/accesses", new { email, validUntil = until, jobIds = jobs }),
            HttpStatusCode.Created)).Id;

    /// <summary>Accepts the invitation like the person does, and stays signed in.</summary>
    protected async Task<OrganizationClient> AcceptAsync(Guid access)
    {
        var browser = Api.CreateBrowser();
        await SucceedAsync(AcceptAsync(browser, await SetCodeAsync(access)));
        return new OrganizationClient(browser, Organization);
    }

    protected static Task<Answer> AcceptAsync(BrowserClient browser, string code)
    {
        ArgumentNullException.ThrowIfNull(browser);
        return OrganizationClient.AnswerAsync(browser.PostAsync(
            "/api/v1/invitations/accept", new { code, displayName = "Outside Person", password = TestOrganization.Password }));
    }

    /// <summary>Only the mail is left out: the test puts a code of its own in the place of the one in the mail.</summary>
    protected async Task<string> SetCodeAsync(Guid access)
    {
        var code = $"code of {access}";
        await Organization.ExecuteAsync(
            "UPDATE identity.invitations SET code_hash = $2 "
            + "WHERE id = (SELECT invitation_id FROM org.vendor_accesses WHERE id = $1)",
            access, SHA256.HashData(Encoding.UTF8.GetBytes(code)));
        return code;
    }

    protected static async Task<Answer> StepAsync(
        OrganizationClient person, Guid job, string step, string? text = null, DateTimeOffset? arrival = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        var version = (await person.ReadAsync($"{PortalJobs}/{job}")).GetProperty("version").GetInt32();
        return await person.PostAsync(
            $"{PortalJobs}/{job}/updates", new { step, text, plannedArrivalAt = arrival, version });
    }

    /// <summary>A step of the organization on a job, with the present version of the job.</summary>
    protected async Task<Answer> ManageAsync(Guid job, string step, string? reason = null, OrganizationClient? person = null) =>
        await (person ?? Admin).PostAsync(
            $"vendor-jobs/{job}/{step}", new { reason, version = await VersionOfAsync("vendor_jobs", job) });

    /// <summary>Takes the job to its end, as the vendor and the organization do.</summary>
    protected async Task FinishAsync(Hired hired)
    {
        ArgumentNullException.ThrowIfNull(hired);
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Submit"));
        await SucceedAsync(ManageAsync(hired.Job, "complete"));
    }

    protected async Task<int> VersionOfAsync(string table, Guid id) =>
        (int)(await Organization.ExecuteAsync($"SELECT version FROM org.{table} WHERE id = $1", id))!;

    protected static async Task<Answer> UploadAsync(OrganizationClient person, string path, string name = "report.pdf")
    {
        ArgumentNullException.ThrowIfNull(person);
        using var body = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7 harmless"))
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") },
        };
        return await person.PostAsync($"{path}?name={name}", body);
    }

    protected static async Task<IReadOnlyList<Guid>> JobsOfAsync(OrganizationClient person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return [.. ItemsOf(await person.ReadAsync(PortalJobs)).Select(row => row.GetProperty("id").GetGuid())];
    }

    protected static IReadOnlyList<JsonElement> RowsOf(JsonElement record, string name) =>
        [.. record.GetProperty(name).EnumerateArray()];

    /// <summary>What a test knows about a vendor that works here.</summary>
    protected sealed record Hired(
        Guid Vendor, Guid Contract, Guid Work, Guid Job, Guid Access, string Email, OrganizationClient Client);
}
