using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What a person of a vendor sees of a job and does with it.</summary>
public sealed class VendorPortalTests(DatabaseFixture database, StorageFixture storage)
    : VendorTestBase(database, storage), IClassFixture<StorageFixture>
{
    /// <summary>Everything the organization keeps for itself carries this word in these tests.</summary>
    private const string Secret = "INTERNAL";

    /// <summary>A new field in the answer is a decision about what goes out, so this test names each of them.</summary>
    [Fact]
    public async Task AJobShowsOnlyWhatAVendorNeeds()
    {
        var hired = await HireAsync("Alpha");
        await SucceedAsync(CommentAsync(Admin, hired.Work, $"{Secret} talk"), HttpStatusCode.Created);
        await SucceedAsync(Admin.PostAsync(
            $"vendor-jobs/{hired.Job}/service-notes", new { text = $"{Secret} they called" }));

        var job = await hired.Client.ReadAsync($"{PortalJobs}/{hired.Job}");

        Assert.Equal(
            [
                "assetName", "dispatchedAt", "files", "id", "instructions", "number", "place", "plannedArrivalAt",
                "responseDueAt", "returnReason", "serviceDueAt", "status", "submittedAt", "title", "updates", "version",
            ],
            job.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Pump of Alpha", TextOf(job, "title"));
        Assert.Equal("Bring the long ladder.", TextOf(job, "instructions"));
        Assert.Empty(RowsOf(job, "updates"));
        Assert.DoesNotContain(Secret, job.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, (await hired.Client.ReadAsync(PortalJobs)).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APersonSeesOnlyTheJobsOfTheInvitation()
    {
        var hired = await HireAsync("Alpha");
        var other = await SucceedAsync(
            DispatchAsync(await CreateWorkOfAsync(Category), hired.Vendor, hired.Contract), HttpStatusCode.Created);

        Assert.Equal([hired.Job], await JobsOfAsync(hired.Client));
        Assert.Equal(NotFound, (await hired.Client.GetAsync($"{PortalJobs}/{other.Id}")).Refusal);
        Assert.Equal(NotFound, (await hired.Client.PostAsync(
            $"{PortalJobs}/{other.Id}/updates", new { step = "Accept", version = 1 })).Refusal);

        // The organization adds the job to the access of the same person.
        await SucceedAsync(Admin.PutAsync($"vendors/{hired.Vendor}/accesses/{hired.Access}", new
        {
            validUntil = Api.Clock.GetUtcNow().AddDays(30),
            jobIds = new[] { hired.Job, other.Id },
            version = await VersionOfAsync("vendor_accesses", hired.Access),
        }));

        Assert.Equal(2, (await JobsOfAsync(hired.Client)).Count);
    }

    [Fact]
    public async Task TheVendorTakesAJobThroughAllSteps()
    {
        var hired = await HireAsync("Alpha");
        var arrival = Api.Clock.GetUtcNow().AddHours(2);

        Assert.Equal(WrongStep, (await StepAsync(hired.Client, hired.Job, "ReportProgress", "Too early.")).Refusal);
        Assert.Equal("Accepted", TextOf((await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"))).Body, "status"));
        Assert.Equal(WrongStep, (await StepAsync(hired.Client, hired.Job, "Accept")).Refusal);
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "PlanArrival", arrival: arrival));
        var working = await SucceedAsync(StepAsync(hired.Client, hired.Job, "ReportProgress", "The seal is out."));
        Assert.Equal("InProgress", TextOf(working.Body, "status"));
        Assert.Equal(arrival, working.Body.GetProperty("plannedArrivalAt").GetDateTimeOffset());
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Submit", "Done."));
        Assert.Equal(WrongStep, (await StepAsync(hired.Client, hired.Job, "ReportProgress", "Late.")).Refusal);

        // The organization looks at it and wants more.
        await SucceedAsync(ManageAsync(hired.Job, "return", "It still drips."));
        var returned = await hired.Client.ReadAsync($"{PortalJobs}/{hired.Job}");
        Assert.Equal(("InProgress", "It still drips."), (TextOf(returned, "status"), TextOf(returned, "returnReason")));
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Submit"));
        await SucceedAsync(ManageAsync(hired.Job, "complete"));

        Assert.Empty(await JobsOfAsync(hired.Client));
        var seen = Assert.Single((await Admin.ReadAsync($"work-orders/{hired.Work}/vendor-jobs")).EnumerateArray());
        Assert.Equal("Completed", TextOf(seen, "status"));
        Assert.Equal(
            ["Accepted", "ArrivalPlanned", "Progress", "Submitted", "Submitted"],
            RowsOf(seen, "updates").Select(row => TextOf(row, "kind")));
        Assert.All(RowsOf(seen, "updates"), row => Assert.Equal("Portal", TextOf(row, "source")));
    }

    [Fact]
    public async Task ADeclineNeedsAReasonAndEndsTheJob()
    {
        var hired = await HireAsync("Alpha");

        var silent = await StepAsync(hired.Client, hired.Job, "Decline");
        Assert.Equal(HttpStatusCode.BadRequest, silent.Status);
        Assert.Contains("text", silent.Fields);
        var declined = await SucceedAsync(StepAsync(hired.Client, hired.Job, "Decline", "No free person this week."));

        Assert.Equal("Declined", TextOf(declined.Body, "status"));
        Assert.Equal(NotFound, (await hired.Client.GetAsync($"{PortalJobs}/{hired.Job}")).Refusal);
        // The work is free for the next vendor.
        await SucceedAsync(DispatchAsync(hired.Work, hired.Vendor, hired.Contract), HttpStatusCode.Created);
    }

    [Fact]
    public async Task AnArrivalInThePastAndAnOldVersionAreRefused()
    {
        var hired = await HireAsync("Alpha");
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));

        var past = await StepAsync(hired.Client, hired.Job, "PlanArrival", arrival: Api.Clock.GetUtcNow().AddHours(-1));
        Assert.Equal(HttpStatusCode.BadRequest, past.Status);
        Assert.Contains("plannedArrivalAt", past.Fields);
        Assert.Equal(Outdated, (await hired.Client.PostAsync(
            $"{PortalJobs}/{hired.Job}/updates", new { step = "Submit", version = 1 })).Refusal);
    }

    /// <summary>Card S2-T: only an attachment that was shared on purpose goes out.</summary>
    [Fact]
    public async Task OnlyASharedAttachmentGoesOut()
    {
        var hired = await HireAsync("Alpha");
        var kept = await UploadWorkFileAsync(hired.Work, $"{Secret}.pdf");
        var shared = await UploadWorkFileAsync(hired.Work, "drawing.pdf");
        await Organization.PassFilesAsync();
        Assert.Empty(FilesOf(await hired.Client.ReadAsync($"{PortalJobs}/{hired.Job}")));
        Assert.Equal(NotFound, (await hired.Client.GetAsync(ContentOf(hired, shared))).Refusal);

        await SucceedAsync(Admin.PostAsync($"vendor-jobs/{hired.Job}/files", new { fileId = shared }));

        var file = Assert.Single(FilesOf(await hired.Client.ReadAsync($"{PortalJobs}/{hired.Job}")));
        Assert.Equal((shared, false), (file.GetProperty("id").GetGuid(), file.GetProperty("isOwn").GetBoolean()));
        Assert.NotEmpty(await hired.Client.ReadBytesAsync(ContentOf(hired, shared)));
        Assert.Equal(NotFound, (await hired.Client.GetAsync(ContentOf(hired, kept))).Refusal);
        // The way of the organization to its files stays closed for the vendor.
        Assert.Equal(Forbidden, (await hired.Client.GetAsync($"files/{shared}/content")).Refusal);

        var hidden = await Admin.DeleteAsync($"vendor-jobs/{hired.Job}/files/{shared}");
        Assert.True((int)hidden.Status is >= 200 and < 300, $"{hidden.Status} {hidden.Body}");
        Assert.Equal(NotFound, (await hired.Client.GetAsync(ContentOf(hired, shared))).Refusal);
    }

    [Fact]
    public async Task AFileOfOtherWorkCannotBeShared()
    {
        var hired = await HireAsync("Alpha");
        var other = await UploadWorkFileAsync(await CreateWorkOfAsync(Category), "other.pdf");

        var refused = await Admin.PostAsync($"vendor-jobs/{hired.Job}/files", new { fileId = other });

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains("fileId", refused.Fields);
    }

    /// <summary>Evidence takes the way of every other file: nobody opens it before the scanner has passed it.</summary>
    [Fact]
    public async Task EvidenceWaitsForTheScanner()
    {
        var hired = await HireAsync("Alpha");
        var evidence = $"{PortalJobs}/{hired.Job}/files";
        Assert.Equal(WrongStep, (await UploadAsync(hired.Client, evidence)).Refusal);
        await SucceedAsync(StepAsync(hired.Client, hired.Job, "Accept"));

        var added = await SucceedAsync(UploadAsync(hired.Client, evidence), HttpStatusCode.Created);

        Assert.True(added.Body.GetProperty("isOwn").GetBoolean());
        Assert.Equal(
            (HttpStatusCode.Conflict, "file.scan_waiting"),
            (await hired.Client.GetAsync(ContentOf(hired, added.Id))).Refusal);
        await Organization.PassFilesAsync();
        Assert.NotEmpty(await hired.Client.ReadBytesAsync(ContentOf(hired, added.Id)));
        Assert.NotEmpty(await Admin.ReadBytesAsync($"files/{added.Id}/content"));
    }

    /// <summary>The rules of a dispatch. Hidden work never goes out, also not through somebody who may handle it.</summary>
    [Fact]
    public async Task ADispatchNeedsFittingWorkAVendorAndAContract()
    {
        var vendor = await AddVendorAsync("Alpha", new { categoryIds = new[] { Category } });
        var contract = await AddContractAsync(vendor);
        var work = await CreateWorkOfAsync(Category);

        var elsewhere = await AddVendorAsync("Beta", new { facilityIds = new[] { await Admin.AddFacilityAsync("SOUTH") } });
        Assert.Contains("vendorId", (await DispatchAsync(work, elsewhere, contract)).Fields);
        var otherService = await CreateWorkOfAsync(await AddCategoryAsync("Paint"));
        Assert.Equal(
            (HttpStatusCode.Conflict, "vendor.other_service"), (await DispatchAsync(otherService, vendor, contract)).Refusal);
        var strangers = await AddContractAsync(await AddVendorAsync("Gamma"));
        Assert.Equal(
            (HttpStatusCode.Conflict, "vendor_contract.not_open"), (await DispatchAsync(work, vendor, strangers)).Refusal);
        var buyer = await SignInAsync("buyer", Role.Purchaser);
        Assert.Equal(Forbidden, (await DispatchAsync(work, vendor, contract, buyer.Client)).Refusal);

        await SucceedAsync(DispatchAsync(work, vendor, contract), HttpStatusCode.Created);
        Assert.Equal(
            (HttpStatusCode.Conflict, "vendor_job.already_open"), (await DispatchAsync(work, vendor, contract)).Refusal);
    }

    [Fact]
    public async Task HiddenWorkIsNeverGivenAway()
    {
        var hidden = await AddCategoryAsync("Medical");
        var handler = await SignInAsync("handler", Role.Planner);
        await SucceedAsync(MakeSensitiveAsync(hidden, await CreateTeamAsync(handler.Member)));
        var vendor = await AddVendorAsync("Alpha");
        var contract = await AddContractAsync(vendor);
        var created = await SucceedAsync(handler.Client.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            categoryId = hidden,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Hidden",
            description = "Behind the locker.",
        }), HttpStatusCode.Created);

        Assert.Equal(
            (HttpStatusCode.Conflict, "vendor_job.sensitive_work"),
            (await DispatchAsync(created.Id, vendor, contract, handler.Client)).Refusal);
        // For everybody else the work does not exist.
        Assert.Equal(NotFound, (await DispatchAsync(created.Id, vendor, contract, Admin)).Refusal);
    }

    /// <summary>A planner gives away, reads and changes only the work of the own types (ADR-0054).</summary>
    [Fact]
    public async Task WorkOfAnotherTypeIsNeverGivenAway()
    {
        var hired = await HireAsync("Alpha");
        var planner = await SignInAsync("limited", Role.Planner);
        var free = await CreateWorkOfAsync(Category);
        await LimitAsync(planner.Member, "calibration");

        Assert.Equal(NotFound, (await DispatchAsync(free, hired.Vendor, hired.Contract, planner.Client)).Refusal);
        Assert.Equal(NotFound, (await planner.Client.GetAsync($"work-orders/{hired.Work}/vendor-jobs")).Refusal);
        Assert.Equal(NotFound, (await ManageAsync(hired.Job, "cancel", "Not needed.", planner.Client)).Refusal);

        await LimitAsync(planner.Member, "corrective");
        await SucceedAsync(DispatchAsync(free, hired.Vendor, hired.Contract, planner.Client), HttpStatusCode.Created);
    }

    /// <summary>An access opens no job of a type that the member may not see, but keeps one that it has already.</summary>
    [Fact]
    public async Task AnAccessGetsNoJobOfAnotherType()
    {
        var hired = await HireAsync("Alpha");
        var other = await SucceedAsync(
            DispatchAsync(await CreateWorkOfAsync(Category), hired.Vendor, hired.Contract), HttpStatusCode.Created);
        var buyer = await SignInAsync("limited", Role.Purchaser);
        await LimitAsync(buyer.Member, "calibration");

        Assert.Contains("jobIds", (await ChangeAsync(hired.Job, other.Id)).Fields);
        await SucceedAsync(ChangeAsync(hired.Job));
        Assert.Equal([hired.Job], await JobsOfAsync(hired.Client));

        await LimitAsync(buyer.Member, "corrective");
        await SucceedAsync(ChangeAsync(hired.Job, other.Id));

        async Task<Answer> ChangeAsync(params Guid[] jobs) =>
            await buyer.Client.PutAsync($"vendors/{hired.Vendor}/accesses/{hired.Access}", new
            {
                validUntil = Api.Clock.GetUtcNow().AddDays(30),
                jobIds = jobs,
                version = await VersionOfAsync("vendor_accesses", hired.Access),
            });
    }

    /// <summary>
    /// Opening a closed access gives its work away again. So a hidden job is refused like one that does not exist, and
    /// only a member without that limit opens the access with it.
    /// </summary>
    [Theory]
    [InlineData("ended")]
    [InlineData("expired")]
    [InlineData("inactive")]
    public async Task AClosedAccessOpensNoJobOfAnotherTypeAgain(string reason)
    {
        var hired = await HireAsync("Alpha");
        var buyer = await SignInAsync("limited", Role.Purchaser);
        await LimitAsync(buyer.Member, "calibration");
        var path = $"vendors/{hired.Vendor}/accesses/{hired.Access}";
        switch (reason)
        {
            case "ended":
                await SucceedAsync(Admin.PostAsync(
                    $"{path}/end", new { version = await VersionOfAsync("vendor_accesses", hired.Access) }));
                break;
            case "expired":
                await SucceedAsync(ChangeAsync(Admin, hired.Job, TimeSpan.FromMinutes(10)));
                Api.Clock.Advance(TimeSpan.FromMinutes(11));
                break;
            default:
                await Organization.DeactivateMemberAsync(hired.Email);
                break;
        }

        var hidden = await ChangeAsync(buyer.Client, hired.Job, TimeSpan.FromDays(30));
        var unknown = await ChangeAsync(buyer.Client, Guid.NewGuid(), TimeSpan.FromDays(30));
        Assert.Equal(["jobIds"], hidden.Fields);
        Assert.Equal(unknown.Refusal, hidden.Refusal);
        Assert.Equal($"{unknown.Body.GetProperty("errors")}", $"{hidden.Body.GetProperty("errors")}");

        await SucceedAsync(ChangeAsync(Admin, hired.Job, TimeSpan.FromDays(30)));

        async Task<Answer> ChangeAsync(OrganizationClient person, Guid job, TimeSpan time) =>
            await person.PutAsync(path, new
            {
                validUntil = Api.Clock.GetUtcNow() + time,
                jobIds = new[] { job },
                version = await VersionOfAsync("vendor_accesses", hired.Access),
            });
    }

    private static string ContentOf(Hired hired, Guid file) => $"{PortalJobs}/{hired.Job}/files/{file}/content";

    private static IReadOnlyList<JsonElement> FilesOf(JsonElement job) => RowsOf(job, "files");

    private async Task<Guid> UploadWorkFileAsync(Guid work, string name) =>
        (await SucceedAsync(UploadAsync(Admin, $"work-orders/{work}/files", name), HttpStatusCode.Created)).Id;
}
