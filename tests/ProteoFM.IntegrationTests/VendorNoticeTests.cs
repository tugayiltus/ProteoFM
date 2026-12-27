using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The notices about vendors. Runs alone, because the worker takes the papers and events of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class VendorNoticeTests(DatabaseFixture database) : VendorTestBase(database)
{
    private const string DocumentEnds = "VendorDocumentEnding";
    private const string ContractEnds = "VendorContractEnding";
    private const int Notice = 30;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.vendor_documents SET next_notice_at = NULL WHERE next_notice_at IS NOT NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.vendor_contracts SET next_notice_at = NULL WHERE next_notice_at IS NOT NULL");
    }

    /// <summary>Card E11-T: a document that ends gives a notice of its own, apart from the end of the contract.</summary>
    [Fact]
    public async Task ADocumentAndAContractRemindApartFromEachOther()
    {
        var vendor = await AddVendorAsync("Alpha");
        var (paperEnds, contractEnds) = (Today.AddDays(90), Today.AddDays(200));
        await AddDocumentAsync(vendor, paperEnds);
        await AddContractAsync(vendor, contractEnds);
        await RemindAsync();
        Assert.Empty(await ToldAsync(Admin));

        await GoToAsync(At(paperEnds.AddDays(-Notice)));
        await Task.WhenAll(RemindAsync(), RemindAsync());
        await RemindAsync();
        Assert.Equal([(DocumentEnds, vendor)], await ToldAsync(Admin));
        Assert.Empty(await ToldAsync(Technician));

        // The paper has ended. The contract goes on and has not said anything yet.
        await GoToAsync(At(paperEnds.AddDays(1)));
        await RemindAsync();
        Assert.True(Assert.Single(await ListAsync(vendor, "documents")).GetProperty("isExpired").GetBoolean());
        Assert.True(Assert.Single(await ListAsync(vendor, "contracts")).GetProperty("isOpen").GetBoolean());
        Assert.Equal([(DocumentEnds, vendor)], await ToldAsync(Admin));

        await GoToAsync(At(contractEnds.AddDays(-Notice)));
        await RemindAsync();
        Assert.Equal(
            [(ContractEnds, vendor), (DocumentEnds, vendor)],
            (await ToldAsync(Admin)).OrderBy(row => row.Kind, StringComparer.Ordinal));
    }

    [Fact]
    public async Task ARenewalMovesTheNoticeOfThePaper()
    {
        var vendor = await AddVendorAsync("Alpha");
        var ends = Today.AddDays(90);
        var paper = await AddDocumentAsync(vendor, ends);
        await SucceedAsync(Admin.PutAsync(
            $"vendors/{vendor}/documents/{paper}",
            new { validUntil = Text(ends.AddDays(30)), noticeDays = Notice, version = 1 }));

        await GoToAsync(At(ends.AddDays(-Notice)));
        await RemindAsync();
        Assert.Empty(await ToldAsync(Admin));

        await GoToAsync(At(ends));
        await RemindAsync();
        Assert.Equal([(DocumentEnds, vendor)], await ToldAsync(Admin));
    }

    [Fact]
    public async Task APaperThatWasWithdrawnAndAContractThatWasEndedRemindOfNothing()
    {
        var vendor = await AddVendorAsync("Alpha");
        var ends = Today.AddDays(90);
        var paper = await AddDocumentAsync(vendor, ends);
        var contract = await AddContractAsync(vendor, ends);
        await SucceedAsync(Admin.PostAsync($"vendors/{vendor}/documents/{paper}/withdraw", new { version = 1 }));
        await SucceedAsync(Admin.PostAsync(
            $"vendors/{vendor}/contracts/{contract}/end", new { reason = "It is over.", version = 1 }));

        await GoToAsync(At(ends.AddDays(-Notice)));
        await RemindAsync();

        Assert.Empty(await ToldAsync(Admin));
    }

    [Fact]
    public async Task ThePlannersHearWhenAVendorHandsTheJobOver()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var hired = await HireAsync("Alpha");
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Submit"));

        await DeliverAsync();

        Assert.Contains(
            ItemsOf(await planner.Client.ReadAsync("notifications")), row => TextOf(row, "kind") == "VendorReplied");
    }

    /// <summary>Where nobody is a planner, whoever may plan by an own role hears of it, but only at that site.</summary>
    [Fact]
    public async Task WhoPlansByAnOwnRoleHearsOfItsSite()
    {
        var other = await Admin.AddFacilityAsync("OTHER");
        var here = await SignInAsync("here", Role.Requester);
        var there = await SignInAsync("there", Role.Requester);
        string[] permissions = ["ViewWorkOrders", "ManageWorkOrders"];
        var profile = await SucceedAsync(
            Admin.PostAsync("role-profiles", new { name = "Plans", permissions }), HttpStatusCode.Created);
        foreach (var (member, facilityId) in new[] { (here.Member, Organization.FacilityId), (there.Member, other) })
        {
            await SucceedAsync(Admin.PutAsync($"members/{member}/role-profiles", new
            {
                version = await MemberVersionAsync(member),
                grants = new[] { new { profileId = profile.Id, facilityId } },
            }));
        }

        var hired = await HireAsync("Alpha");
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Submit"));
        await DeliverAsync();

        Assert.Contains(
            ItemsOf(await here.Client.ReadAsync("notifications")), row => TextOf(row, "kind") == "VendorReplied");
        Assert.DoesNotContain(
            ItemsOf(await there.Client.ReadAsync("notifications")), row => TextOf(row, "kind") == "VendorReplied");
    }

    private async Task<Guid> AddDocumentAsync(Guid vendor, DateOnly ends) =>
        (await SucceedAsync(
            Admin.PostAsync($"vendors/{vendor}/documents", new
            {
                kind = "Insurance",
                name = "Liability",
                validUntil = Text(ends),
                noticeDays = Notice,
            }), HttpStatusCode.Created)).Id;

    private async Task<IReadOnlyList<JsonElement>> ListAsync(Guid vendor, string papers)
    {
        var found = await Admin.ReadAsync($"vendors/{vendor}/{papers}");
        return found.ValueKind == JsonValueKind.Array ? [.. found.EnumerateArray()] : ItemsOf(found);
    }

    private async Task RemindAsync()
    {
        await using var worker = CreateWorker();
        await worker.GetRequiredService<VendorDocumentSweep>().RunAsync(Token);
        await worker.GetRequiredService<VendorContractSweep>().RunAsync(Token);
        await DeliverAsync();
    }

    private static async Task<IReadOnlyList<(string? Kind, Guid Vendor)>> ToldAsync(OrganizationClient person) =>
        [.. ItemsOf(await person.ReadAsync("notifications"))
            .Where(row => TextOf(row, "kind") is DocumentEnds or ContractEnds)
            .Select(row => (TextOf(row, "kind"), row.GetProperty("vendorId").GetGuid()))];
}
