using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Whatever ends the work of a vendor closes reading, writing and files at once, also for somebody who is signed in.
/// </summary>
public sealed class VendorClosingTests(DatabaseFixture database, StorageFixture storage)
    : VendorTestBase(database, storage), IClassFixture<StorageFixture>
{
    /// <summary>Card S2-T: a cancelled assignment closes the old address.</summary>
    [Fact]
    public async Task ACancelledJobCloses()
    {
        var (hired, file) = await HireWithFileAsync();

        await SucceedAsync(ManageAsync(hired.Job, "cancel", "The pump is replaced."));

        await AssertClosedAsync(hired, file);
    }

    [Fact]
    public async Task AContractThatIsEndedCloses()
    {
        var (hired, file) = await HireWithFileAsync();

        await SucceedAsync(Admin.PostAsync($"vendors/{hired.Vendor}/contracts/{hired.Contract}/end", new
        {
            reason = "A new vendor starts.",
            version = await VersionOfAsync("vendor_contracts", hired.Contract),
        }));

        await AssertClosedAsync(hired, file);
    }

    /// <summary>Card S2-E: after its last day nobody writes under a contract any more.</summary>
    [Fact]
    public async Task AContractWhoseLastDayIsOverCloses()
    {
        var (hired, file) = await HireWithFileAsync();

        // The session of a person is shorter than any contract, so the contract moves and not the clock.
        await Organization.ExecuteAsync(
            "UPDATE org.vendor_contracts SET starts_on = $2, ends_on = $3 WHERE id = $1",
            hired.Contract, Today.AddDays(-30), Today.AddDays(-2));

        await AssertClosedAsync(hired, file);
    }

    [Fact]
    public async Task AnAccessThatIsEndedCloses()
    {
        var (hired, file) = await HireWithFileAsync();

        await SucceedAsync(Admin.PostAsync(
            $"vendors/{hired.Vendor}/accesses/{hired.Access}/end",
            new { version = await VersionOfAsync("vendor_accesses", hired.Access) }));

        await AssertClosedAsync(hired, file);
        using var browser = Api.CreateBrowser();
        using var refused = await browser.SignInAsync(Organization.Slug, hired.Email, TestOrganization.Password);
        Assert.False(refused.IsSuccessStatusCode);
    }

    [Fact]
    public async Task AnAccessClosesAtItsTime()
    {
        var (hired, file) = await HireWithFileAsync();
        await SucceedAsync(Admin.PutAsync($"vendors/{hired.Vendor}/accesses/{hired.Access}", new
        {
            validUntil = Api.Clock.GetUtcNow().AddMinutes(10),
            jobIds = new[] { hired.Job },
            version = await VersionOfAsync("vendor_accesses", hired.Access),
        }));
        Assert.Equal([hired.Job], await JobsOfAsync(hired.Client));

        Api.Clock.Advance(TimeSpan.FromMinutes(11));

        await AssertClosedAsync(hired, file);
    }

    [Fact]
    public async Task ARemovedMemberIsOut()
    {
        var (hired, file) = await HireWithFileAsync();

        await Organization.DeactivateMemberAsync(hired.Email);

        await AssertClosedAsync(hired, file);
    }

    [Fact]
    public async Task AVendorOutOfUseCloses()
    {
        var (hired, file) = await HireWithFileAsync();
        var path = $"vendors/{hired.Vendor}/deactivate";
        Assert.Equal(
            (HttpStatusCode.Conflict, "vendor.open_jobs"),
            (await Admin.PostAsync(path, new { version = await VersionOfAsync("vendors", hired.Vendor) })).Refusal);

        // The interface asks to end the jobs first. The portal does not rely on that.
        await Organization.ExecuteAsync("UPDATE org.vendors SET is_active = false WHERE id = $1", hired.Vendor);

        await AssertClosedAsync(hired, file);
    }

    /// <summary>The work was given away before its category was closed to the outside.</summary>
    [Fact]
    public async Task WorkThatBecomesSensitiveCloses()
    {
        var (hired, file) = await HireWithFileAsync();
        var handler = await SignInAsync("handler", Role.Planner);

        await SucceedAsync(MakeSensitiveAsync(Category, await CreateTeamAsync(handler.Member)));

        await AssertClosedAsync(hired, file);
        // The record of the vendor names it only to those who handle such work.
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"vendors/{hired.Vendor}/jobs")));
        Assert.Single(ItemsOf(await handler.Client.ReadAsync($"vendors/{hired.Vendor}/jobs")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnInvitationThatWasTakenBackOrIsOverOpensNothing(bool isTakenBack)
    {
        var vendor = await AddVendorAsync("Alpha");
        var contract = await AddContractAsync(vendor);
        var job = (await SucceedAsync(
            DispatchAsync(await CreateWorkOfAsync(Category), vendor, contract), HttpStatusCode.Created)).Id;
        var access = await InviteAsync(vendor, EmailOf("late"), Api.Clock.GetUtcNow().AddHours(1), job);
        var code = await SetCodeAsync(access);
        if (isTakenBack)
        {
            await SucceedAsync(Admin.PostAsync(
                $"vendors/{vendor}/accesses/{access}/end",
                new { version = await VersionOfAsync("vendor_accesses", access) }));
        }
        else
        {
            Api.Clock.Advance(TimeSpan.FromMinutes(61));
        }

        using var browser = Api.CreateBrowser();
        var refused = await AcceptAsync(browser, code);

        Assert.True((int)refused.Status is >= 400 and < 500, $"{refused.Status} {refused.Body}");
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM identity.memberships WHERE tenant_id = $1 AND vendor_id = $2", Organization.Id, vendor));
    }

    private async Task<(Hired Hired, Guid File)> HireWithFileAsync()
    {
        var hired = await HireAsync("Alpha");
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));
        var file = await SucceedAsync(
            UploadAsync(hired.Client, $"{PortalJobs}/{hired.Job}/files"), HttpStatusCode.Created);
        await Organization.PassFilesAsync();
        Assert.NotEmpty(await hired.Client.ReadBytesAsync($"{PortalJobs}/{hired.Job}/files/{file.Id}/content"));
        return (hired, file.Id);
    }

    /// <summary>Uses the session that was open before. Its answer is that the job, or the person, is not there.</summary>
    private async Task AssertClosedAsync(Hired hired, Guid file)
    {
        var job = $"{PortalJobs}/{hired.Job}";
        var version = await VersionOfAsync("vendor_jobs", hired.Job);
        Answer[] answers =
        [
            await hired.Client.GetAsync(job),
            await hired.Client.PostAsync($"{job}/updates", new { step = "ReportProgress", text = "Still here.", version }),
            await UploadAsync(hired.Client, $"{job}/files"),
            await hired.Client.GetAsync($"{job}/files/{file}/content"),
        ];

        Assert.All(answers, answer => Assert.True(
            answer.Status is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound, $"{answer.Status} {answer.Body}"));
        var list = await hired.Client.GetAsync(PortalJobs);
        Assert.True(
            list.Status == HttpStatusCode.Unauthorized
            || (list.Status == HttpStatusCode.OK && ItemsOf(list.Body).Count == 0),
            $"{list.Status} {list.Body}");
        Assert.Equal(version, await VersionOfAsync("vendor_jobs", hired.Job));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.vendor_files WHERE job_id = $1", hired.Job));
    }
}
