using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.IntegrationTests;

/// <summary>The record of a vendor for the organization: who changes it, its figures, its ratings and its notes.</summary>
public sealed class VendorRecordTests(DatabaseFixture database) : VendorTestBase(database)
{
    [Fact]
    public async Task AVendorKeepsWhatWasEntered()
    {
        var part = await SucceedAsync(
            Admin.PostAsync("parts", new { sku = "SEAL", name = "Seal", unit = "Piece" }), HttpStatusCode.Created);
        var body = VendorOf("Alpha", new
        {
            kind = "ServiceAndSupplier",
            externalCode = "V-100",
            serviceArea = "Pumps",
            website = "https://vendor.example",
            contactName = "Desk",
            contactEmail = "desk@vendor.example",
            contactPhone = "+100000",
            categoryIds = new[] { Category },
            assetIds = new[] { Pump },
            partIds = new[] { part.Body.GetProperty("part").GetProperty("id").GetGuid() },
        });

        var created = await SucceedAsync(Admin.PostAsync("vendors", body), HttpStatusCode.Created);

        var read = await Admin.ReadAsync($"vendors/{created.Id}");
        Assert.Equal(
            ("ServiceAndSupplier", "V-100", "Pumps", "https://vendor.example", "desk@vendor.example"),
            (TextOf(read, "kind"), TextOf(read, "externalCode"), TextOf(read, "serviceArea"), TextOf(read, "website"),
                TextOf(read, "contactEmail")));
        Assert.Equal(Organization.FacilityId, OnlyIdOf(read, "sites"));
        Assert.Equal(Category, OnlyIdOf(read, "categories"));
        Assert.Equal(Pump, OnlyIdOf(read, "assets"));
        Assert.Equal(part.Body.GetProperty("part").GetProperty("id").GetGuid(), OnlyIdOf(read, "parts"));
        Assert.Equal(
            (HttpStatusCode.Conflict, "vendor.code_taken"),
            (await Admin.PostAsync("vendors", VendorOf("Beta", new { externalCode = "V-100" }))).Refusal);
        Assert.Equal(Outdated, (await Admin.PutAsync($"vendors/{created.Id}", new { values = body, version = 7 })).Refusal);
    }

    [Fact]
    public async Task ASiteStaysWithTheVendorWhileAJobIsOpenThere()
    {
        var south = await Admin.AddFacilityAsync("SOUTH");
        var hired = await HireAsync("Alpha");
        var elsewhere = VendorOf("Alpha", new { facilityIds = new[] { south } });

        Assert.Equal((HttpStatusCode.Conflict, "vendor.open_jobs"), (await MoveAsync()).Refusal);
        Assert.Equal(Organization.FacilityId, OnlyIdOf(await Admin.ReadAsync($"vendors/{hired.Vendor}"), "sites"));

        await SucceedAsync(ManageAsync(hired.Job, "cancel", "Not needed."));

        await SucceedAsync(MoveAsync());
        Assert.Equal(south, OnlyIdOf(await Admin.ReadAsync($"vendors/{hired.Vendor}"), "sites"));

        async Task<Answer> MoveAsync() => await Admin.PutAsync(
            $"vendors/{hired.Vendor}", new { values = elsewhere, version = await VersionOfAsync("vendors", hired.Vendor) });
    }

    /// <summary>A vendor is one record for all its sites, so a buyer of one of them reads it and changes nothing.</summary>
    [Fact]
    public async Task ABuyerSeesTheOwnSitesOnly()
    {
        var south = await Admin.AddFacilityAsync("SOUTH");
        var both = await AddVendorAsync("Alpha", new { facilityIds = new[] { Organization.FacilityId, south } });
        var own = await AddVendorAsync("Beta");
        var other = await AddVendorAsync("Gamma", new { facilityIds = new[] { south } });
        var buyer = (await SignInAsync("buyer", Role.Purchaser)).Client;

        var listed = ItemsOf(await buyer.ReadAsync("vendors")).Select(row => row.GetProperty("id").GetGuid()).ToHashSet();

        Assert.Equal(new HashSet<Guid> { both, own }, listed);
        Assert.Equal(NotFound, (await buyer.GetAsync($"vendors/{other}")).Refusal);
        var read = await buyer.ReadAsync($"vendors/{both}");
        Assert.Equal(Organization.FacilityId, Assert.Single(RowsOf(read, "sites")).GetProperty("id").GetGuid());
        Assert.False(read.GetProperty("canEdit").GetBoolean());
        Assert.Equal(Forbidden, (await buyer.PutAsync($"vendors/{both}", new { values = VendorOf("Mine"), version = 1 })).Refusal);
        await SucceedAsync(buyer.PutAsync($"vendors/{own}", new { values = VendorOf("Beta Service"), version = 1 }));
        Assert.Equal(Forbidden, (await Technician.GetAsync("vendors")).Refusal);
    }

    /// <summary>
    /// Card E11-T, prepared: prices and expenses join the record here, and get only the sites that the person may see.
    /// </summary>
    [Fact]
    public async Task TheAmountOfASiteIsAskedOnlyForThoseWhoMaySeeIt()
    {
        var south = await Admin.AddFacilityAsync("SOUTH");
        var vendor = await AddVendorAsync("Alpha", new { facilityIds = new[] { Organization.FacilityId, south } });
        var buyer = await SignInAsync("buyer", Role.Purchaser);
        Assert.Empty(RowsOf(await buyer.Client.ReadAsync($"vendors/{vendor}/overview"), "spending"));
        var amounts = new KnownSpending(new() { [Organization.FacilityId] = 100, [south] = 900 });
        await using var host = Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<IVendorSpending>(amounts)));

        Assert.Equal(100, await ReadAmountAsync(buyer.Email));
        Assert.Equal(1000, await ReadAmountAsync(Organization.AdminEmail));

        async Task<decimal> ReadAmountAsync(string email)
        {
            using var browser = new BrowserClient(host.Server.CreateHandler());
            using var signedIn = await browser.SignInAsync(Organization.Slug, email, TestOrganization.Password);
            Assert.Equal(HttpStatusCode.NoContent, signedIn.StatusCode);
            var overview = await new OrganizationClient(browser, Organization).ReadAsync($"vendors/{vendor}/overview");
            return Assert.Single(RowsOf(overview, "spending")).GetProperty("amount").GetDecimal();
        }
    }

    [Fact]
    public async Task TheOverviewCountsJobsAndTargetsOfTheOwnSites()
    {
        var hired = await HireAsync("Alpha");
        await SucceedAsync(DispatchAsync(
            await CreateWorkOfAsync(Category), hired.Vendor, hired.Contract), HttpStatusCode.Created);
        Api.Clock.Advance(TimeSpan.FromMinutes(30));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        Assert.Equal((1, 1), TargetOf(await Admin.ReadAsync($"vendors/{hired.Vendor}/overview"), "response"));
        Api.Clock.Advance(TimeSpan.FromMinutes(60));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Submit"));
        await SucceedAsync(ManageAsync(hired.Job, "complete"));

        var overview = await Admin.ReadAsync($"vendors/{hired.Vendor}/overview");

        // The second job got no answer within the hour. Its service still has time.
        Assert.Equal((1, 2), TargetOf(overview, "response"));
        Assert.Equal((1, 1), TargetOf(overview, "service"));
        Assert.Equal(
            (1, 1), (overview.GetProperty("openJobs").GetInt32(), overview.GetProperty("completedJobs").GetInt32()));
        Assert.Equal(2, ItemsOf(await Admin.ReadAsync($"vendors/{hired.Vendor}/jobs")).Count);
        var elsewhere = await SignInAsync("elsewhere", Role.Requester);
        var south = await Admin.AddFacilityAsync("SOUTH");
        await Organization.GrantAsync(elsewhere.Member, south, Role.Purchaser);
        Assert.Equal(NotFound, (await elsewhere.Client.GetAsync($"vendors/{hired.Vendor}/overview")).Refusal);
    }

    /// <summary>
    /// The jobs of a vendor follow the limit by type of work (ADR-0054): what a limit hides is neither listed nor counted.
    /// </summary>
    [Fact]
    public async Task TheRecordLeavesOutJobsOfOtherTypesOfWork()
    {
        var hired = await HireAsync("Alpha");
        var planner = await SignInAsync("limited", Role.Planner);
        var buyer = await SignInAsync("buyer", Role.Purchaser);
        foreach (var person in new[] { planner, buyer })
        {
            Assert.Equal((1, 1), await CountAsync(person.Client));
            await LimitAsync(person.Member, "calibration");
            Assert.Equal((0, 0), await CountAsync(person.Client));
            await LimitAsync(person.Member, "corrective");
            Assert.Equal((1, 1), await CountAsync(person.Client));
        }

        async Task<(int Listed, int Open)> CountAsync(OrganizationClient person) =>
            (ItemsOf(await person.ReadAsync($"vendors/{hired.Vendor}/jobs")).Count,
                (await person.ReadAsync($"vendors/{hired.Vendor}/overview")).GetProperty("openJobs").GetInt32());
    }

    /// <summary>Cards S2-E and U23: a rating belongs to one finished job, and the vendor neither writes nor reads it.</summary>
    [Fact]
    public async Task OnlyTheOrganizationRatesAFinishedJobOnce()
    {
        var hired = await HireAsync("Alpha");
        var path = $"vendor-jobs/{hired.Job}/rating";
        var rating = new { score = 4, comment = "Clean work." };
        Assert.Equal((HttpStatusCode.Conflict, "vendor_job.not_finished"), (await Admin.PostAsync(path, rating)).Refusal);
        await FinishAsync(hired);

        Assert.Equal(Forbidden, (await hired.Client.PostAsync(path, rating)).Refusal);
        Assert.Contains("score", (await Admin.PostAsync(path, new { score = 6 })).Fields);
        await SucceedAsync(Admin.PostAsync(path, rating));
        Assert.Equal(
            (HttpStatusCode.Conflict, "vendor_job.already_rated"),
            (await Admin.PostAsync(path, new { score = 1 })).Refusal);

        var overview = await Admin.ReadAsync($"vendors/{hired.Vendor}/overview");
        Assert.Equal((4d, 1), (overview.GetProperty("averageScore").GetDouble(), overview.GetProperty("ratings").GetInt32()));
        Assert.Equal(
            4, Assert.Single(ItemsOf(await Admin.ReadAsync($"vendors/{hired.Vendor}/jobs"))).GetProperty("score").GetInt32());
        Assert.Equal(Forbidden, (await hired.Client.GetAsync($"vendors/{hired.Vendor}/overview")).Refusal);
    }

    [Fact]
    public async Task ACancelledJobIsNeverRated()
    {
        var hired = await HireAsync("Alpha");
        await SucceedAsync(ManageAsync(hired.Job, "cancel", "Not needed."));

        Assert.Equal(
            (HttpStatusCode.Conflict, "vendor_job.not_finished"),
            (await Admin.PostAsync($"vendor-jobs/{hired.Job}/rating", new { score = 3 })).Refusal);
    }

    /// <summary>No role of the application can change a rating or what was recorded about a job.</summary>
    [Fact]
    public async Task TheDatabaseLetsNobodyChangeARating()
    {
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        foreach (var statement in new[]
        {
            "UPDATE org.vendor_ratings SET score = 5", "DELETE FROM org.vendor_ratings",
            "UPDATE org.vendor_updates SET text = 'x'", "DELETE FROM org.vendor_updates",
        })
        {
            await using var command = new NpgsqlCommand(statement, connection);
            var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    /// <summary>
    /// Card M10, both readings: the internal note never reaches the portal, and the organization records the service itself
    /// when the vendor does not use the portal.
    /// </summary>
    [Fact]
    public async Task ANoteOfTheOrganizationStaysOutOfThePortal()
    {
        var hired = await HireAsync("Alpha");
        await SucceedAsync(Admin.PutAsync($"vendor-jobs/{hired.Job}/internal-note", new
        {
            note = "HIDDEN check the invoice",
            version = await VersionOfAsync("vendor_jobs", hired.Job),
        }));

        await SucceedAsync(Admin.PostAsync(
            $"vendor-jobs/{hired.Job}/service-notes", new { text = "HIDDEN they called at noon" }));

        var job = Assert.Single((await Admin.ReadAsync($"work-orders/{hired.Work}/vendor-jobs")).EnumerateArray());
        Assert.Equal("HIDDEN check the invoice", TextOf(job, "internalNote"));
        var note = Assert.Single(RowsOf(job, "updates"));
        Assert.Equal(
            ("ServiceNote", "Organization", "HIDDEN they called at noon"),
            (TextOf(note, "kind"), TextOf(note, "source"), TextOf(note, "text")));
        Assert.False(string.IsNullOrEmpty(TextOf(note, "recordedByName")));
        Assert.Equal(Api.Clock.GetUtcNow(), note.GetProperty("recordedAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        foreach (var path in new[] { PortalJobs, $"{PortalJobs}/{hired.Job}" })
        {
            Assert.DoesNotContain("HIDDEN", (await hired.Client.ReadAsync(path)).GetRawText(), StringComparison.Ordinal);
        }

        // Nothing of it comes back with an answer to a step either.
        var step = await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        Assert.DoesNotContain("HIDDEN", step.Body.GetRawText(), StringComparison.Ordinal);
    }

    /// <summary>A job without any access is worked on by a vendor that does not use the portal.</summary>
    [Fact]
    public async Task AJobWithoutThePortalIsRecordedAndCompletedByTheOrganization()
    {
        var vendor = await AddVendorAsync("Alpha");
        var job = (await SucceedAsync(DispatchAsync(
            await CreateWorkOfAsync(Category), vendor, await AddContractAsync(vendor)), HttpStatusCode.Created)).Id;

        await SucceedAsync(Admin.PostAsync($"vendor-jobs/{job}/service-notes", new { text = "Seal replaced." }));
        var done = await SucceedAsync(ManageAsync(job, "complete"));

        Assert.Equal("Completed", TextOf(done.Body, "status"));
        await SucceedAsync(Admin.PostAsync($"vendor-jobs/{job}/rating", new { score = 5 }));
    }

    /// <summary>The record of a company can name a person, so somebody with the right can clear it (ADR-0025).</summary>
    [Fact]
    public async Task TheContactOfAVendorCanBeCleared()
    {
        var vendor = await AddVendorAsync("Alpha", new
        {
            contactName = "Sam Desk",
            contactEmail = "sam@vendor.example",
            contactPhone = "+100000",
        });
        var path = $"vendors/{vendor}/clear-contact";
        Assert.Equal(Forbidden, (await (await SignInAsync("buyer", Role.Purchaser)).Client.PostAsync(path, new { version = 1 })).Refusal);

        var cleared = await Admin.PostAsync(path, new { version = 1 });

        Assert.Equal(HttpStatusCode.NoContent, cleared.Status);
        var read = await Admin.ReadAsync($"vendors/{vendor}");
        Assert.Equal("Alpha", TextOf(read, "name"));
        foreach (var field in new[] { "contactName", "contactEmail", "contactPhone" })
        {
            Assert.Equal(JsonValueKind.Null, read.GetProperty(field).ValueKind);
        }
    }

    /// <summary>The deletion of a person of a vendor reaches the vendor, the access and the steps, and keeps the job.</summary>
    [Fact]
    public async Task APersonOfAVendorIsClearedEverywhere()
    {
        var hired = await HireAsync("Alpha");
        await SucceedAsync(Admin.PutAsync($"vendors/{hired.Vendor}", new
        {
            values = VendorOf("Alpha", new { contactName = "Outside Person", contactEmail = hired.Email }),
            version = await VersionOfAsync("vendors", hired.Vendor),
        }));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        using var person = await Api.SignInAsync(Organization, hired.Email);
        var confirmation = new { password = TestOrganization.Password };
        var asked = await SucceedAsync(OrganizationClient.AnswerAsync(person.PostAsync(
            "/api/v1/profile/data-requests", new { kind = "Deletion", confirmation })), HttpStatusCode.Created);

        // The data is cleared when the membership is over and the request is approved.
        using var left = await person.PostAsync("/api/v1/profile/leave", confirmation);
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);

        await SucceedAsync(Admin.PostAsync(
            $"personal-data-requests/{asked.Id}/approve", new { reason = "Asked.", version = 1 }));

        foreach (var path in new[]
        {
            $"vendors/{hired.Vendor}", $"vendors/{hired.Vendor}/accesses", $"work-orders/{hired.Work}/vendor-jobs",
        })
        {
            var text = (await Admin.ReadAsync(path)).GetRawText();
            Assert.DoesNotContain(hired.Email, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Outside Person", text, StringComparison.Ordinal);
        }

        var job = Assert.Single((await Admin.ReadAsync($"work-orders/{hired.Work}/vendor-jobs")).EnumerateArray());
        Assert.Equal("Accepted", TextOf(Assert.Single(RowsOf(job, "updates")), "kind"));
        Assert.NotEqual(HttpStatusCode.OK, (await hired.Client.GetAsync($"{PortalJobs}/{hired.Job}")).Status);
    }

    private static Guid OnlyIdOf(JsonElement record, string name) =>
        Assert.Single(RowsOf(record, name)).GetProperty("id").GetGuid();

    private static (int Met, int Measured) TargetOf(JsonElement overview, string name)
    {
        var target = overview.GetProperty(name);
        return (target.GetProperty("met").GetInt32(), target.GetProperty("measured").GetInt32());
    }

    /// <summary>Stands in for the prices and expenses that are not kept yet.</summary>
    private sealed class KnownSpending(Dictionary<Guid, decimal> amounts) : IVendorSpending
    {
        public Task<IReadOnlyList<VendorAmount>> SinceAsync(
            Guid vendorId, IReadOnlyCollection<Guid>? facilityIds, DateOnly from, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VendorAmount>>(
                [new("EUR", amounts.Where(row => facilityIds?.Contains(row.Key) ?? true).Sum(row => row.Value))]);
    }
}
